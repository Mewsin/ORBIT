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
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
            throw new InvalidOperationException(name);
    }
}
