[English](README.md) | [한국어](README.ko.md)

**[Multi 2.0.0](src/Program.cs)** · [Download source ZIP](https://github.com/CreamFrog910/codex-weekly-widget/archive/refs/heads/main.zip) · [Release notes](#release-notes) · [Build](#build-and-try-the-demo)

<p align="center">
  <img src="../docs/multi/en-2-expanded.png" align="middle" alt="Expanded widget showing 64% of the weekly Codex quota and 92.4% of the 5-hour Gemini quota remaining, with reset timers">
  <img src="../docs/multi/2-folded.png" align="middle" alt="Folded widget with the same two bars and percentages">
  <br>
  Multi demo · Expanded and folded
</p>

# Toolbox Usage Multi 2.0.0

Keep **1–10 quota bars** in one Windows desktop widget. The default view shows **Codex weekly** above **Gemini Models 5-hour**. Each bar shows how much quota remains. You can try every control with sample data before connecting a provider.

For a smaller feature set focused on the Codex weekly limit, see the [original widget](../README.md).

## Build and try the demo

Use **Windows x64**, **.NET Framework 4.8** and the **Visual Studio 2022 Build Tools** C# compiler. The ZIP contains the current `main` source for both widgets. Extract it and open PowerShell in the `ToolboxUsageMulti` folder to build the Multi executable. If you already have Multi open, exit it before rebuilding.

```powershell
.\build.ps1
.\ToolboxUsageMulti.exe --demo
```

The first command builds the executable in this folder. If the compiler is missing, check the Roslyn path in [build.ps1](build.ps1). The second command starts an offline demo with sample readings. On first launch the interface is in Korean. **Right-click** the widget and choose **언어 · English** to switch to English.

## Choose a launch mode

After building, open a file in this folder or pass the corresponding options to `ToolboxUsageMulti.exe`.

| File | Options | Initial view | Preferences |
| --- | --- | --- | --- |
| `ToolboxUsageMulti.exe` | None | Live readings for your saved bars | `data/` |
| `모의 실행.cmd` | `--demo` | Sample readings for your demo bars | `demo/` |
| `Codex 한 줄 실행.cmd` | `--capsule` | One folded Codex weekly bar with live data | In memory until exit |
| `Codex 한 줄 모의 실행.cmd` | `--demo --capsule` | The same folded bar with sample data | In memory until exit |

The four modes run independently. Reopening the same standard mode requests a refresh in its existing window. Reopening a capsule leaves the existing capsule as it is.

### Live readings

Sign in to each provider you want to display. Multi checks for the current Windows user's **Codex desktop app** and the signed **Google Antigravity CLI** at `$env:USERPROFILE\AppData\Local\agy\bin\agy.exe`. It reads Codex limits from the app server and Google limits through `agy usage --json`. You can remove a provider's bars if you only use the other one.

The widget reads usage automatically. It does not install clients, sign you in, create conversations or change your active model or account settings. If a bar says **Check app** or **Sign in**, check that provider's installation or login, then select **Refresh** in settings.

## Arrange the bars

![Demo settings showing four of five bars, each with a drag handle, provider, model or group, period and remove button](../docs/multi/settings-en.png)

1. **Right-click** the widget to open settings. Select **+ Add bar** to create a Codex 5-hour bar. Choose a provider, model or group, and period. You can repeat the same selection.
2. Select `−` to remove just that row. You must keep at least one bar and can add up to ten. Only the list scrolls, so the refresh, background, language, close and exit controls stay in reach.
3. Drag `≡` to the insertion line. Pause near the top or bottom of the list to scroll. With the handle focused, press `↑` or `↓`. You can also use `Alt+↑` or `Alt+↓` within a row when its menus are closed.
4. In the expanded widget, drag the `≡` handle on the left of a bar to reorder it. Click the icon above a bar to fold the whole widget. Click a folded bar to expand it. Drag elsewhere to move the window.
5. Select one of nine background colors or choose **Custom…**. The language button switches between English and Korean.

## Read the numbers

The **bar and percentage** show remaining quota. The **white tick** shows the fraction of the period left until reset. Hover over a row for the full name, period, sharing details, reading time and available reset information, including Codex reset credits when supplied.

- **OpenAI** — Multi looks for both Codex periods in one account response. It uses the 300-minute window for 5 hours and the 10,080-minute window for the week.
- **Google** — Multi checks the 5-hour and weekly limits for the **Gemini Models** and **Claude + GPT** groups. An individual model shows its group's shared quota only when the response confirms membership. A chain icon marks that link in the expanded view. Long model names may be shortened on the bar.
- Repeating a bar does not increase your quota. **Unsupported** means the selected period is unavailable. **Unverified** means Multi could not confirm the model's group. `0%` means the quota is exhausted. Errors and expired readings have their own labels.
- Each widget reads each displayed provider once per refresh cycle, even with duplicate bars. Checks normally run every 120 seconds, with a retry after 60 seconds on failure or an earlier check at reset. Readings expire after five minutes or at reset, whichever comes first. Removing a provider's last bar stops its checks.

## Exit, restore settings or switch back

- **Close settings** and **X** close only the settings window. **Exit widget** closes this instance and stops its own checks. **Shift+right-click** also offers **Quit** and **Restore default position**.
- Standard live and demo modes save bar IDs, order, selections, language and background color in their respective folders. Multi tries `settings.json`, then its backup `settings.bak`, then the defaults. These files contain no account readings.
- To return to an earlier widget, exit Multi and open your previous executable. If you have Smooth, open `ToolboxUsageClear.exe` in its original folder. Multi leaves earlier files, shortcuts and settings in place and does not import them.

See the [offline verification report](VERIFY.md) for test commands, display sizes, coverage and locally generated examples.

## Release notes

**Multi 2.0.0** runs independently of the [original Codex weekly widget](../README.md). The version refers to the source on `main`. There is no 2.0.0 Git tag or prebuilt release.

- Combine 1–10 Codex and Google quota bars in one window. Drag to reorder them in the widget or use the keyboard in settings.
- Show 5-hour and weekly limits together. Bars for the same provider share one reading per refresh.
- Try a layout offline. The demo saves its settings separately from the live widget.
