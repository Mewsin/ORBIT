using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Orbit;

internal static class CodexSource
{
    private const int TimeoutMilliseconds = 10_000;
    private const int MaximumOutputBytes = 256 * 1024;

    internal static Meter Read()
    {
        var executable = AccountCli.PathFor(0);
        if (executable is null)
            return Unavailable("Codex CLI를 찾을 수 없음") with {SignedIn=false};

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            process.StartInfo.ArgumentList.Add("app-server");
            process.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeoutMilliseconds);
                _ = DrainAsync(process.StandardError, timeout.Token);
                WriteRequest(process.StandardInput, 1, "initialize", new { clientInfo = new { name = "Orbit", version = "1.0" } });
                var initialized = ReadResponse(process.StandardOutput, 1, timeout.Token);
                if (initialized is null)
                    return Unavailable("Codex CLI 초기화 실패");

                WriteRequest(process.StandardInput, 2, "account/read", new { });
                var account = ReadResponse(process.StandardOutput, 2, timeout.Token);
                if (account is null)
                    return Unavailable("Codex 계정 확인 실패");
                if (!IsChatGptAccount(account.Value))
                    return Unavailable("Codex ChatGPT 계정이 아님") with {SignedIn=false};

                WriteRequest(process.StandardInput, 3, "account/rateLimits/read", new { });
                var rateLimits = ReadResponse(process.StandardOutput, 3, timeout.Token);
                if (rateLimits is null)
                    return Unavailable("Codex 사용량 조회 실패") with {SignedIn=true};

                return Parse(rateLimits.Value) with {SignedIn=true};
            }
            finally
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
        }
        catch (OperationCanceledException)
        {
            return Unavailable("Codex CLI 응답 시간 초과");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or JsonException or UnauthorizedAccessException)
        {
            return Unavailable("Codex CLI 통신 실패");
        }
    }

    internal static Meter Parse(JsonElement result)
    {
        var rows = new List<QuotaRow>();
        if (result.ValueKind != JsonValueKind.Object)
            return Unavailable("Codex 사용량 응답 형식 오류");

        if (result.TryGetProperty("rateLimitsByLimitId", out var byLimitId) && byLimitId.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in byLimitId.EnumerateObject())
                AddLimitRows(rows, entry.Name, entry.Value);
        }
        else if (result.TryGetProperty("rateLimits", out var rateLimits))
        {
            AddLimitRows(rows, "codex", rateLimits);
        }

        return BuildMeter(rows, "Codex ChatGPT 계정 실시간 사용량");
    }

    internal static Meter? ParseWeb(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var result = document.RootElement;
            if (result.ValueKind != JsonValueKind.Object)
                return null;

            var rows = new List<QuotaRow>();
            if (result.TryGetProperty("rate_limit", out var main))
                AddLimitRows(rows, "Codex", main, web: true);
            if (result.TryGetProperty("additional_rate_limits", out var extra) && extra.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in extra.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("rate_limit", out var limit))
                        continue;
                    var label = ReadString(entry, "limit_name") ?? ReadString(entry, "metered_feature");
                    if (!string.IsNullOrWhiteSpace(label))
                        AddLimitRows(rows, label, limit, web: true);
                }
            }
            return rows.Count == 0 ? null : BuildMeter(rows, "Codex 웹 계정 사용량");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Meter BuildMeter(List<QuotaRow> rows, string detail)
    {
        if (rows.Count == 0)
            return Unavailable("Codex 사용량 정보 없음");

        var current = rows.FirstOrDefault(row => row.Percent is not null);
        return current?.Percent is { } percent
            ? new Meter($"{percent:0.#}%", current.Label, detail, percent, rows)
            : new Meter("—", "사용률", "Codex ChatGPT 계정 사용 기간 만료", null, rows);
    }

    private static void AddLimitRows(List<QuotaRow> rows, string limitId, JsonElement snapshot, bool web = false)
    {
        if (snapshot.ValueKind != JsonValueKind.Object)
            return;

        var limitName = ReadString(snapshot, "limitName") ?? limitId;
        AddWindow(rows, limitName, "primary", snapshot, web);
        AddWindow(rows, limitName, "secondary", snapshot, web);
    }

    private static void AddWindow(List<QuotaRow> rows, string limitName, string windowName, JsonElement snapshot, bool web)
    {
        if (!snapshot.TryGetProperty(web ? windowName + "_window" : windowName, out var window) ||
            window.ValueKind != JsonValueKind.Object ||
            !window.TryGetProperty(web ? "used_percent" : "usedPercent", out var percentElement) ||
            percentElement.ValueKind != JsonValueKind.Number || !percentElement.TryGetDouble(out var percent) ||
            !double.IsFinite(percent) || percent is < 0 or > 100)
            return;

        var duration = web ? ReadPositiveInt64(window, "limit_window_seconds") / 60 :
            ReadPositiveInt64(window, "windowDurationMins");
        var reset = ReadUnixTimestamp(window, web ? "reset_at" : "resetsAt");
        var label = $"{limitName} · {WindowLabel(windowName, duration)}";
        if (reset is { } resetAt && resetAt <= DateTimeOffset.UtcNow)
        {
            rows.Add(new QuotaRow(label, null, "사용 기간 만료"));
            return;
        }

        rows.Add(new QuotaRow(label, percent, reset is { } time
            ? QuotaRow.ResetNote(time)
            : "재설정 시각 없음"));
    }

    private static bool IsChatGptAccount(JsonElement result) =>
        result.ValueKind == JsonValueKind.Object &&
        result.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.Object &&
        ReadString(account, "type") == "chatgpt";

    private static void WriteRequest(StreamWriter input, int id, string method, object parameters)
    {
        input.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
        input.Flush();
    }

    private static JsonElement? ReadResponse(StreamReader output, int expectedId, CancellationToken cancellationToken)
    {
        var readBytes = 0;
        while (true)
        {
            var line = output.ReadLineAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            if (line is null)
                return null;
            readBytes += Encoding.UTF8.GetByteCount(line) + 1;
            if (readBytes > MaximumOutputBytes)
                throw new IOException("Codex app-server output exceeded the limit.");

            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("id", out var id) || !id.TryGetInt32(out var responseId) || responseId != expectedId)
                continue;
            return root.TryGetProperty("result", out var result) ? result.Clone() : null;
        }
    }

    private static async Task DrainAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var bytes = 0;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            bytes += Encoding.UTF8.GetByteCount(line) + 1;
            if (bytes > MaximumOutputBytes)
                return;
        }
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? ReadPositiveInt64(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt64(out var number) && number > 0 ? number : null;

    private static DateTimeOffset? ReadUnixTimestamp(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt64(out var seconds))
            return null;
        try { return DateTimeOffset.FromUnixTimeSeconds(seconds); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static string WindowLabel(string name, long? minutes) => minutes switch
    {
        60 => "1시간 한도",
        > 60 and < 1440 when minutes % 60 == 0 => $"{minutes / 60}시간 한도",
        1440 => "1일 한도",
        > 1440 when minutes % 1440 == 0 => $"{minutes / 1440}일 한도",
        > 0 => $"{minutes}분 한도",
        _ => name == "primary" ? "기본 한도" : "보조 한도"
    };

    private static Meter Unavailable(string detail) => new("—", "사용률", detail, null);
}
