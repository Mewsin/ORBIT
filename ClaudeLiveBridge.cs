using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orbit;

internal static class ClaudeLiveBridge
{
    private const string WrapperName = "Orbit-ClaudeStatus.ps1";

    internal static void Install()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Claude live status integration is supported only on Windows.");

        var source = Path.Combine(AppContext.BaseDirectory, "scripts", WrapperName);
        if (!File.Exists(source))
            throw new FileNotFoundException("The Claude status wrapper was not found in the application scripts directory.", source);

        var claudeDirectory = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(claudeDirectory))
            claudeDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var settingsPath = Path.Combine(claudeDirectory, "settings.json");
        var destinationDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitWidget");
        var destination = Path.Combine(destinationDirectory, WrapperName);

        JsonObject settings;
        if (File.Exists(settingsPath))
        {
            try
            {
                settings = JsonNode.Parse(File.ReadAllText(settingsPath)) as JsonObject
                    ?? throw new InvalidOperationException("Claude settings.json must contain a JSON object.");
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException("Claude settings.json contains invalid JSON.", exception);
            }
        }
        else
        {
            settings = new JsonObject();
        }

        string? originalCommand = null;
        if (settings["statusLine"] is JsonNode statusLine)
        {
            if (statusLine is not JsonObject statusLineObject ||
                !string.Equals(statusLineObject["type"]?.GetValue<string>(), "command", StringComparison.Ordinal) ||
                statusLineObject["command"] is not JsonValue commandValue ||
                !commandValue.TryGetValue<string>(out originalCommand) ||
                string.IsNullOrWhiteSpace(originalCommand))
                throw new InvalidOperationException("Claude live status integration requires statusLine to be a command with a non-empty command value.");

            if (IsOrbitWrapper(originalCommand))
            {
                Directory.CreateDirectory(destinationDirectory);
                File.Copy(source, destination, true);
                return;
            }
        }
        else
        {
            settings["statusLine"]=new JsonObject{["type"]="command"};
            originalCommand="echo ORBIT";
        }

        Directory.CreateDirectory(destinationDirectory);
        File.Copy(source, destination, true);

        var commandBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(originalCommand));
        var wrapperCommand = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{destination}\" -OriginalCommandBase64 {commandBase64}";
        ((JsonObject)settings["statusLine"]!)["command"] = wrapperCommand;

        Directory.CreateDirectory(claudeDirectory);
        var temporary = settingsPath + ".orbit.tmp";
        try
        {
            File.WriteAllText(temporary, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(temporary, settingsPath, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static bool IsOrbitWrapper(string command) =>
        command.IndexOf(WrapperName, StringComparison.OrdinalIgnoreCase) >= 0 &&
        command.IndexOf("OriginalCommandBase64", StringComparison.OrdinalIgnoreCase) >= 0;
}
