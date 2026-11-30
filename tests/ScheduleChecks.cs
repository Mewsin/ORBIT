using Orbit;

internal static class ScheduleChecks
{
    internal static void Run()
    {
        var start = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        var schedule = new ProviderSchedule(3);

        Check(schedule.TryStart(start, false), "initial provider refresh is due");
        Check(!schedule.TryStart(start, true), "overlapping provider refresh is skipped");
        schedule.Complete(start, null);
        Check(!schedule.TryStart(start.AddMinutes(2), false), "provider interval delays only that provider");
        Check(schedule.TryStart(start.AddMinutes(2), true), "manual refresh bypasses interval");
        schedule.Complete(start.AddMinutes(2), start.AddMinutes(10));
        Check(!schedule.TryStart(start.AddMinutes(9), true), "manual refresh never bypasses cooldown");
        Check(schedule.TryStart(start.AddMinutes(10), true), "refresh resumes at absolute cooldown deadline");
        schedule.Complete(start.AddMinutes(10), null);

        var codex = new ProviderSchedule(1);
        var claude = new ProviderSchedule(3);
        Check(codex.TryStart(start, false) && claude.TryStart(start, false), "providers refresh independently");
        codex.Complete(start, null);
        claude.Complete(start, null);
        Check(codex.TryStart(start.AddMinutes(1), false), "short provider interval does not wait for peers");
        Check(!claude.TryStart(start.AddMinutes(1), false), "long provider interval retains its own deadline");

        var restored = new ProviderSchedule(1, start.AddMinutes(5));
        Check(!restored.TryStart(start.AddMinutes(4), true), "persisted future cooldown survives restart");
        Check(restored.TryStart(start.AddMinutes(5), true), "persisted cooldown expires at its deadline");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
            throw new InvalidOperationException(name);
    }
}
