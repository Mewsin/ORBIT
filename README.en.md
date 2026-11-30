[한국어](README.md) · **English** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# ORBIT · AI usage for the Windows taskbar

See which limit you're approaching without opening three account pages. ORBIT shows **quota used**, not quota remaining. A weekly account limit and a model-specific limit are separate bars, even when both reset on the same day.

[**Download for Windows x64 ↗**](https://github.com/Mewsin/ORBIT/releases/latest) · [Build from source](#build-from-source) · [License](LICENSE)

![Actual taskbar strip with separate account and model quotas](docs/images/taskbar.png)

### Get started

1. Download the Windows x64 ZIP from Releases, extract the entire archive, and run `Orbit.exe`. The .NET runtime is included.
2. Install the official CLI for each service you use. ORBIT uses existing sign-ins. To sign in or switch accounts, open **계정 로그인** (Account login) and select a provider. The app interface is in Korean.
3. Enable **설정 → 작업표시줄에 표시** (Settings → Show in taskbar). The strip overlays unused space on the primary taskbar, or sits just above it when there isn't enough room. Click it to open the dashboard.

| Provider | What you see |
| --- | --- |
| Codex | Usage windows and reset times reported for your ChatGPT account |
| Claude Code | Five-hour, weekly and model-specific weekly limits such as Fable, when reported |
| Antigravity | Quota windows for each model group reported by the `agy` CLI |

`—` means unavailable, not zero. The screenshots are snapshots of a real session; your plan may report different windows.

<details open>
<summary><strong>Dashboard preview</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="ORBIT dashboard with provider cards and individual reset times">

</details>

Usage refreshes once a minute by default. Press `F5` to refresh now. Closing the window keeps ORBIT in the notification area; right-click its tray icon and choose **종료** (Exit) to quit.

### Build from source

On Windows with the .NET 8 SDK or later:

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
