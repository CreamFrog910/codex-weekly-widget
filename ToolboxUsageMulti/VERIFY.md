# Offline verification of Toolbox Usage Multi 2.0.0

[English guide](README.md) | [Korean guide](README.ko.md)

This report records the original Windows x64 verification run for Multi 2.0.0. The tests used synthetic readings, isolated demo windows and local test processes. They did not access live accounts, query real usage, start provider clients or interact with a user's running widget.

## Reference files

| File from the verification run | SHA-256 |
| --- | --- |
| `ToolboxUsageMulti.exe` 2.0.0.0 | `98F5569E19FB7F1E84DF10AF59BF8F38A5F3173B5A47CF634CC7C9E3D53F84E9` |
| `assets/Widget.ico` | `1EA441BBDE09A4CA245B5D7A49C5507F82D8FD2EDFED2FD5CEEC810B17451B2C` |
| Existing Smooth 1.9.1.0 executable | `8B9F1674849B1C0B5B415DDEFDAC19264220049F5F5BF3431B7C4B0B101871EF` |

The hashes identify the files checked in that environment. The repository includes the icon and source files. Build the Multi executable locally. Smooth was an existing installation used to check that the earlier version remained intact.

## Results

- **Isolation and rebuild.** Multi used its own process name, version, manifest, mutexes and events. Regenerating the three-bar icon and rebuilding the executable produced matching SHA-256 hashes. The existing Smooth executable and shortcut hashes stayed unchanged.
- **Preferences and recovery.** The tests checked the two default bars, then saved and restored 1, 2, 5 and 10 bars. They verified order, unique IDs, language, color, selections, deep copies and repeated selections. They rejected lists with 0 or 11 bars and duplicate IDs, and recovered from the backup when the main file was damaged or oversized.
- **Provider data.** A local test process exchanged JSON Lines messages for initialization and quota reads. The tests rejected late responses after sign-out or an account change. They covered the 300-minute and 10,080-minute windows in either order, missing or conflicting windows, zero remaining quota and invalid values. Google fixtures covered groups, individual models and conflicting group membership.
- **Shared readings.** Both a mixed ten-bar layout and ten identical selections used one read per active provider per cycle, with zero duplicates. Tests covered manual and scheduled checks, reactivation, early resets, retries, expiry, cancellation during a read, discarded late results and continued operation of the other provider.
- **Window interaction.** At 120 DPI the tests sent mouse and keyboard messages to the handles of isolated WinForms demo windows. They dragged both types of handle in both directions, moved between handle centers and scrolled automatically between the first and last settings rows. They distinguished moving the window from folding it and checked add/remove limits, selections, fixed footer controls, nine colors, both languages, restart, closing settings and exiting the widget. The final settings test passed four consecutive runs. During auto-scroll the test code filtered unrelated mouse-move messages sent to that window while the handle was held. The actual WinForms timer drove scrolling.
- **Executable launch.** An isolated copy of the built executable opened in demo mode. The folded capsule measured 120 × 26 pixels, the default two-bar window measured 258 × 112 and the window restored with ten bars measured 258 × 512. Tests confirmed separate demo storage, no persistent capsule settings, clean exit and all 16 embedded icon sizes.
- **Rendering.** The production renderer processed 576 combinations of 96, 120, 144 and 192 DPI, two languages, nine backgrounds, four bar counts and two view modes. Including additional model names, periods and error cases, the run measured 6,598 text bounds and performed 1,762,487 checks. These covered a continuous outline, vertical symmetry of each bar, white tick placement, right-aligned percentages, text contrast of at least 4.5:1 and separate click targets.

### Window dimensions in physical pixels

| Bars | Expanded | Folded |
| --- | --- | --- |
| 1 | 258 × 62 | 120 × 26 |
| 2 | 258 × 112 | 120 × 42 |
| 5 | 258 × 262 | 120 × 90 |
| 10 | 258 × 512 | 120 × 170 |

The physical display ran at **125% (120 DPI)**. The other scaling factors were inputs to the renderer. The widget keeps its physical pixel dimensions. The run did not move a physical mouse, move windows between monitors with different scaling factors, authenticate accounts or check online results.

## Repeat the checks

Use PowerShell in the `ToolboxUsageMulti` folder on Windows x64 with .NET Framework 4.8 and the Roslyn compiler from Visual Studio 2022 Build Tools. Exit Multi before rebuilding. The launch test stops if the corresponding demo mode is already running, so it will not control an existing instance.

```powershell
.\build.ps1
.\build.ps1 -Test
.\build.ps1 -SettingsTest
.\build.ps1 -Visual
.\build.ps1 -LaunchTest
```

The first command builds the executable used by `-LaunchTest`. To regenerate the icon as well, replace that command with `.\build.ps1 -Icon`. This rewrites `assets/Widget.ico` from [WidgetIcon.cs](assets/WidgetIcon.cs). The test switches build separate programs under `tmp/`, which also holds temporary preferences.

## Local examples

The test runs generate the following examples in `proof/`. These local images are excluded from Git. The widget runs without them.

| Command option | Examples in `proof/` |
| --- | --- |
| `-Visual` | Default two bars `ko-2-expanded.png`, five bars `ko-5-expanded.png`, ten bars `ko-10-expanded.png` and `ko-10-folded.png` |
| `-Visual` | Light background `ko-10-expanded-light.png`, insertion line `insertion.png`, errors and unsupported periods `ko-states.png` |
| `-SettingsTest` | Korean and English settings `settings-ko.png` and `settings-en.png`, bottom of the ten-bar list `settings-ten.png` |
| `-LaunchTest` | Extracted executable icon `icon.png` |
