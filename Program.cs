namespace Orbit;

internal sealed record QuotaRow(string Label, double? Percent, string Note);
internal sealed record Meter(string Value, string Unit, string Detail, double? Percent = null, IReadOnlyList<QuotaRow>? Rows = null, bool? SignedIn = null, DateTimeOffset? RetryAt = null)
{
    internal Meter ForDisplay(bool remaining)
    {
        var ordered=Rows?.GroupBy(r=>r.Label.Contains(" · ")?r.Label[..r.Label.IndexOf(" · ",StringComparison.Ordinal)]:"")
            .SelectMany(group=>group.OrderByDescending(r=>r.Label.Split(" · ")[^1].StartsWith("5시간 ",StringComparison.Ordinal))).ToArray();
        if(!remaining)return this with {Rows=ordered};
        static string Label(string s)=>s.Replace("최대 사용률","최소 잔여율").Replace("사용률","잔여율");
        double? left=100-Percent;
        return this with {Percent=left,Value=left.HasValue?$"{left:0.#}%":Value,Unit=Label(Unit),
            Rows=ordered?.Select(r=>r with {Label=Label(r.Label),Percent=100-r.Percent}).ToArray()};
    }
}

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Dashboard());
    }
}
