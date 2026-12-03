[한국어](README.md) · **English** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# ORBIT · AI usage for the Windows taskbar

See which limit you're approaching without opening three account pages. Under **설정 → 보기 모드** (Settings → View mode), choose **사용량** (used, default) or **남은사용량** (remaining) for bars and percentages. Each quota window has its own bar.

[**Download for Windows x64 ↗**](https://github.com/Mewsin/ORBIT/releases/latest) · [Build from source](#build-from-source) · [License](LICENSE)

![Actual taskbar strip with separate account and model quotas](docs/images/taskbar.png)

### Get started

1. Download the Windows x64 ZIP from Releases, extract the entire archive, and run `Orbit.exe`. The .NET runtime is included.
2. Windows x64 builds include the official Codex executable. Choose **계정 로그인 → Codex** to sign in without installing Codex or Node.js separately. Claude Code and Antigravity (`agy`) use their own installed CLIs. The app interface is in Korean.
3. Enable **설정 → 작업표시줄에 표시** (Settings → Show in taskbar). Under **작업표시줄 모니터**, choose a display or follow the primary monitor. The menu identifies the primary and target displays. Without a suitable taskbar gap, the strip sits at the bottom of the target work area.

| Provider | What you see |
| --- | --- |
| Codex | Usage windows and reset times reported for your ChatGPT account |
| Claude Code | Five-hour, weekly and model-specific weekly limits such as Fable, when reported |
| Antigravity | Quota windows for each model group reported by the `agy` CLI |

Only connected providers appear in the dashboard, taskbar and tray. A temporary fetch failure leaves the provider visible with `—` (unavailable, not zero or signed out). Add another provider from **계정 로그인**.

Select providers under **설정 → 보기 설정** (Settings → Display settings). Hiding a provider does not sign it out. Your selection is saved.

Use **작업표시줄 디자인** in Settings to customize the strip's corner radius, border width, border color and background. Changes apply immediately and are saved.

Warnings follow quota **remaining**, in either view: orange at ≤20%, orange-red at ≤10%, and red below 5%.

Left-click the taskbar strip to open the dashboard, or right-click and select **새로고침** (Refresh) to refresh without opening it. Rate-limit cooldowns still apply.

**Codex and Claude web sign-in:** Choose a service under **계정 로그인 → 웹 로그인**, sign in inside ORBIT, and click **로그인 완료 · 사용량 가져오기**. Web sign-in works without a CLI connection. ORBIT prefers CLI usage if both sources are available. Use email in the embedded window or use CLI sign-in if you sign in with Google. Connect Antigravity through **계정 로그인 → CLI 로그인**.

Enable **윈도우 시작 시 자동 시작** in Settings to start ORBIT when you sign in to Windows. It is off by default. After moving the executable, enable it again from the new location.

<details open>
<summary><strong>Dashboard preview</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="ORBIT dashboard with provider cards and individual reset times">

</details>

Choose a refresh interval of **1, 3, 5, 10 or 15 minutes** for each provider in Settings. Defaults: **Codex 1 min · Claude 3 min · Antigravity 1 min**. On HTTP 429, Claude waits for `Retry-After`. Without a valid delay, it backs off from five minutes up to one hour. `F5` does not bypass the cooldown.

Closing the window keeps ORBIT in the notification area; right-click its tray icon and choose **종료** (Exit) to quit.

### Build from source

On Windows with the .NET 8 SDK or later:

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
