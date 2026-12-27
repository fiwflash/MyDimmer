# MyDimmer

MyDimmer is a clean-room Windows desktop dimmer written in C# on .NET 10 WinForms. It reproduces the Display Dimmer 2.2.22.0 feature set without licensing, Pro tiers, telemetry, ads, or update checks, and it allows unlimited HDR-aware user presets. A modern, simple main window puts display selection, one-click preset cards, and brightness/contrast/temperature sliders first.

Download the latest installer from GitHub Releases: https://github.com/fiwflash/MyDimmer/releases/latest

Settings live in `%LOCALAPPDATA%\MyDimmer\settings.json`; DDC/CI health statistics live in `%LOCALAPPDATA%\MyDimmer\DdcHealth.json`. The CLI talks to the running app only over a current-user named pipe; no network port is opened.

## Features

- **Brightness, contrast, temperature** for each display, a linked group, or all displays.
- **Three dimming modes per display**: Hardware only (DDC/CI or WMI), Software only (GPU gamma), and Hardware + software. In Hardware + software mode, 100-30% drives the hardware range and below 30% adds software dimming down to a safe gamma floor.
- **HDR awareness**: the active HDR state and support are detected per display and shown as a chip in the main window and in `--get-state`. When Windows HDR is on for a display, brightness uses the direct hardware range and software gamma/tint and Gamma Guard are skipped for that display so HDR output is not degraded; when HDR turns off, the normal software path returns.
- **Enhanced software dimming** (General > Behavior): lowers the software gamma floor from 0.20 to 0.08 for very dark rooms. Gamma ramps are clamped to the range Windows accepts for `SetDeviceGammaRamp` (identity +/- 32767 per entry), so deep dimming stays functional on real displays.
- **Night Light compatibility**: detects Windows Night Light from its registry state, composes MyDimmer's software dimming/tint on top of the captured Night Light gamma ramp when one is visible to GDI, reapplies on Night Light changes, and reports the live Night Light state in Settings > General. If Windows Night Light does not alter the GDI-visible ramp on a machine, dimming and tint still apply normally.
- **Temperature**: native scale -100 (warm, about 2500 K) through 0 (neutral, 6500 K) to +100 (cool, about 8300 K). Kelvin values (2500-8300 K) are accepted by the CLI and shown in labels.
- **Display discovery** with stable display IDs, primary display markers, remembered/disconnected displays, and manual "Try hardware again" / "Resume software" recovery.
- **DDC/CI health calibration**: read/write latency and success history are recorded per display and graded Excellent/Good/Fair/Poor. Settings > Displays shows the current grade and a **DDC health...** dialog with details, a read-only health check, and a statistics reset.
- **Advanced DDC/CI VCP commands** through the CLI: `--list-vcp`, `--get-vcp`, and `--set-vcp` with a named catalog, hex aliases, monitor capability (`vcp(...)`) parsing, `--force` guards for high-impact controls, and optional write verification.
- **External sensor handoff**: named external brightness/temperature intents stay fresh for 5 seconds, defer to schedules/app rules/triggers or manual pauses, promote automatically when a blocking automation releases, and keep temperature ownership independent from brightness.
- **Live watch stream**: `--watch --json` emits JSON Lines with a snapshot event and `stateChanged` events only when tracked state changes.
- **Presets**: save selected displays and selected controls per display (brightness, contrast, temperature, and HDR); recall them from the main window cards, tray menu, hotkeys, schedules, app rules, or CLI. No preset count limit.
- **HDR-aware presets**: each preset can set Windows HDR to No change, On, or Off per display. Recalling a preset through the UI, tray, hotkey, schedule, app rule, or CLI applies its HDR choice; when automation applies HDR, MyDimmer remembers the display's original HDR state and restores it when the rule stops owning HDR.
- **Three ready-made presets** are seeded once for new and existing settings (they can be edited, duplicated, or removed and are not re-created after deletion): **Eye Comfort** (warm, soft light for long browsing and work: brightness 65, contrast 45, temperature -35 / 5,100 K, HDR Off), **Cinema & Media** (full brightness, neutral color, HDR On for the best picture: brightness 100, contrast 50, temperature 0 / 6,500 K), and **Gaming** (clear, responsive balance with a slightly cool tint and HDR Off: brightness 85, contrast 55, temperature +5 / 6,590 K).
- **Schedules**: daily local-time windows, including overnight windows, with custom levels or a saved preset. Scope precedence is display > linked group > all displays; within a scope, the first matching enabled schedule wins.
- **App rules**: apply levels when an app is foreground, running, or fullscreen (optionally host-display only). Precedence is foreground app > fullscreen rule > running app, then display > linked group > all displays, then rule order.
- **Triggers** (per scope: all displays or custom scopes for displays/groups): Windows lock, idle, low battery, and battery power. Triggers cap brightness (a lower screen stays unchanged) and can optionally set contrast and temperature. Custom scopes copy the all-displays values when created.
- **Global hotkeys**: brightness/contrast up, down, or set; warmer/cooler/set temperature; reset levels; apply preset; resume automation; show/hide; cycle displays. Key capture dialog, conflict validation, and registration failure reporting on Apply.
- **Manual adjustments** update the baseline and pause affected automation controls at runtime. Resume automation (main window, tray, hotkey, or CLI) releases the pauses. Guarded CLI resume requires `--expected-brightness` and keeps temperature overrides.
- **Tray icon** with open, presets, reset levels, resume automation, and exit. Mouse wheel over the tray icon adjusts brightness in 5% steps.
- **Lifecycle behavior**: save on exit, restore hardware brightness and/or software gamma on exit, reapply on launch, keep relative brightness differences for group adjustments, optional Gamma Guard that reapplies the expected gamma if another app resets it.
- **Windows integration**: run at sign-in, launch window or tray, minimize-to-tray on close, optional hide when opened from tray, status HUD, window opacity, always-on-top, selectable main-window controls.
- **Themes**: System, Light, Dark, Midnight, Botanical Forest, Botanical Light, and Dusk. Themes restyle the main window, Settings, dialogs, owner-drawn tabs, and the dark title bar.
- **App icon**: a custom multi-resolution icon (16-256 px) is embedded in `MyDimmer.exe` and loaded for windows, dialogs, the tray icon, and shortcuts.
- **CLI** (local API revision 1.2) for discovery, state, presets, levels, DDC enable/disable, resume, VCP, external handoff, watch, show window, and exit, with plain, colored, and JSON output.
- **Installer**: builds a Windows setup wizard (`MyDimmer-Setup-<version>.exe`, self-contained with the payload embedded and optional silent switches) plus a portable zip with the self-contained app + CLI and PowerShell install/uninstall scripts; both create Start Menu and Desktop shortcuts and a Settings > Apps entry.

