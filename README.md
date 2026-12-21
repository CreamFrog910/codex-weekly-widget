# Codex 주간 한도 위젯

Windows 바탕화면에서 로그인한 Codex 계정의 **남은 주간 한도**와 **초기화까지 남은 시간**을 보여 주는 한국어 위젯입니다. 항상 위에 표시되며, 접으면 사용량 바와 남은 퍼센트만 보입니다.

| 기본 보기 · 258 × 94 px | 축소 보기 · 120 × 32 px |
| --- | --- |
| ![기본 보기](docs/expanded.png) | ![축소 보기](docs/folded.png) |

위 이미지는 같은 예시 데이터로 그렸습니다. 주간 한도가 72% 남았고, 다음 초기화까지 3일 12시간이 남은 경우입니다.

- **민트색 바**는 남은 한도입니다. 흰색 세로선은 한 주에서 남은 시간의 비율이며, 초기화가 다가올수록 왼쪽으로 이동합니다.
- **흰 원 안의 숫자**는 계정에서 사용할 수 있는 초기화 횟수입니다. 횟수가 제공되지 않으면 `?`로 표시합니다.
- 한도를 확인할 수 없으면 `로그인 필요`, `주간 정보 없음`, `조회 실패` 등 현재 상태를 표시합니다. 초기화 시각만 빠진 경우에는 퍼센트를 유지하고 시간 표시와 세로선을 생략합니다.

## 빌드와 실행

Windows x64에서 .NET Framework 4.8 계열과 Visual Studio 2022 Build Tools의 C# 컴파일러를 사용합니다. 실시간 조회에는 현재 Windows 사용자의 Codex 데스크톱 앱과 로그인된 계정이 필요합니다.

저장소 폴더에서 PowerShell로 실행합니다.

```powershell
.\build.ps1 -Test
.\build.ps1
.\CodexWeeklyWidget.Fold.exe
```

첫 줄은 계정이나 화면을 사용하지 않는 오프라인 검사입니다. 두 번째 줄은 저장소 루트에 실행 파일을 만듭니다. 별도 NuGet 패키지를 복원하지 않습니다. 빌드 도구가 다른 경로에 있다면 [build.ps1](build.ps1)의 `$csc` 경로를 확인하세요.

| 작업 | 조작 |
| --- | --- |
| 접기 | 기본 보기 왼쪽 위의 터미널 아이콘 클릭 |
| 펼치기 | 축소판 클릭 |
| 위치 이동 | 위젯을 마우스로 드래그 |
| 새로고침, 기본 위치로 이동, 종료 | 위젯을 우클릭해 메뉴 선택 |

실행 파일을 한 번 더 열면 같은 버전의 위젯을 새로고침합니다. PowerShell에서는 `.\CodexWeeklyWidget.Fold.exe --exit`로 종료할 수 있습니다.

## 조회 방식과 한계

[Reader.cs](src/Reader.cs)가 설치된 Codex 앱의 `app-server`에 표준 입출력으로 연결해 `account/rateLimits/read`를 요청합니다. [Quota.cs](src/Quota.cs)는 `codex` 한도에서 10,080분인 주간 구간을 선택하고 `100 − usedPercent`와 `resetsAt`을 사용합니다. 사용 가능한 초기화 횟수는 `rateLimitResetCredits.availableCount`에서 읽습니다.

정상 조회 후 2분마다 갱신하며 그 사이에는 PC 시계로 남은 시간을 계산합니다. 초기화 시각이 지나거나 조회한 지 5분이 지난 값은 숨깁니다. 앱의 패키지 경로, 응답 형식, 계정에 제공되는 항목이 달라지면 일부 정보를 표시하지 못할 수 있습니다.

위젯에 비밀번호나 API 키를 입력하지 않습니다. 위젯은 한도만 조회하며 초기화 횟수를 사용하지 않습니다. 자동 시작 등록이나 시스템 보안 설정 변경도 하지 않습니다.

## 파일과 검사

- [src/](src/)에 조회, 화면 렌더링, Windows 창 제어 코드가 있습니다. [assets/](assets/)에는 실행 파일에 포함되는 아이콘과 화면 리소스가 있습니다.
- [tests/](tests/)에서 오프라인 검사와 선택 실행하는 실제 계정 검사를 구분합니다. `.\build.ps1 -Live`는 실제 한도를 콘솔에 출력합니다. `.\build.ps1 -WindowTest`는 테스트 창을 열고 접기, 펼치기, 위치와 새로고침을 점검합니다.
- `.\build.ps1 -BlackTest`는 검은 배경에서 기본판과 축소판을 비교합니다. 이전 버전과 픽셀을 대조하므로 `..\CodexWeeklyWidget-Resets\CodexWeeklyWidget.Resets.exe`에 v1.3.0의 기준 실행 파일이 있어야 합니다. 이 비교 검사는 일반 빌드와 `-Test`에 포함되지 않습니다.
- 실제 조회 로그와 `verification/`의 검증 이미지에는 계정 수치가 들어갈 수 있습니다. 원본 PSD, 사용자 캡처, 빌드 결과와 계정 파일은 로컬에서만 관리합니다.

## 버전별 변경점

| Git 태그 | 변경점 |
| --- | --- |
| [v1.4.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.4.0) | 120 × 32 px 축소판과 접기·펼치기 |
| [v1.3.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.3.0) | 초기화 횟수 배지 |
| [v1.2.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.2.0) | 남은 시간을 나타내는 흰색 세로선 |
| [v1.1.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.1.0) | 테두리와 투명 배경 합성 개선 |
| [v1.0.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.0.0) | 주간 한도 및 초기화 시간 표시 |

이전 버전은 기존 파일을 덮어쓰지 않고 별도 폴더에 꺼낼 수 있습니다. 다음 예시는 대상 폴더가 아직 없을 때 v1.3.0을 분리해 빌드하는 방법입니다.

```powershell
git worktree add --detach ..\CodexWeeklyWidget-Resets v1.3.0
& ..\CodexWeeklyWidget-Resets\build.ps1
```
