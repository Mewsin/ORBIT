using System.Net.Http;

using Orbit;

internal static class RetryChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 11, 30, 3, 0, 0, TimeSpan.Zero);

        Check(RetryAt("30", now, 0) == now.AddSeconds(30), "honor positive Retry-After delta");
        Check(RetryAt("7200", now, 0) == now.AddHours(2), "honor Retry-After delta over one hour");
        Check(RetryAt("Mon, 30 Nov 2026 05:00:00 GMT", now, 0) == now.AddHours(2), "honor future Retry-After HTTP-date over one hour");
        Check(RetryAt(null, now, 0) == now.AddMinutes(5), "first missing Retry-After waits five minutes");
        Check(RetryAt("Mon, 30 Nov 2026 02:59:59 GMT", now, 1) == now.AddMinutes(10), "expired Retry-After date falls back");
        Check(RetryAt("0", now, 2) == now.AddMinutes(20), "zero Retry-After falls back");
        Check(RetryAt("invalid", now, 3) == now.AddMinutes(40), "invalid Retry-After falls back");
        Check(RetryAt(null, now, 4) == now.AddMinutes(60), "missing Retry-After caps exponential delay");
        Check(RetryAt(null, now, 99) == now.AddMinutes(60), "exponential delay remains capped");
    }

    private static DateTimeOffset RetryAt(string? retryAfter, DateTimeOffset now, int streak)
    {
        using var response = new HttpResponseMessage();
        if (retryAfter is not null)
            response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
        return ClaudeAccountUsage.RetryAt(response.Headers, now, streak);
    }

    private static void Check(bool passed, string name)
    {
        if (!passed)
            throw new InvalidOperationException(name);
    }
}