## Solution layout

| Project | Path | Purpose |
| --- | --- | --- |
| `MyDimmer.Core` | `src/MyDimmer.Core` | Models, settings store, gamma/temperature math, Win32 display/DDC/WMI/HDR access, VCP catalog, Night Light detector, DDC health store/math, built-in presets, automation rule engine, hotkeys, CLI protocol/command processor/pipe server, startup manager |
| `MyDimmer.App` | `src/MyDimmer.App` | WinForms host, modern main window and custom controls, settings tabs and dialogs, DDC health dialog, tray icon service, HUD, themes |
| `MyDimmer.Cli` | `src/MyDimmer.Cli` | Command-line client, parser, help, plain/JSON output, watch stream |
| `MyDimmer.Tests` | `tests/MyDimmer.Tests` | Dependency-free console test runner for Core logic |
| `MyDimmer.Setup` | `src/MyDimmer.Setup` | Standalone WinForms setup wizard executable built by `installer\build-installer.ps1` (not part of `MyDimmer.slnx`) |
| `installer` | `installer` | `build-installer.ps1`, `install.ps1`/`Install.cmd`, `uninstall.ps1`/`Uninstall.cmd` |

## Build and test

```powershell
dotnet build MyDimmer.slnx
dotnet run --project tests\MyDimmer.Tests\MyDimmer.Tests.csproj --no-restore
```

Run the app and CLI from the build output:

```powershell
src\MyDimmer.App\bin\Debug\net10.0-windows\MyDimmer.exe
src\MyDimmer.Cli\bin\Debug\net10.0-windows\MyDimmer.Cli.exe --help
```

## Installer and releases

Prebuilt packages are published on GitHub Releases: https://github.com/fiwflash/MyDimmer/releases/latest

### Windows installer (`MyDimmer-Setup-1.0.0.exe`)

