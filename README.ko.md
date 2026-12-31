[English](README.md) | [한국어](README.ko.md)

**[Multi 2.0.0](ToolboxUsageMulti/README.ko.md)** · [소스 ZIP 다운로드 (main)](https://github.com/CreamFrog910/codex-weekly-widget/archive/refs/heads/main.zip) · [릴리스 노트](#multi-릴리스-노트) · [빌드 방법](#빌드-준비)

<p align="center">
  <img src="docs/multi/ko-2-expanded.png" align="middle" alt="Codex 주간 한도 64%와 Gemini 5시간 한도 92.4%가 남은 상태에서 초기화까지의 시간을 함께 표시한 Multi 펼침 화면">
  <img src="docs/multi/2-folded.png" align="middle" alt="같은 두 한도의 막대와 잔여율만 표시한 Multi 접힘 화면">
  <br>
  Multi 모의 화면 · 펼침과 접힘
</p>

# Windows 한도 위젯

**남은 한도**와 **초기화까지 남은 시간**을 다른 창 위에 표시합니다. ZIP에는 `main` 브랜치의 두 위젯 소스가 들어 있습니다. 원하는 위젯의 [실행 파일을 직접 빌드](#빌드-준비)하세요.

| 위젯 | 표시할 수 있는 한도 | 언어 |
| --- | --- | --- |
| [Codex 주간 한도 위젯 1.4.0](#기존-위젯) | Codex 주간 한도 한 줄, 초기화까지 남은 시간과 사용 가능한 초기화 횟수 | 한국어 |
| [Toolbox Usage Multi 2.0.0](ToolboxUsageMulti/README.ko.md) | 사용량 바 1~10개로 Codex, Gemini Models, Claude + GPT의 5시간·주간 한도 확인 | 한국어·영어 |

로그인이나 계정 조회 없이 조작해 보려면 [Multi 모의 실행](#multi-모의-실행)부터 시작하세요.

## 빌드 준비

Windows x64에서 .NET Framework 4.8과 Visual Studio 2022 Build Tools의 C# 컴파일러를 사용합니다. ZIP의 압축을 풀고 `ToolboxUsageMulti` 폴더가 보이는 저장소 루트에서 PowerShell을 여세요. [Multi 모의 실행](#multi-모의-실행) 또는 [기존 위젯 빌드와 실행](#빌드와-실행)으로 이어가세요.

두 스크립트 모두 별도 NuGet 패키지 복원 없이 소스를 빌드합니다. 컴파일러 설치 위치가 다르면 [기존판 빌드 스크립트](build.ps1)나 [Multi 빌드 스크립트](ToolboxUsageMulti/build.ps1)의 `$csc` 경로를 확인하세요.

**Multi 모의 실행은 오프라인에서도 가능합니다.** 실제 Codex 한도를 보려면 현재 Windows 사용자로 Codex 데스크톱 앱을 설치하고 로그인하세요. Google 한도를 보려면 `$env:USERPROFILE\AppData\Local\agy\bin\agy.exe`에 설치된 Google Antigravity CLI에 로그인하세요. Multi는 두 공급자의 한도를 따로 조회합니다.

두 위젯 모두 비밀번호나 API 키 입력을 요구하지 않으며 초기화 횟수를 사용하지 않습니다. 자동 시작 등록이나 시스템 보안 설정 변경도 하지 않습니다.

## Multi 모의 실행

```powershell
.\ToolboxUsageMulti\build.ps1 -Test
.\ToolboxUsageMulti\build.ps1
.\ToolboxUsageMulti\ToolboxUsageMulti.exe --demo
```

첫 줄은 오프라인 검사, 둘째 줄은 실행 파일 빌드, 셋째 줄은 예시 데이터를 쓰는 모의 실행입니다. 처음에는 Codex 주간 한도와 Gemini Models 5시간 한도가 표시됩니다.

- **언어와 바 설정** — 위젯을 우클릭하면 설정이 열립니다. 기본 언어는 한국어이며 **언어 · English**를 누르면 영어로 바뀝니다. **바 추가**를 누르고 공급자, 모델 또는 그룹, 기간을 고르세요. `≡`를 끌어 순서를 바꾸고 `−`로 한 줄을 삭제합니다. 설정에서 배경색도 바꿀 수 있습니다.
- **수치 읽기** — 퍼센트는 남은 한도, 흰 눈금은 해당 기간에서 초기화까지 남은 시간의 비율입니다. 바에 마우스를 올리면 세부 정보가 보입니다. 연결 고리가 있는 모델은 그룹 한도를 공유합니다. 같은 한도를 두 번 표시해도 총량은 늘지 않습니다. 정보가 없거나 지원하지 않는 기간은 별도 상태로 표시합니다.
- **실제 한도 조회** — `--demo`를 빼고 `.\ToolboxUsageMulti\ToolboxUsageMulti.exe`를 실행합니다. 일반·모의 실행 모두 `--capsule`을 붙이면 Codex 주간 한 줄을 접은 상태로 시작합니다. 갱신할 때는 표시 중인 공급자마다 한 번씩 조회합니다.
- **저장과 종료** — 실행 파일 옆 `data`에는 일반 설정을, `demo`에는 모의 설정을 따로 저장합니다. 한 줄로 시작한 창의 변경 사항은 종료할 때까지만 유지합니다. **위젯 종료**를 누르면 현재 위젯이 종료되고 설정창의 `×`를 누르면 설정창만 닫힙니다.

실행 스크립트, 키보드 조작, 공유 한도와 설정 복구는 [Multi 사용 안내서](ToolboxUsageMulti/README.ko.md)에 정리했습니다. 오프라인 검사와 한계는 [검증 기록(영문)](ToolboxUsageMulti/VERIFY.md)에서 확인할 수 있습니다.

## 기존 위젯

기존 한국어 위젯은 로그인한 Codex 계정의 남은 주간 한도를 표시합니다. 접으면 사용량 바와 남은 퍼센트만 보입니다.

| 기본 보기 · 258 × 94 px | 축소 보기 · 120 × 32 px |
| --- | --- |
| ![주간 한도가 72% 남은 기본 보기](docs/expanded.png) | ![주간 한도가 72% 남은 축소 보기](docs/folded.png) |

두 이미지는 같은 예시 데이터로 그렸습니다. 주간 한도가 72% 남았고 다음 초기화까지 3일 12시간이 남은 경우입니다.

- **민트색 바**는 남은 한도입니다. 흰색 세로선은 한 주에서 남은 시간의 비율이며, 초기화가 다가올수록 왼쪽으로 이동합니다.
- **흰 원 안의 숫자**는 계정에서 사용할 수 있는 초기화 횟수입니다. 횟수가 제공되지 않으면 `?`로 표시합니다.
- 한도를 확인할 수 없으면 `로그인 필요`, `주간 정보 없음`, `조회 실패` 등 현재 상태를 표시합니다. 초기화 시각만 빠진 경우에는 퍼센트를 유지하고 시간 표시와 세로선을 생략합니다.

### 빌드와 실행

```powershell
.\build.ps1 -Test
.\build.ps1
.\CodexWeeklyWidget.Fold.exe
```

첫 줄은 계정을 사용하거나 창을 열지 않는 오프라인 검사입니다. 둘째 줄은 저장소 루트에 실행 파일을 만듭니다. 마지막 줄은 위젯을 시작하고 로그인한 계정의 실제 한도를 조회합니다.

| 작업 | 조작 |
| --- | --- |
| 접기 | 기본 보기 왼쪽 위의 터미널 아이콘 클릭 |
| 펼치기 | 축소판 클릭 |
| 위치 이동 | 위젯을 마우스로 드래그 |
| 새로고침, 기본 위치로 이동, 종료 | 위젯을 우클릭해 `새로고침`, `기본 위치로 이동` 또는 `종료` 선택 |

실행 파일을 한 번 더 열면 실행 중인 위젯에 새로고침을 요청합니다. PowerShell에서는 `.\CodexWeeklyWidget.Fold.exe --exit`로 종료할 수 있습니다.

### 기존 위젯의 조회 방식과 한계

[Reader.cs](src/Reader.cs)가 설치된 Codex 앱의 `app-server`를 시작하고 표준 입출력으로 `account/rateLimits/read`를 요청합니다. [Quota.cs](src/Quota.cs)는 `codex` 한도에서 10,080분인 주간 구간을 골라 `100 − usedPercent`로 잔여율을 계산하고 `resetsAt`에서 초기화 시각을 읽습니다. 사용 가능한 초기화 횟수는 `rateLimitResetCredits.availableCount`에서 읽습니다.

초기화 시각을 포함한 정상 조회 후 2분마다 갱신하며 그 사이에는 PC 시계로 남은 시간을 계산합니다. 초기화 시각이 지나거나 조회한 지 5분이 지난 값은 숨깁니다. 앱의 패키지 경로, 응답 형식, 계정에 제공되는 항목이 달라지면 일부 정보를 표시하지 못할 수 있습니다.

### 소스와 선택 검사

[src/](src/)에 조회, 화면 렌더링, Windows 창 제어 코드가 있습니다. [assets/](assets/)에는 실행 파일에 포함되는 아이콘과 화면 리소스가 있습니다. [tests/](tests/)에서는 오프라인 검사 `-Test`와 아래 **실제 계정 검사**를 구분합니다.

| PowerShell 명령 | 검사 내용 |
| --- | --- |
| `.\build.ps1 -Live` | 실제 한도를 콘솔에 출력합니다. |
| `.\build.ps1 -WindowTest` | 테스트 창을 열고 접기, 펼치기, 위치와 새로고침을 점검합니다. |
| `.\build.ps1 -BlackTest` | 검은 배경에서 기본판과 축소판을 비교하고 기본판 픽셀을 v1.3.0과 대조합니다. `..\CodexWeeklyWidget-Resets\CodexWeeklyWidget.Resets.exe`에 검증된 기준 실행 파일이 있어야 합니다. |

일반 빌드와 `-Test`에는 실제 계정 검사가 포함되지 않습니다. `-BlackTest`는 기준 파일의 SHA-256이 [BlackWindow.cs](tests/BlackWindow.cs)에 지정된 값과 일치해야 하며, 비교 이미지는 `verification/`에 저장합니다. 실제 조회 로그와 비교 이미지에는 계정 수치가 들어갈 수 있습니다. 이 자료와 원본 PSD, 사용자 캡처, 빌드 결과, 계정 파일은 로컬에서만 관리하세요.

## Multi 릴리스 노트

**2.0.0**은 [Multi 소스](ToolboxUsageMulti/src/Program.cs)에 표시된 버전입니다. 기존 위젯과 별도로 실행할 수 있습니다. 2.0.0 전용 Git 태그와 배포용 실행 파일은 없습니다.

- 5시간·주간 한도를 바 1~10개로 구성합니다. 펼친 위젯에서 손잡이를 끌거나 설정창에서 키보드로 순서를 바꿀 수 있습니다.
- Codex와 Google Antigravity 한도를 함께 확인합니다. 같은 공급자의 바는 표시 기간이 달라도 한 번의 조회 결과를 공유합니다.
- 한국어와 영어를 전환할 수 있습니다. 모의 실행에서는 일반 설정을 바꾸지 않고 예시 수치로 배치를 시험할 수 있습니다.

자세한 조작은 [Multi 사용 안내서](ToolboxUsageMulti/README.ko.md), 시험 결과는 [오프라인 검증 보고서(영문)](ToolboxUsageMulti/VERIFY.md)에서 확인하세요.

## 기존 위젯의 버전별 변경점

기존 위젯만 필요하면 [v1.4.0 소스 ZIP](https://github.com/CreamFrog910/codex-weekly-widget/archive/refs/tags/v1.4.0.zip)을 받으세요. 압축을 푼 폴더에서 [빌드와 실행](#빌드와-실행) 절차를 따르면 됩니다.

| Git 태그 | 변경점 |
| --- | --- |
| [v1.4.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.4.0) | 120 × 32 px 축소판과 접기·펼치기 |
| [v1.3.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.3.0) | 초기화 횟수 배지 |
| [v1.2.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.2.0) | 남은 시간을 나타내는 흰색 세로선 |
| [v1.1.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.1.0) | 테두리와 투명 배경 합성 개선 |
| [v1.0.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.0.0) | 주간 한도 및 초기화 시간 표시 |

이전 버전은 기존 파일을 덮어쓰지 않고 별도 폴더에 꺼낼 수 있습니다. 다음 예시는 Git 저장소에 v1.3.0 태그가 있고 대상 폴더가 아직 없을 때 별도로 빌드하는 방법입니다.

```powershell
git worktree add --detach ..\CodexWeeklyWidget-Resets v1.3.0
& ..\CodexWeeklyWidget-Resets\build.ps1
```
