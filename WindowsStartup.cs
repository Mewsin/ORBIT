using Microsoft.Win32;

namespace Orbit;

internal sealed class WindowsStartup(string executable, string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run")
{
    private const string Name = "ORBIT";
    private readonly string command = $"\"{Path.GetFullPath(executable)}\"";

    internal bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return string.Equals(key?.GetValue(Name) as string, command, StringComparison.OrdinalIgnoreCase);
    }

    internal void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue(Name, command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
