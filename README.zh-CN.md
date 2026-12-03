[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · **简体中文**

# ORBIT · Windows 任务栏 AI 用量监视器

不用逐个打开账户页面，就能看到 Codex、Claude Code 和 Antigravity 的用量。在 **설정 → 보기 모드**（设置 → 显示模式）中可选择 **사용량**（已用，默认）或 **남은사용량**（剩余），百分比和进度条会同步切换。各项额度分别显示。

[**下载 Windows x64 版 ↗**](https://github.com/Mewsin/ORBIT/releases/latest) · [从源码运行](#从源码运行) · [许可证](LICENSE)

![任务栏实拍：各服务的额度周期与已用百分比](docs/images/taskbar.png)

### 快速开始

1. 从发布页下载 Windows x64 ZIP，完整解压后运行 `Orbit.exe`。无需单独安装 .NET 运行时。
2. Windows x64 构建内含官方 Codex 可执行文件，无需另装 Codex 或 Node.js。点击 **계정 로그인 → Codex** 登录。Claude Code 和 Antigravity（`agy`）使用各自已安装的 CLI。
3. 打开 **설정 → 작업표시줄에 표시**（设置 → 在任务栏显示）。在 **작업표시줄 모니터** 中可查看主显示器及当前显示位置，并选择目标屏幕。默认跟随主显示器。任务栏没有合适的空位时，小组件会显示在目标屏幕工作区底部。

| 服务 | 显示内容 |
| --- | --- |
| Codex | ChatGPT 账户返回的各周期用量与重置时间 |
| Claude Code | 5 小时限额、周限额，以及 Fable 等模型的专属周限额 |
| Antigravity | `agy` CLI 返回的各模型组用量与限额周期 |

仅显示已连接的服务。暂时无法查询用量时仍保留卡片；`—` 表示无法获取，不代表 0% 或已退出登录。可以通过 **계정 로그인** 添加其他服务。

在 **설정 → 보기 설정**（设置 → 显示设置）中可以勾选多个服务。隐藏服务不会退出登录，重启后仍保留选择。

在设置中的 **작업표시줄 디자인** 可调整圆角、边框宽度、边框颜色及背景颜色。更改立即生效并自动保存。

两种模式都按剩余额度显示警告：不超过 20% 为橙色，不超过 10% 为橙红色，低于 5% 为红色。

左键点击任务栏小组件可打开仪表板；右键选择 **새로고침**（刷新）可直接刷新，无需打开窗口。限流等待时间仍然有效。

**Codex 和 Claude 网页登录：** 在 **계정 로그인 → 웹 로그인** 中选择服务，在 ORBIT 内登录，再点击 **로그인 완료 · 사용량 가져오기**。两种方式均连接时，优先显示 CLI 用量。请在内置窗口中使用电子邮件登录。使用 Google 登录或连接 Antigravity 时，请选择 **계정 로그인 → CLI 로그인**。

在设置中启用 **윈도우 시작 시 자동 시작**，即可在当前用户登录 Windows 时自动启动 ORBIT。默认关闭。移动程序后，请从新位置重新启用。

<details open>
<summary><strong>仪表板预览</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="按服务和额度周期显示用量与重置时间的仪表板">

</details>

在设置中可以为每个服务分别选择 **1、3、5、10 或 15 分钟**的刷新间隔。默认值：**Codex 1 分钟、Claude 3 分钟、Antigravity 1 分钟**。Claude 返回 HTTP 429 时会按 `Retry-After` 指定的时间等待；如果没有有效的等待时间，则从 5 分钟开始逐步延长，最长 1 小时。等待期间按 `F5` 也不会向 Claude 发起请求。

关闭窗口后程序会继续在系统托盘运行；右键点击托盘图标，选择 **종료**（退出）即可完全退出。

### 从源码运行

需要 Windows 和 .NET 8 或更高版本的 SDK。

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
