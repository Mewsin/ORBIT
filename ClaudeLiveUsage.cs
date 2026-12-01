using System.Globalization;
using System.Text.Json;

namespace Orbit;

internal static class ClaudeLiveUsage
{
    internal static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(3);
    private const int MaximumFileBytes = 64 * 1024;

    internal static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitWidget", "claude-live.json");

    internal static Meter? Read(DateTimeOffset? now = null) => ReadFile(DefaultPath, now ?? DateTimeOffset.UtcNow);

    internal static Meter? ReadFile(string path, DateTimeOffset now)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is < 2 or > MaximumFileBytes)
                return null;
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var document = JsonDocument.Parse(stream);
            return Parse(document.RootElement, now);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (JsonException) { return null; }
    }

    internal static Meter? Parse(string json, DateTimeOffset now)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Parse(document.RootElement, now);
        }
        catch (JsonException) { return null; }
    }

    private static Meter? Parse(JsonElement root, DateTimeOffset now)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("observedAt", out var observed) || observed.ValueKind != JsonValueKind.String ||
            !DateTimeOffset.TryParse(observed.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var observedAt) ||
            observedAt > now.AddMinutes(1) || now - observedAt > MaximumAge ||
            !root.TryGetProperty("rate_limits", out var limits) || limits.ValueKind != JsonValueKind.Object)
            return null;

        var rows = new List<QuotaRow>();
        AddWindow(rows, limits, "five_hour", "5시간 한도", now);
        AddWindow(rows, limits, "seven_day", "7일 한도", now);
        if (rows.Count == 0)
            return null;

        var primary = rows[0];
        return new Meter($"{primary.Percent:0.#}%", primary.Label,
            $"Claude Code 상태줄 실시간 사용량 · {observedAt.LocalDateTime:HH:mm:ss} 관측", primary.Percent, rows);
    }

    private static void AddWindow(List<QuotaRow> rows, JsonElement limits, string property, string label, DateTimeOffset now)
    {
        if (!limits.TryGetProperty(property, out var window) || window.ValueKind != JsonValueKind.Object ||
            !window.TryGetProperty("used_percentage", out var used) || used.ValueKind != JsonValueKind.Number ||
            !used.TryGetDouble(out var percent) || !double.IsFinite(percent) || percent is < 0 or > 100 ||
            !window.TryGetProperty("resets_at", out var reset) || reset.ValueKind != JsonValueKind.Number ||
            !reset.TryGetInt64(out var unix))
            return;
        DateTimeOffset resetsAt;
        try { resetsAt = DateTimeOffset.FromUnixTimeSeconds(unix); }
        catch (ArgumentOutOfRangeException) { return; }
        if (resetsAt <= now)
            return;
        rows.Add(new QuotaRow(label, percent, QuotaRow.ResetNote(resetsAt)));
    }
}
