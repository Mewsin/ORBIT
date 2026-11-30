**한국어** · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# ORBIT · AI 사용량 위젯

**다음 한도까지 얼마나 남았는지, 작업표시줄에서 확인하세요.** ORBIT은 로그인한 Codex, Claude Code, Antigravity 계정의 한도를 읽어 오는 Windows 위젯입니다. 막대와 퍼센트는 **이미 사용한 비율**입니다. 전체 주간 한도와 Fable 주간 한도처럼 서로 다른 한도를 합산하지 않습니다.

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

계정에서 반환하는 항목만 표시합니다. `—`는 **확인할 수 없음**이며 0%가 아닙니다. 아래 이미지는 실제 화면을 캡처한 예시입니다.

<details open>
<summary><strong>대시보드 미리보기</strong></summary>

<img src="docs/images/dashboard.png" width="400" alt="서비스별 사용률과 재설정 시각이 분리된 ORBIT 대시보드">

</details>

기본 갱신 주기는 1분입니다. `F5`로 즉시 조회할 수 있습니다. `×`는 창을 트레이로 숨기며, 완전히 종료하려면 트레이 아이콘을 우클릭해 **종료**를 선택하세요.

### 소스 빌드

Windows에서 .NET 8 SDK 이상으로 실행합니다.

```powershell
dotnet run --project Orbit.csproj
dotnet run --project tests/Orbit.Checks.csproj -c Release
```
