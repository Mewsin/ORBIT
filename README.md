**한국어** · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# ORBIT · AI 사용량 위젯

**다음 한도까지 얼마나 남았는지, 작업표시줄에서 확인하세요.** ORBIT은 로그인한 Codex, Claude Code, Antigravity 계정의 한도를 읽어 오는 Windows 위젯입니다. **설정 → 보기 모드**에서 **사용량**(기본) 또는 **남은사용량**을 선택하면 막대와 퍼센트가 함께 바뀝니다. 서로 다른 한도는 합산하지 않습니다.

[**Windows x64 다운로드 ↗**](https://github.com/Mewsin/ORBIT/releases/latest) · [소스 빌드](#소스-빌드) · [라이선스](LICENSE)

![작업표시줄의 서비스 아이콘과 기간별 사용률 막대](docs/images/taskbar.png)

### 처음 실행하기

1. 릴리스에서 Windows x64 ZIP을 내려받아 **압축을 모두 풀고 `Orbit.exe`**를 실행하세요. 배포본에는 .NET 런타임이 포함되어 있습니다.
2. 사용할 서비스의 공식 CLI(Codex, Claude Code, Antigravity `agy`)가 설치되어 있어야 합니다. 기존 로그인은 자동으로 사용하며, 새 계정으로 연결하려면 **계정 로그인**에서 서비스를 선택합니다.
3. **설정 → 작업표시줄에 표시**를 켜세요. 주 모니터 작업표시줄의 빈 공간에 한도가 나타납니다. 빈 공간이 부족하면 바로 위에 표시됩니다. 요약을 클릭하면 전체 위젯이 열립니다.

### 어떤 값을 보여주나요?

| 서비스 | 계정에서 읽는 데이터 |
| --- | --- |
| **Codex** | ChatGPT 계정에 적용되는 사용 기간별 한도 및 재설정 시각 |
| **Claude Code** | 5시간·주간 한도와 Fable 등 모델 전용 주간 한도 |
| **Antigravity** | Gemini, Claude/GPT 등 모델 그룹별 사용 한도 |

대시보드·작업표시줄·트레이에는 연결된 서비스만 표시합니다. 연결된 계정의 조회가 잠시 실패하면 카드는 유지하며 `—`로 표시합니다. 이는 **사용량 확인 불가**이지 0%나 로그아웃이 아닙니다. 다른 서비스는 **계정 로그인**에서 추가하세요.

<details open>
<summary><strong>대시보드 미리보기</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="서비스별 사용률과 재설정 시각이 분리된 ORBIT 대시보드">

</details>

설정에서 서비스별 자동 갱신 간격을 **1·3·5·10·15분** 중 선택할 수 있습니다. 기본값은 **Codex 1분 · Claude 3분 · Antigravity 1분**입니다. Claude 조회가 HTTP 429로 제한되면 서버의 `Retry-After`까지 기다립니다. 유효한 대기 시간이 없으면 5분부터 최대 1시간까지 대기를 늘립니다. 대기 중에는 `F5`를 눌러도 Claude에 요청하지 않습니다.

`×`는 창을 트레이로 숨기며, 완전히 종료하려면 트레이 아이콘을 우클릭해 **종료**를 선택하세요.

### 소스 빌드

Windows에서 .NET 8 SDK 이상으로 실행합니다.

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
