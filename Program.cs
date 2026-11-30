namespace Orbit;

internal sealed record QuotaRow(string Label, double? Percent, string Note);
internal sealed record Meter(string Value, string Unit, string Detail, double? Percent = null, IReadOnlyList<QuotaRow>? Rows = null, bool? SignedIn = null, DateTimeOffset? RetryAt = null);

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Dashboard());
    }
}