Download `MyDimmer-Setup-1.0.0.exe` and run it. The setup wizard installs for the current user (no administrator rights needed), lets you pick the install folder (default `%LOCALAPPDATA%\Programs\MyDimmer`), creates a Desktop shortcut by default, copies the multi-resolution `MyDimmer.ico`, registers an uninstaller in Settings > Apps, and can launch MyDimmer when finished. Existing settings in `%LOCALAPPDATA%\MyDimmer` are kept, and a running MyDimmer is stopped before files are replaced.

Silent/automated install switches:

```powershell
.\MyDimmer-Setup-1.0.0.exe /S                              # silent, default folder, Desktop shortcut, no launch
.\MyDimmer-Setup-1.0.0.exe /S /Dir="D:\Apps\MyDimmer" /NoDesktopShortcut /Launch
```

- `/S` or `/silent` — no UI; exit code 0 on success, 1 on failure.
- `/Dir=<path>` — install folder.
- `/NoDesktopShortcut` — skip the Desktop shortcut (created by default).
- `/NoLaunch` / `/Launch` — control launching after install (interactive default: launch; silent default: no launch).

Build the packages (requires the .NET 10 SDK):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

This publishes `MyDimmer.App` and `MyDimmer.Cli` as self-contained single-file `win-x64` executables (compressed), packs `MyDimmer.Setup` into `dist\MyDimmer-Setup-1.0.0.exe` (the setup wizard with the payload embedded), copies the installer scripts and README into `dist\MyDimmer`, and creates the portable/manual package `dist\MyDimmer-1.0.0-win-x64.zip`. Checksums for both files are printed by the script.

### Portable zip and PowerShell installer

Install for the current user from an extracted zip (no administrator rights needed):

```powershell
# From dist\MyDimmer or an extracted zip:
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1

# Optional switches:
.\install.ps1 -InstallDir "D:\Apps\MyDimmer"   # custom install directory (default: %LOCALAPPDATA%\Programs\MyDimmer)
.\install.ps1 -NoDesktopShortcut               # skip the Desktop shortcut
.\install.ps1 -NoLaunch                        # do not start MyDimmer after installing
.\install.ps1 -Quiet                           # suppress progress output
```

A Desktop shortcut (`MyDimmer.lnk`, using the multi-resolution `MyDimmer.ico`) is created by default; `-DesktopShortcut` is still accepted for compatibility.

`Install.cmd` is a double-click wrapper that calls `install.ps1` with execution policy bypass.

What the installer (setup exe or `install.ps1`) does:

- Stops a running MyDimmer (graceful `--exit-app` first, then force-stop if needed).
- Copies `MyDimmer.exe`, `MyDimmer.Cli.exe`, `MyDimmer.ico`, `uninstall.ps1`, and `README.md` to the install directory.
- Creates a Start Menu shortcut (`%APPDATA%\Microsoft\Windows\Start Menu\Programs\MyDimmer.lnk`) and a Desktop shortcut (`MyDimmer.lnk`) that both use `MyDimmer.ico` (unless desktop shortcuts are disabled).
- Registers `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\MyDimmer` so MyDimmer appears in Settings > Apps with an Uninstall entry.

