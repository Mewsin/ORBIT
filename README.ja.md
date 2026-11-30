[한국어](README.md) · [English](README.en.md) · **日本語** · [简体中文](README.zh-CN.md)

# ORBIT · タスクバーで見る AI 利用状況

Codex、Claude Code、Antigravity の利用枠を Windows のタスクバーに並べて表示します。**설정 → 보기 모드**（設定 → 表示モード）で **사용량**（使用率、初期値）と **남은사용량**（残りの割合）を切り替えられます。週間枠とモデル別の枠は個別に表示されます。

[**Windows x64 版をダウンロード ↗**](https://github.com/Mewsin/ORBIT/releases/latest) · [ソースから実行](#ソースから実行) · [ライセンス](LICENSE)

![サービスごとに利用枠を並べたタスクバーの実画面](docs/images/taskbar.png)

### はじめに

1. リリースページから Windows x64 用 ZIP をダウンロードし、すべて展開して `Orbit.exe` を起動します。.NET ランタイムは同梱されています。
2. 利用するサービスの公式 CLI をインストールしてください。ログイン済みであればそのまま利用できます。ログインまたはアカウントの切り替えは **계정 로그인**（アカウントログイン）から行います。アプリの表示言語は韓国語です。
3. **설정 → 작업표시줄에 표시**（設定 → タスクバーに表示）を有効にします。メインモニターのタスクバーの空き領域に表示され、空きが足りない場合はそのすぐ上に表示されます。クリックすると詳細が開きます。

| サービス | 表示する内容 |
| --- | --- |
| Codex | ChatGPT アカウントに適用される期間別の利用率とリセット時刻 |
| Claude Code | 5 時間枠、週間枠、Fable などのモデル別週間枠 |
| Antigravity | `agy` が返すモデルグループごとの利用枠 |

接続済みのサービスだけを表示します。一時的な取得失敗ではカードは消えません。`—` は取得できないことを示し、0% やログアウトという意味ではありません。サービスは **계정 로그인** から追加できます。

<details open>
<summary><strong>ダッシュボードの表示例</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="各サービスの利用率とリセット時刻を表示するダッシュボード">

</details>

設定でサービスごとに **1・3・5・10・15 分**の更新間隔を選べます。初期値は **Codex 1 分・Claude 3 分・Antigravity 1 分**です。Claude が HTTP 429 を返した場合は `Retry-After` に従います。有効な待ち時間がなければ、5 分から最大 1 時間まで待機時間を延ばします。待機中は `F5` でも Claude へのリクエストは送信しません。

`×` で閉じても通知領域に常駐します。完全に終了するにはトレイアイコンを右クリックし、**종료**（終了）を選びます。

### ソースから実行

Windows と .NET 8 以降の SDK が必要です。

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
