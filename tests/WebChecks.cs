using Orbit;

internal static class WebChecks
{
    internal static void Run()
    {
        var start = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
        var oauth = new ProviderSchedule(3, start.AddMinutes(9));
        var web = new ProviderSchedule(3);

        Check(!oauth.TryStart(start, true), "OAuth retry deadline remains authoritative during manual refresh");
        Check(web.TryStart(start, true), "web fallback schedules independently from OAuth cooldown");
        web.Complete(start, start.AddMinutes(6));

        var restoredWeb = new ProviderSchedule(3, start.AddMinutes(6));
        Check(!restoredWeb.TryStart(start.AddMinutes(5), true), "persisted web cooldown blocks startup and manual reads");
        Check(restoredWeb.TryStart(start.AddMinutes(6), false), "web reading resumes when persisted cooldown expires");
        restoredWeb.Complete(start.AddMinutes(6), null);
        Check(!restoredWeb.TryStart(start.AddMinutes(7), false), "web scheduler prevents normal-refresh spam");
        Check(restoredWeb.TryStart(start.AddMinutes(7), true), "manual refresh may bypass only the web interval");

        var meter = CodexSource.ParseWeb("""
            {"rate_limit":{"primary_window":{"used_percent":30,"limit_window_seconds":18000},
            "secondary_window":{"used_percent":"unavailable"}},
            "additional_rate_limits":[{"limit_name":"Review","rate_limit":{"secondary_window":{"used_percent":6,"limit_window_seconds":604800}}}]}
            """);
        Check(meter is { Percent:30, Rows.Count:2 } && meter.Rows[0].Label.Contains("5시간") &&
            meter.Rows[1] is { Label:"Review · 7일 한도", Percent:6 }, "parse Codex web quota windows");
        Check(CodexSource.ParseWeb("""{"rate_limit":{"primary_window":{"used_percent":null}}}""") is null,
            "missing Codex web usage does not become zero");
        Check(ProviderWebSession.IsUsageRequest(0,"https://chatgpt.com/backend-api/wham/usage") &&
            ProviderWebSession.IsUsageRequest(1,"https://claude.ai/api/organizations/11111111-1111-1111-1111-111111111111/usage") &&
            !ProviderWebSession.IsUsageRequest(0,"https://chatgpt.com:444/backend-api/wham/usage") &&
            !ProviderWebSession.IsUsageRequest(1,"https://example.com/api/organizations/11111111-1111-1111-1111-111111111111/usage"),
            "embedded browser accepts only first-party quota responses");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
            throw new InvalidOperationException(name);
    }
}
