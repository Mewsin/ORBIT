using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Orbit;

internal static class AgyReport
{
    private const int UsageOutputLimit = 1024 * 1024;

    internal static Meter Read()
    {
        try
        {
            var executable = AccountCli.PathFor(2);
            if(executable is null)return new Meter("—","연결 필요","Antigravity CLI가 설치되어 있지 않습니다.",SignedIn:false);

            if (!TryGetVersion(executable, out var version) || version < new Version(1, 1, 11))
                return new Meter("—","조회 불가","CLI 버전 1.1.11 이상이 필요합니다.");

            var json = Run(executable, ["-p", "/usage", "--output-format", "json"], TimeSpan.FromSeconds(90), UsageOutputLimit);
            return json is not null && Parse(json) is { } meter ? meter : new Meter("—","조회 불가","로그인 또는 네트워크 상태를 확인하세요.");
        }
        catch (Exception)
        {
            return new Meter("—","조회 불가","계정 사용량 보고서를 가져오지 못했습니다.");
        }
    }

    internal static Meter? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("status", out var status) ||
                !string.Equals(status.GetString(), "SUCCESS", StringComparison.Ordinal) ||
                !root.TryGetProperty("command", out var command) ||
                !command.TryGetProperty("name", out var commandName) ||
                !string.Equals(commandName.GetString(), "usage", StringComparison.Ordinal) ||
                !command.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("groups", out var groups) ||
                groups.ValueKind != JsonValueKind.Array)
                return null;

            var bucketsFound = new List<Bucket>();
            foreach (var group in groups.EnumerateArray())
            {
                var groupName = ReadString(group, "name");
                if (!group.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var bucket in buckets.EnumerateArray())
                {
                    if (bucket.TryGetProperty("enabled", out var enabled) && enabled.ValueKind != JsonValueKind.True ||
                        !bucket.TryGetProperty("remaining_fraction", out var remaining) ||
                        !remaining.TryGetDouble(out var fraction) ||
                        double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction is < 0 or > 1)
                        continue;

                    var name = ReadString(bucket, "name");
                    if (string.IsNullOrWhiteSpace(groupName) || string.IsNullOrWhiteSpace(name))
                        continue;
                    bucketsFound.Add(new Bucket(groupName, name, ReadString(bucket, "window"), (1 - fraction) * 100, ReadString(bucket, "reset_time")));
                }
            }

            if (bucketsFound.Count == 0)
                return null;

            var selected = bucketsFound.MaxBy(bucket => bucket.Used)!;
            var rows = bucketsFound.Select(bucket => new QuotaRow(
                BucketLabel(bucket),
                bucket.Used,
                ResetText(bucket.ResetTime))).ToArray();
            return new Meter($"{selected.Used:0.#}%", "최대 사용률", $"agy · {BucketLabel(selected)}", selected.Used, rows);
        }
        catch (Exception e) when(e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool TryGetVersion(string executable, out Version version)
    {
        version = default!;
        var output = Run(executable, ["--version"], TimeSpan.FromSeconds(5), 8192);
        if (output is null)
            return false;

        var match = Regex.Match(output, @"(?<!\d)(\d+)\.(\d+)\.(\d+)(?!\d)");
        if(!match.Success || !Version.TryParse(match.Value,out var parsed))return false;
        version=parsed;return true;
    }

    private static string? Run(string executable, string[] arguments, TimeSpan timeout, int outputLimit)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);
        process.StartInfo.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";

        process.Start();
        process.BeginErrorReadLine();
        var outputTask = Task.Run(() => ReadOutput(process.StandardOutput.BaseStream, outputLimit));
        if (!process.WaitForExit((int)timeout.TotalMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            return null;
        }

        var output = outputTask.GetAwaiter().GetResult();
        return process.ExitCode == 0 && output is { TooLarge: false } ? output.Text : null;
    }

    private static Output ReadOutput(Stream stream, int limit)
    {
        var buffer = new byte[8192];
        using var output = new MemoryStream();
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > limit)
                return new Output(null, true);
            output.Write(buffer, 0, read);
        }
        return new Output(System.Text.Encoding.UTF8.GetString(output.ToArray()), false);
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string ResetText(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var reset)
            ? $"재설정 {reset.LocalDateTime:M/d HH:mm}"
            : "재설정 시각 없음";

    private static string BucketLabel(Bucket bucket) => bucket.Window?.ToLowerInvariant() switch
    {
        "weekly" or "7d" or "seven_day" => $"{bucket.Group} · 주간 사용률",
        "5h" or "five_hour" => $"{bucket.Group} · 5시간 사용률",
        _ => $"{bucket.Group} · {bucket.Name}"
    };

    private sealed record Bucket(string Group, string Name, string? Window, double Used, string? ResetTime);
    private sealed record Output(string? Text, bool TooLarge);
}
