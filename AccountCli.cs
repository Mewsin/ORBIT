using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbit;

internal static class AccountCli
{
    internal static string? PathFor(int provider)
    {
        string name=new[]{"codex.exe","claude.exe","agy.exe"}[provider];
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(provider==2 && Environment.GetEnvironmentVariable("ANTIGRAVITY_CLI_PATH") is string configured && Path.IsPathFullyQualified(configured) && Path.GetFileName(configured).Equals(name,StringComparison.OrdinalIgnoreCase) && File.Exists(configured))return configured;
        if (provider == 0 && RuntimeInformation.OSArchitecture == Architecture.X64)
        {
            // Keep the Codex login and usage client on the version shipped with ORBIT.
            string bundled = Path.Combine(AppContext.BaseDirectory, "tools", "codex", name);
            if (File.Exists(bundled)) return bundled;
        }

        string arch=RuntimeInformation.OSArchitecture==Architecture.Arm64?"arm64":"x64";
        string triple=arch=="arm64"?"aarch64-pc-windows-msvc":"x86_64-pc-windows-msvc";
        foreach(string dir in new[]{Path.Combine(home,".local","bin"),Path.Combine(local,"agy","bin")}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(p=>p.Trim().Trim('"')).Where(Path.IsPathFullyQualified)))
        {
            string direct=Path.Combine(dir,name);if(File.Exists(direct))return direct;
            if(provider!=0)continue;
            foreach(string prefix in new[]{Path.Combine(dir,"node_modules","@openai","codex","node_modules","@openai"),Path.Combine(dir,"node_modules","@openai")})
                foreach(string sub in new[]{"bin","codex"}){var nested=Path.Combine(prefix,"codex-win32-"+arch,"vendor",triple,sub,name);if(File.Exists(nested))return nested;}
        }
        return null;
    }
    internal static bool? ClaudeLoginStatus()
    {
        var exe=PathFor(1);if(exe==null)return null;
        try{
            using var cli=Process.Start(new ProcessStartInfo(exe,"auth status"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true});
            if(cli==null)return null;
            var output=cli.StandardOutput.ReadToEndAsync();cli.BeginErrorReadLine();
            if(!cli.WaitForExit(5000)){cli.Kill(true);return null;}
            using var doc=System.Text.Json.JsonDocument.Parse(output.GetAwaiter().GetResult());
            return doc.RootElement.TryGetProperty("loggedIn",out var state)?state.GetBoolean():null;
        }catch(Exception e) when(e is IOException or System.Text.Json.JsonException or InvalidOperationException or System.ComponentModel.Win32Exception){return null;}
    }
    internal static Process? Login(int id)
    {
        string exe=PathFor(id)??throw new FileNotFoundException();
        // agy opens its interactive sign-in flow on first launch; never send a model prompt.
        var info=new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)};
        foreach(var arg in id switch {0=>new[]{"login"},1=>new[]{"auth","login","--claudeai"},_=>Array.Empty<string>()})info.ArgumentList.Add(arg);
        return Process.Start(info);
    }
}
