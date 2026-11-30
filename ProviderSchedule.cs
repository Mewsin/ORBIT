namespace Orbit;

internal sealed class ProviderSchedule
{
    internal static readonly int[] AllowedIntervals = [1, 3, 5, 10, 15];

    private DateTimeOffset? nextRefresh;

    internal ProviderSchedule(int intervalMinutes, DateTimeOffset? retryAt = null)
    {
        IntervalMinutes = NormalizeInterval(intervalMinutes);
        RetryAt = retryAt;
    }

    internal int IntervalMinutes { get; private set; }
    internal DateTimeOffset? RetryAt { get; private set; }
    internal bool IsRefreshing { get; private set; }

    internal void SetInterval(int intervalMinutes, DateTimeOffset now)
    {
        IntervalMinutes = NormalizeInterval(intervalMinutes);
        nextRefresh = now.AddMinutes(IntervalMinutes);
    }

    internal bool TryStart(DateTimeOffset now, bool bypassInterval)
    {
        if (IsRefreshing || (RetryAt is { } retryAt && now < retryAt))
            return false;
        if (!bypassInterval && nextRefresh is { } next && now < next)
            return false;

        IsRefreshing = true;
        return true;
    }

    internal void Complete(DateTimeOffset now, DateTimeOffset? retryAt)
    {
        IsRefreshing = false;
        RetryAt = retryAt is { } deadline && deadline > now ? deadline : null;
        nextRefresh = now.AddMinutes(IntervalMinutes);
    }

    internal void Cancel()
    {
        IsRefreshing = false;
    }

    private static int NormalizeInterval(int intervalMinutes) =>
        AllowedIntervals.Contains(intervalMinutes) ? intervalMinutes : 1;
}
