[English](README.md) | [한국어](README.ko.md)

**[Multi 2.0.0](ToolboxUsageMulti/README.md)** · [Download source ZIP](https://github.com/CreamFrog910/codex-weekly-widget/archive/refs/heads/main.zip) · [Release notes](#multi-release-notes) · [Build](#build-requirements)

<p align="center">
  <img src="docs/multi/en-2-expanded.png" align="middle" alt="Expanded Multi showing 64% of the weekly Codex quota and 92.4% of the five-hour Gemini quota remaining, with reset countdowns">
  <img src="docs/multi/2-folded.png" align="middle" alt="Folded Multi showing the same two bars and percentages">
  <br>
  Multi demo · Expanded and folded
</p>

# Windows quota widgets

**[Anthropic use restrictions](CONTRIBUTING.md)** · No Anthropic tools in project work. The policy also restricts use of project materials by Anthropic and its agents.

See your remaining quota and time until reset above other windows. The ZIP contains both widgets’ source code from `main`. [Build the EXE locally](#build-requirements) for the widget you choose.

| Choose | What you get | Interface |
| --- | --- | --- |
| [Codex Weekly Widget 1.4.0](#original-widget) | A single weekly Codex bar with a countdown and reset credits | Korean |
| [Toolbox Usage Multi 2.0.0](ToolboxUsageMulti/README.md) | 1–10 bars for five-hour and weekly limits across Codex, Gemini Models and Claude + GPT | English or Korean |

To try the controls without signing in or reading account usage, start with the [Multi demo](#multi-demo).

## Build requirements

Use Windows x64, .NET Framework 4.8 and the C# compiler from Visual Studio 2022 Build Tools. Extract the ZIP and open PowerShell in the repository root, where you can see the `ToolboxUsageMulti` folder. Follow the steps for the [Multi demo](#multi-demo) or the [original widget](#build-and-run).

Both scripts compile from source without restoring NuGet packages. If the compiler is installed elsewhere, check `$csc` in the [original build script](build.ps1) or the [Multi build script](ToolboxUsageMulti/build.ps1).

**Live readings are optional in Multi.** The demo works offline. For live Codex readings, install the Codex desktop app for the current Windows user and sign in. For Google bars, sign in to Google Antigravity CLI at `$env:USERPROFILE\AppData\Local\agy\bin\agy.exe`. Multi checks each provider independently.

Neither widget asks for a password or API key, spends reset credits, registers itself to start with Windows, or changes system security settings.

## Multi demo

```powershell
.\ToolboxUsageMulti\build.ps1 -Test
.\ToolboxUsageMulti\build.ps1
.\ToolboxUsageMulti\ToolboxUsageMulti.exe --demo
```

The first command runs offline tests. The second builds the executable. The third opens a demo with sample data. On first launch, Multi shows the weekly Codex limit and the five-hour Gemini Models limit.

- Right-click the widget and choose **언어 · English** to switch from the default Korean interface. Use **Add bar** to choose a provider, model or group, and period. Drag `≡` to reorder bars or use `−` to remove one. You can also change the background in settings.
- The **percentage** shows the remaining quota. The white marker shows the fraction of time left in that period. Hover for details. A linked model shares its group's quota. Adding the same limit twice gives you two views of one allowance. Missing data and unsupported periods have their own states.
- For **live data**, run `.\ToolboxUsageMulti\ToolboxUsageMulti.exe` without `--demo`. Add `--capsule` to either command to start with a single folded weekly Codex bar. Multi queries each displayed provider once per refresh.
- Multi stores live and demo settings separately under `data` and `demo` beside the executable. Capsule changes last until exit. Choose **Exit widget** to stop the current instance. The settings window's `×` only closes settings.

See the [Multi guide](ToolboxUsageMulti/README.md) for launchers, keyboard controls, shared limits and settings recovery. The [verification notes](ToolboxUsageMulti/VERIFY.md) cover offline tests and their limits.

## Original widget

The original Korean widget shows the weekly quota remaining for the signed-in Codex account. Fold it to keep just the bar and percentage on screen.

| Expanded · 258 × 94 px | Folded · 120 × 32 px |
| --- | --- |
| ![Expanded Codex widget with 72% remaining](docs/expanded.png) | ![Folded Codex widget with 72% remaining](docs/folded.png) |

Both views use the same sample reading. It shows 72% of the weekly allowance remaining with 3 days and 12 hours until reset.

- The **mint bar** shows the remaining allowance. The white line marks the fraction of the week left and moves to the left as the reset approaches.
- The **number in the white circle** shows available reset credits. A `?` means the count is unavailable.
- If a reading fails, the widget displays a status such as `로그인 필요` (sign in), `주간 정보 없음` (weekly limit unavailable) or `조회 실패` (read failed). If only the reset time is missing, the percentage stays visible while the countdown and marker disappear.

### Build and run

```powershell
.\build.ps1 -Test
.\build.ps1
.\CodexWeeklyWidget.Fold.exe
```

The first command runs offline without using an account or opening a window. The second builds the executable in the repository root. The last command starts the widget and reads the signed-in account's limits.

| Action | Control |
| --- | --- |
| Fold | Click the terminal icon in the upper left. |
| Expand | Click the folded widget. |
| Move | Drag the widget. |
| Refresh, restore the default position or exit | Right-click and select `새로고침`, `기본 위치로 이동` or `종료`. |

Opening the executable again requests a refresh of the running widget. To stop it from PowerShell, run `.\CodexWeeklyWidget.Fold.exe --exit`.

### How the original widget reads limits

[Reader.cs](src/Reader.cs) starts the installed Codex app's `app-server` and sends `account/rateLimits/read` over standard input and output. [Quota.cs](src/Quota.cs) selects the 10,080-minute `codex` window, calculates `100 − usedPercent` and reads the reset time from `resetsAt`. The reset credit count comes from `rateLimitResetCredits.availableCount`.

After a successful reading with a reset time, the widget refreshes every two minutes and uses the PC clock for the countdown between readings. It hides the reading when the reset is due or the data reaches five minutes of age. Changes to the app package path, response format or fields available to the account can affect what the widget displays.

### Source and optional checks

The [source](src/) handles quota readings, rendering and Windows controls. The [assets](assets/) include the icon and graphics embedded in the executable. The [tests](tests/) separate the offline `-Test` suite from the following **live account checks**.

| PowerShell command | What it does |
| --- | --- |
| `.\build.ps1 -Live` | Prints live quota information to the console. |
| `.\build.ps1 -WindowTest` | Opens a test window and checks folding, expanding, positioning and refresh. |
| `.\build.ps1 -BlackTest` | Compares expanded and folded views on black and checks expanded pixels against a verified v1.3.0 build at `..\CodexWeeklyWidget-Resets\CodexWeeklyWidget.Resets.exe`. |

The regular build and `-Test` skip the live checks. `-BlackTest` requires the exact SHA-256 hash specified in [BlackWindow.cs](tests/BlackWindow.cs) and saves comparison images under `verification/`. These images and live console output can contain account usage. Keep them local along with original PSDs, personal screenshots, build outputs and account files.

## Multi release notes

**2.0.0** is the version in the [Multi source](ToolboxUsageMulti/src/Program.cs). It runs independently of the original widget. There is no 2.0.0 Git tag or prebuilt release.

- Arrange 1–10 bars for five-hour or weekly limits. Drag a handle in the expanded widget or use the keyboard in settings.
- Track Codex and Google Antigravity together. Bars for the same provider share one reading per refresh, even if they show different periods.
- Switch between English and Korean. Try layouts with sample data in the offline demo without changing your live settings.

See the [Multi guide](ToolboxUsageMulti/README.md) for controls and [offline verification](ToolboxUsageMulti/VERIFY.md) for test results.

## Original widget history

For the original widget alone, [download the v1.4.0 source ZIP](https://github.com/CreamFrog910/codex-weekly-widget/archive/refs/tags/v1.4.0.zip). Extract it and follow [Build and run](#build-and-run) in the extracted folder.

| Git tag | Change |
| --- | --- |
| [v1.4.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.4.0) | Fold and expand, with a 120 × 32 px compact view |
| [v1.3.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.3.0) | Reset credit badge |
| [v1.2.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.2.0) | White marker for remaining time |
| [v1.1.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.1.0) | Smoother borders and transparent background compositing |
| [v1.0.0](https://github.com/CreamFrog910/codex-weekly-widget/tree/v1.0.0) | Weekly quota and time until reset |

To build v1.3.0 alongside your current files, use a Git checkout with the tag available and a destination folder that does not yet exist.

```powershell
git worktree add --detach ..\CodexWeeklyWidget-Resets v1.3.0
& ..\CodexWeeklyWidget-Resets\build.ps1
```
