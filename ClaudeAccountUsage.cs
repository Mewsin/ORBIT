using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Orbit;

internal static class ClaudeAccountUsage
{
    private const int MaxCredentialBytes = 1024 * 1024;
    private const int MaxResponseBytes = 1024 * 1024;
    private static readonly Uri UsageUri = new("https://api.anthropic.com/api/oauth/usage");
    private static readonly object retryLock = new();
    private static int retryStreak;

    internal static Meter? Read()
    {
        try
        {
            var token = ReadAccessToken();
            if (string.IsNullOrWhiteSpace(token))
                return null;

            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            using var request = new HttpRequestMessage(HttpMethod.Get, UsageUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            using var response = client.Send(request, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAt = RecordRateLimit(response.Headers, DateTimeOffset.Now);
                return new Meter("—", "사용량 조회 불가",
                    $"Anthropic 조회 요청 한도에 도달했습니다 (HTTP 429). 다음 조회 가능 시간: {retryAt.LocalDateTime:yyyy년 M월 d일 HH:mm:ss}.",
                    RetryAt: retryAt);
            }
            if (response.StatusCode != HttpStatusCode.OK)
                return new Meter("—","사용량 조회 불가",response.StatusCode switch {
                    HttpStatusCode.Unauthorized=>"Anthropic에서 현재 인증을 승인하지 않았습니다 (HTTP 401).",
                    HttpStatusCode.Forbidden=>"이 계정의 사용량 조회 권한이 없습니다 (HTTP 403).",
                    _=>$"Anthropic 사용량 조회 실패 (HTTP {(int)response.StatusCode})."});
            ResetRetryStreak();
            if(response.Content.Headers.ContentLength is > MaxResponseBytes)return null;

            using var stream = response.Content.ReadAsStream();
            using var limited = new LimitedReadStream(stream, MaxResponseBytes);
            using var document = JsonDocument.Parse(limited);
            return ParseDocument(document.RootElement);
        }
        catch
        {
            return null;
        }
    }

    internal static Meter? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ParseDocument(document.RootElement);
        }
        catch
        {
            return null;
        }
    }

    internal static DateTimeOffset RetryAt(HttpResponseHeaders headers, DateTimeOffset now, int streak)
    {
        var retryAfter = headers.RetryAfter;
        if (retryAfter?.Delta is TimeSpan delta && delta > TimeSpan.Zero)
            return now + delta;
        if (retryAfter?.Date is DateTimeOffset date && date > now)
            return date;

        var minutes = 5 * (1 << Math.Clamp(streak, 0, 4));
        return now.AddMinutes(Math.Min(minutes, 60));
    }

    private static DateTimeOffset RecordRateLimit(HttpResponseHeaders headers, DateTimeOffset now)
    {
        lock (retryLock)
        {
            var retryAt = RetryAt(headers, now, retryStreak);
            retryStreak = Math.Min(retryStreak + 1, 4);
            return retryAt;
        }
    }

    private static void ResetRetryStreak()
    {
        lock (retryLock)
            retryStreak = 0;
    }

    private static string? ReadAccessToken()
    {
        var token = Environment.GetEnvironmentVariable("CLAUDE_CODE_OAUTH_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            return token;

        var configDirectory = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(configDirectory))
            configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var credentialsPath = Path.Combine(configDirectory, ".credentials.json");
        var file = new FileInfo(credentialsPath);
        if (!file.Exists || file.Length > MaxCredentialBytes)
            return null;

        using var stream = File.OpenRead(credentialsPath);
        using var document = JsonDocument.Parse(stream);
        if (!document.RootElement.TryGetProperty("claudeAiOauth", out var oauth) || oauth.ValueKind != JsonValueKind.Object ||
            !oauth.TryGetProperty("accessToken", out var accessToken) || accessToken.ValueKind != JsonValueKind.String)
            return null;
        return accessToken.GetString();
    }

    private static Meter? ParseDocument(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        var rows = new List<QuotaRow>();
        AddWindow(rows, root, "five_hour", "5시간 한도");
        AddWindow(rows, root, "seven_day", "7일 한도");
        AddWindow(rows, root, "seven_day_sonnet", "Sonnet 7일 한도");
        AddWindow(rows, root, "seven_day_opus", "Opus 7일 한도");

        if (root.TryGetProperty("limits", out var limits) && limits.ValueKind == JsonValueKind.Array)
        {
            foreach (var limit in limits.EnumerateArray())
                AddScopedWeeklyWindow(rows, limit);
        }

        if (rows.Count == 0)
            return null;

        var primary = rows[0];
        return new Meter($"{primary.Percent:0.#}%", primary.Label, "Claude Code OAuth 사용량", primary.Percent, rows);
    }

    private static void AddWindow(List<QuotaRow> rows, JsonElement root, string propertyName, string label)
    {
        if (!root.TryGetProperty(propertyName, out var window) || window.ValueKind != JsonValueKind.Object ||
            !TryGetPercent(window, "utilization", out var percent))
            return;
        rows.Add(new QuotaRow(label, percent, ResetNote(window)));
    }

    private static void AddScopedWeeklyWindow(List<QuotaRow> rows, JsonElement limit)
    {
        if (limit.ValueKind != JsonValueKind.Object ||
            !HasString(limit, "kind", "weekly_scoped") || !HasString(limit, "group", "weekly") ||
            !TryGetPercent(limit, "percent", out var percent) ||
            !limit.TryGetProperty("scope", out var scope) || scope.ValueKind != JsonValueKind.Object ||
            !scope.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.Object ||
            !TryGetNonEmptyString(model, "display_name", out var modelName))
            return;

        if (IsAllModelsScope(model, modelName))
        {
            if (!rows.Any(row => row.Label == "7일 한도"))
                rows.Add(new QuotaRow("7일 한도", percent, ResetNote(limit)));
            return;
        }

        rows.Add(new QuotaRow($"{modelName} 7일 한도", percent, ResetNote(limit)));
    }

    private static bool IsAllModelsScope(JsonElement model, string modelName)
    {
        if (Slug(modelName) == "all-models")
            return true;
        return TryGetNonEmptyString(model, "id", out var modelId) &&
               (Slug(modelId) == "all-models" || Slug(modelId).EndsWith("-all-models", StringComparison.Ordinal));
    }

    private static bool TryGetPercent(JsonElement parent, string propertyName, out double percent)
    {
        percent = default;
        return parent.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number &&
               value.TryGetDouble(out percent) && double.IsFinite(percent) && percent is >= 0 and <= 100;
    }

    private static bool HasString(JsonElement parent, string propertyName, string expected) =>
        parent.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String &&
        string.Equals(value.GetString(), expected, StringComparison.Ordinal);

    private static bool TryGetNonEmptyString(JsonElement parent, string propertyName, out string value)
    {
        value = string.Empty;
        if (!parent.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String)
            return false;
        value = property.GetString()?.Trim() ?? string.Empty;
        return value.Length > 0;
    }

    private static string ResetNote(JsonElement window)
    {
        if (window.TryGetProperty("resets_at", out var reset) && reset.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(reset.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var resetsAt))
            return $"재설정 {resetsAt.LocalDateTime:M/d HH:mm}";
        return "재설정 정보 없음";
    }

    private static string Slug(string value)
    {
        var builder = new StringBuilder();
        var dash = false;
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                dash = false;
            }
            else if (!dash)
            {
                builder.Append('-');
                dash = true;
            }
        }
        return builder.ToString().Trim('-');
    }

    private sealed class LimitedReadStream(Stream stream, int maximumBytes) : Stream
    {
        private int remaining = maximumBytes;

        public override bool CanRead => stream.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (remaining == 0)
                throw new IOException("Response exceeds the size limit.");
            var read = stream.Read(buffer, offset, Math.Min(count, remaining));
            remaining -= read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            if (remaining == 0)
                throw new IOException("Response exceeds the size limit.");
            var read = stream.Read(buffer[..Math.Min(buffer.Length, remaining)]);
            remaining -= read;
            return read;
        }
    }
}