Uninstall (from Settings > Apps, or manually):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\MyDimmer\uninstall.ps1"
# or from the package folder:
.\uninstall.ps1 [-InstallDir "..."] [-RemoveSettings] [-Quiet]
```

Uninstall stops the app, removes MyDimmer shortcuts (only if they point to the installed app), removes the `HKCU` uninstall entry, removes the `Start with Windows` Run value if it points into the install directory, and deletes the install directory. Settings and DDC health files in `%LOCALAPPDATA%\MyDimmer` are kept unless `-RemoveSettings` is passed. `Uninstall.cmd` is the double-click wrapper.

## CLI examples

```powershell
MyDimmer.Cli.exe --list-displays --json --pretty
MyDimmer.Cli.exe --get-state --target all
MyDimmer.Cli.exe --set-brightness 40 --target primary
MyDimmer.Cli.exe --adjust-brightness -10 --target all
MyDimmer.Cli.exe --set-contrast 50 --target dd_8c0d9e3bbc1d85e5
MyDimmer.Cli.exe --set-temperature -40 --target all
MyDimmer.Cli.exe --set-temperature 3500 --temperature-unit kelvin --target all
MyDimmer.Cli.exe --list-presets
MyDimmer.Cli.exe --apply-preset "Eye Comfort"          # also "Cinema & Media" and "Gaming"
MyDimmer.Cli.exe --apply-preset "Cinema & Media" --json
MyDimmer.Cli.exe --resume-automation --target all --expected-brightness 40
MyDimmer.Cli.exe --set-ddc enabled --target all
MyDimmer.Cli.exe --show-window
MyDimmer.Cli.exe --exit-app
```

External handoff examples:

```powershell
# Cooperative external brightness: defers while automation owns brightness, fresh for 5 seconds.
MyDimmer.Cli.exe --set-brightness 65 --target primary --source desk-light-sensor
MyDimmer.Cli.exe --set-brightness 65 --source cli --save          # manual/saved override
MyDimmer.Cli.exe --update-external-brightness 70 --source desk-light-sensor --target primary   # refresh-only, never applies immediately
MyDimmer.Cli.exe --update-external-temperature 4500 --temperature-unit kelvin --source desk-temp --target primary
MyDimmer.Cli.exe --resume-temperature --target primary
```

VCP examples:

```powershell
MyDimmer.Cli.exe --list-vcp --target primary
MyDimmer.Cli.exe --get-vcp ddc-contrast --target primary
MyDimmer.Cli.exe --get-vcp input-source --target primary
MyDimmer.Cli.exe --set-vcp volume 30 --target primary --verify
MyDimmer.Cli.exe --set-vcp ddc-contrast 48 --target primary --verify
MyDimmer.Cli.exe --set-vcp input-source hdmi1 --target primary --force
```

Watch:

```powershell
MyDimmer.Cli.exe --watch --json
```

`--watch --json` prints one snapshot line and then `stateChanged` lines (each with `event`, `timestampUtc`, and `state`) until interrupted. It rejects `--pretty`, `--target`, and `--save`.

Notes:

- MyDimmer must be running, and **Settings > General > Local automation** must be enabled.
- Without `--save`, level changes are live-only; with `--save`, they update the saved baseline. Contrast does not accept `--save`; use the UI for saved contrast.
- Manual changes through the CLI pause automation for affected controls on the target displays, like manual UI changes. A named `--source` (other than `cli`) without `--save` is cooperative; adding `--save` to a named source makes it a manual/saved override.
- Targets accept `all`, `primary`, a stable display ID (`dd_...`), a linked group ID (`grp_...`), or simple `display_1` aliases. `--target` may be repeated and `--option=value` syntax is accepted.
- VCP catalog: `ddc-contrast` (0x12, alias `hardware-contrast`), `color-preset` (0x14, aliases `preset`, `color`), `red-gain` (0x16), `green-gain` (0x18), `blue-gain` (0x1A), `input-source` (0x60, alias `input`; values `vga1`, `vga2`, `dvi1`, `dvi2`, `dp1`, `dp2`, `hdmi1`, `hdmi2`, or numeric), `volume` (0x62, alias `audio-volume`), `mute` (0x8D, alias `audio-mute`), `usage-time` (0xC0, read-only), `power-mode` (0xD6, alias `power`), and `mccs-version` (0xDF, alias `vcp-version`, read-only). Raw numeric code `0x10` is supported but not listed.
- High-impact VCP writes (`input-source`, `power-mode`, `mute`, `color-preset`, RGB gains) require `--force` and exactly one display. Multi-target writes are allowed only for raw `0x10`, `ddc-contrast`, and `volume`. VCP writes reject `--save` and do not change sliders, saved levels, or automation state.
- JSON responses contain `apiVersion`, `apiRevision`, `capabilities` (including `hdr`), `success`, `partial`, `exitCode`, `errorCode`, `message`, `automationInterrupted`, `displays`, `linkedGroups`, `results`, and `presets`. Display objects include `hdrSupported`, `hdrEnabled`, `hdrKnown`, and `hdrError`; paused objects include `hdr`; preset objects and entries include `description`, `builtIn`, `icon`, and `hdr` (`noChange`/`on`/`off`); `--apply-preset` adds `applied`, `preset`, and `hdrResults` (per-display `displayId`, `label`, `requested`, `success`, `supported`, `enabled`, `error`). If a preset's HDR request fails, the preset still applies its levels, `partial` becomes true, and the message carries an HDR warning.
- Exit codes: `0` ok, `1` invalid arguments, `2` app unavailable, `3` target not found, `4` unsupported operation (including unsupported/read-only VCP and missing `--force`), `5` operation failed, `6` partial success, `7` timeout.

## Settings

- File: `%LOCALAPPDATA%\MyDimmer\settings.json`
- DDC health: `%LOCALAPPDATA%\MyDimmer\DdcHealth.json`
- Saved automatically on changes (debounced) and on exit.
- Manual automation pauses are runtime-only and are not persisted.
- Restoring hardware brightness and software gamma on exit are both enabled by default.
- Settings tabs: Displays (including linked groups and DDC health), Presets, Schedules, App rules, Triggers, Hotkeys, General (Behavior/Appearance, including Enhanced software dimming, themes, Night Light status).
- Edits in Settings stay as drafts until **Apply**; closing with unsaved changes prompts Yes/No/Cancel.

## Main window behavior

- The modern main window uses rounded cards: a display dropdown with an HDR status chip, a preset card list with vector icons and HDR badges, labeled sliders with a warm-to-cool temperature track, and a footer with automation status, Resume, and Reset levels.
- Clicking a preset card applies it immediately (including its HDR setting per display); **Save current** opens the preset editor pre-filled from every active display's live levels.
- Sliders update the selected target and save automatically; adjustments to groups respect "Keep brightness differences". Keyboard arrows, Page Up/Down, Home/End, and mouse wheel adjust a focused slider.
- Automation status shows active owner/source, pauses (including an `hdr` pause after manually applying a preset with an HDR setting), and external handoff state. Resume clears the pauses for the selected target.
- Presets (name, description, per-display levels and HDR mode), schedules, app rules, triggers, and hotkeys are edited in Settings. Preset cards are limited to a three-card viewport with scrolling in the main window; the full ordered list is in Settings > Presets.

## Tray icon

The tray icon is implemented with `Shell_NotifyIcon` directly so it can receive mouse-wheel input. A low-level mouse hook checks whether the cursor is over the icon rectangle (via `Shell_NotifyIconGetRect`) and forwards wheel steps to the brightness adjustment path. Left click opens the main window; right click opens the context menu.

## Known limitations

- Battery-powered triggers (Battery power, Low battery) are implemented and unit-tested in the rule engine, but could not be exercised on the desktop test machine because it has no battery.
- WMI brightness is implemented as a fallback for displays without DDC/CI, but only DDC/CI hardware was available for live testing.
- On the test machine Windows Night Light changes did not alter the GDI-visible gamma ramp, so the compose-on-captured-ramp path falls back to normal dimming; detection, live status updates, and reapply handling were verified by toggling Night Light on real Windows 11.
- VCP availability depends on what the monitor advertises. The test monitor advertises only a subset (0x10, 0x12, 0x14, 0x16, 0x18, 0x1A, 0x60, 0x62); non-advertised high-impact writes require `--force`, and actual monitor response varies.
- Windows hides new tray icons in the overflow area by default. If the icon is hidden there, its click and context menu require opening the overflow flyout or promoting the icon to the taskbar.
- Global hotkeys are exclusive. If another app already owns a shortcut (for example, the original Display Dimmer still running with Ctrl+Alt+PageUp/PageDown), Apply reports the conflict. Close the other app or choose different shortcuts.
- Shortcuts (`.lnk`) in app-rule paths are not resolved; choose the real `.exe`.
- The installer scripts and executables are not code-signed; Windows SmartScreen or PowerShell execution-policy prompts may appear. `Install.cmd`/`Uninstall.cmd` use `-ExecutionPolicy Bypass` for the current process only.
- HDR control relies on the Windows display configuration API (`QueryDisplayConfig` / `DisplayConfigGetDeviceInfo` / `DisplayConfigSetDeviceInfo`). It was live-tested on Windows 10 22H2 build 19045 with one HDR-capable display; Windows 11 24H2's newer `GET_ADVANCED_COLOR_INFO_2` / `SET_HDR_STATE` path is implemented behind a build check but could not be exercised on the test machine. Unsupported displays report an HDR warning instead of failing the preset, and multi-display mixed-HDR layouts were not live-tested.
- While Windows HDR is on for a display, brightness maps directly to the hardware range and software gamma/tint (including temperature) and Gamma Guard are skipped for that display; temperature therefore has no visible effect on an HDR-active display. Manual preset HDR changes are not restored automatically when MyDimmer exits (use a preset or Windows settings to switch HDR back); only HDR applied by a schedule or app rule is reverted when that rule stops owning HDR.
- Built-in presets are seeded once per settings file (`BuiltInPresetsVersion`). Existing user presets keep their names; if a built-in name collides with a user preset, the seeded built-in receives a suffix. Built-in display entries are backfilled for displays added later.
- The x64 build targets `win-x64`; ARM64 Windows is not packaged.

## Verification performed

- `dotnet build MyDimmer.slnx`: 0 warnings, 0 errors.
- `tests\MyDimmer.Tests`: 32/32 tests pass (gamma/temperature math, GDI-safe clamp, enhanced floor, compose, Night Light state decoding, VCP catalog/values/capability parsing, DDC health grading/store/reset, handoff brightness/refresh/temperature, settings normalization, schedules, levels, app rules, triggers, evaluation, hotkeys, built-in preset seeding/backfill/delete respect, HDR mode resolution and schedule/app-rule precedence, HDR pause and apply-result warning, HDR preset serialization and legacy defaults).
- Real display checks on an NVIDIA RTX 4060 + Odyssey G50SF (DDC/CI VCP 0x10, hardware range 0-50, physical monitor handle returned as 0 by DXVA2 on this machine):
  - VCP list/get on live hardware, safe contrast write with verification, restore, error paths for read-only/force/value/unsupported codes, raw handle-zero DDC operation.
  - Externally sourced brightness/temperature handoff with an active schedule (defer, refresh-only, manual override, guarded resume, promotion on schedule release, 5-second expiry, sticky values).
  - Session-only CLI level changes are not persisted by unrelated saves; `--resume-automation` clears brightness/contrast pauses while keeping temperature pause.
  - Software dimming at 35% and 0% with GDI-safe ramps; enhanced mode at 0% produced midtone 2632 vs 6579 normal at `R[128]` (top clamped to 32768), verified with `GetDeviceGammaRamp`.
- UI checks: all Settings tabs and DDC health dialog, theme switching and live preview through Midnight/Botanical Forest/Botanical Light/Dusk, Apply persistence and restart, General tab loads saved values (HUD 3, opacity 100%) with no dirty prompt on immediate close, enhanced toggle applied, Night Light status label tracking real Windows Night Light On/Off/On toggles, hotkey registration conflict warning on Apply.
- HDR and modern UI checks on the same NVIDIA RTX 4060 + Odyssey G50SF (Windows 10 22H2): live HDR query/On/Off via the Windows display configuration API; fresh settings auto-seed the three built-in presets with the active display backfilled; clicking Eye Comfort, Cinema & Media, and Gaming cards and running `--apply-preset` switched HDR, 100/85/65 brightness, 45-55 contrast, and warm/neutral/cool temperature as defined, with HDR On verified through the display configuration API; `--get-state` reported matching `hdrSupported`/`hdrEnabled`/`hdrKnown`, levels, and `paused.hdr`; Reset levels restored 100/50/0 while keeping the HDR pause until Resume; slider click set brightness 50; display dropdown selection, Save current editor (description + HDR combo), Settings > Presets built-in/HDR summaries, and System/Light theme screenshots of the redesigned main window and Presets tab were inspected with no clipping.
- CLI checks: JSON envelope and fields, watch JSON Lines, option validation, exit codes (0/1/2/3/4/5/6/7 paths), stopped-app `--watch --json` and `--get-state` return exit 2 with `appUnavailable`.
- Clean exit restores the identity gamma ramp and the original hardware brightness (verified with `GetDeviceGammaRamp` and `GetMonitorBrightness`).
- Installer: published self-contained single-file app + CLI, built zip (about 88 MB), installed to a temporary directory, launched the installed single-file app and ran its bundled CLI, uninstalled while running (stopped app, restored gamma, removed shortcut/registry/install directory, kept settings), and verified `-RemoveSettings` removes `%LOCALAPPDATA%\MyDimmer` (restored from backup afterward).
- App icon and shortcuts: the multi-resolution icon (16-256 px frames) is embedded in `MyDimmer.exe` and shipped as `MyDimmer.ico`; installing to the default per-user directory created `MyDimmer.lnk` on the Desktop and Start Menu with the icon location set to `MyDimmer.ico`, and launching the installed app from the Desktop shortcut succeeded with the new icon shown in the title bar.
- Setup wizard: built `MyDimmer-Setup-1.0.0.exe` (self-contained WinForms installer with embedded payload); verified the interactive first page, Install progress/completion, Finish launching the installed app, Desktop/Start Menu shortcuts and `HKCU` uninstall registration; verified silent `/S /Dir=<temp> /NoDesktopShortcut` install, bundled CLI and uninstall cleanup without touching the Desktop shortcut, and `uninstall.ps1` kept `%LOCALAPPDATA%\MyDimmer` settings.
