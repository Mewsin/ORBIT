using Orbit;

internal static class LiveChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
        var valid = """
            {"observedAt":"2026-12-01T23:59:00Z","rate_limits":{"five_hour":{"used_percentage":12.5,"resets_at":1796270400},"seven_day":{"used_percentage":55,"resets_at":1796702400}}}
            """;
        var meter = ClaudeLiveUsage.Parse(valid, now);
        Check(meter?.Rows?.Select(row => row.Percent).SequenceEqual(new double?[] { 12.5, 55 }) == true,
            "parse fresh Claude statusline snapshot");
        Check(ClaudeLiveUsage.Parse(valid.Replace("23:59:00", "23:55:59"), now) is null,
            "reject stale Claude statusline snapshot");
        Check(ClaudeLiveUsage.Parse(valid.Replace("1796270400", "1796083199"), now) is { Rows.Count: 1 },
            "reject expired Claude statusline reset window");
        Check(ClaudeLiveUsage.Parse(valid.Replace("used_percentage\":12.5", "used_percentage\":101"), now) is {Rows.Count:1, Percent:55},
            "reject invalid Claude percentage but keep valid independent weekly limit");
        Check(ClaudeLiveUsage.Parse(valid.Replace("observedAt", "timestamp"), now) is null,
            "require observed timestamp in Claude statusline snapshot");

        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "claude-live.json");
        File.WriteAllText(path, valid);
        Check(ClaudeLiveUsage.ReadFile(path, now)?.Percent == 12.5, "read Claude statusline snapshot while writer permits sharing");
    }

    private static void Check(bool passed, string name)
    {
        if (!passed)
            throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("orbit-live-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
