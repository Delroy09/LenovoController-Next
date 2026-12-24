# Changelog

All notable changes to LenovoController-Next are documented in this file.

## [Unreleased]

### Added

- Added matching themed `ToolTip` styles to `DarkTheme.xaml` and `LightTheme.xaml` with `260 DIP` max width, wrapped text, rounded corners, and `HasDropShadow="False"` (automatically bypassed in Windows High Contrast).
- Enabled `ToolTipService.ShowOnDisabled` on the `Normal` and `Rapid Charge` radio buttons and displayed an explanatory lock hint while Battery Override (`>76%` on AC) disables them, clearing the tooltip on all other states.
- Added [CONTRIBUTING.md](CONTRIBUTING.md) documenting technical rules, zero-NuGet regression test expectations, and contribution licensing/relicensing terms.
- Updated `README.md` with side-by-side Light and Dark screenshots of the main and Settings windows from `assets/` and refreshed feature documentation.

### Changed

- Shortened the `Auto-switch on AC` tooltip copy in `MainWindow.xaml` to concisely note the Battery Override (`>76%` on AC) exception.
- Updated `LICENSE` to a dual-notice structure licensing `LenovoController-Next` additions, modifications, and combined releases under **PolyForm Noncommercial License 1.0.0** while preserving ViRb3's original **MIT License** verbatim for the upstream `ViRb3/LenovoController` base.

### Fixed

- Fixed long single-line tooltips overflowing horizontally across the window by wrapping tooltip content through the app-level themed `ToolTip` style.

## [1.1.10]

### Added

- Expanded regression test coverage for battery automation boundaries, invalid percentages, release URL whitespace/newline rejection, and startup path normalization edge cases.

### Changed

- Consolidated the `Auto-switch on AC` tooltip to a single XAML definition and noted that **Force Conservation above 76% on AC** takes precedence over manual selection above 76% on AC.
- Trimmed the `Force Conservation above 76% on AC` tooltip and subtext in Settings to avoid repeating the same wording verbatim while keeping the `77-100%` range and lock behavior clear.
- Routed `ForceConservationAbove76` registry parsing through the shared policy helper so regression tests cover the live parsing path.

### Fixed

- Preserved queued AC transition edges and cold-boot/resume battery probe permissions when settings or power notifications arrive during an in-flight battery automation cycle.
- Allowed cold-boot and resume battery probes to recover `EnergyDrv` availability while on AC even when **Force Conservation above 76% on AC** is disabled, and cleared the stale unavailable status message on recovery.
- Suppressed stale cached Battery Override enforcement while Settings is open after toggling **Force Conservation above 76% on AC**, keeping hardware mode writes and control lock updates deferred until Settings closes.
- Switched power-event debounce deadlines to monotonic `Stopwatch` ticks so backward system-clock adjustments on resume cannot stall power notifications.
- Guarded the startup task path-mismatch warning in Settings so Task Scheduler XML parse failures no longer display the moved-folder banner.

### Removed

- Removed unused `AcPowerStatusChangedEventArgs`, `StatusChanged`, and `TryGetCurrentStatus` members from `AcPowerStatusMonitor`.
- Removed the unused `StartupTaskStatus.RawDelay` property and duplicate `xmlns:local` declarations in `App.xaml` and `MainWindow.xaml`.

## [1.1.9]

### Added

- Extended `AcPowerStatusMonitor` with zero-polling `GUID_BATTERY_PERCENTAGE_REMAINING` and `PBT_APMRESUMESUSPEND` monitoring, independent initial-notification guards, `PowerSnapshot`, and a coalesced `PowerSnapshotChanged` event.
- Added opt-in **Force Conservation above 76% on AC** (`ForceConservationAbove76`, `REG_DWORD`, independent of **Auto-switch on AC**) in Settings, locking `Normal` and `Rapid Charge` only while active in `Conservation` with a write-failure latch, read-only `Refresh()`, and serialized automation coordination.
- Added 11 deterministic battery automation state-matrix regression tests (`tests/BatteryAutomationPolicyTests.cs`) to the zero-NuGet CI test runner.

### Changed

- Made `EnergyDrv` feature initialization lazy and cold-boot safe in `MainWindow` so a delayed driver at logon never crashes startup.

## [1.1.8]

- Hardened cold-launch dark-mode flicker across `MainWindow`, `SettingsWindow`, and `UpdateDialog` by handling `WM_ERASEBKGND` with cached theme-matched GDI brushes (High Contrast bypassed) and deferring uncloaking to the first `CompositionTarget.Rendering` tick plus local `DwmFlush()` with a `250 ms` fallback timer.
- Added matching non-editable `ComboBox` and `ComboBoxItem` styles to `DarkTheme.xaml` and `LightTheme.xaml` with flat themed popups (no Aero drop-shadow bleed and no global `SystemColors` overrides).
- Added native Task Scheduler startup delay (`None`, `10s`, `15s`, `30s`, `60s`, plus preservation of custom externally edited delays and path-mismatch protection) via `<Delay>` after `<UserId>` inside `<LogonTrigger>`.
- Replaced the weekly update checkbox with an **Update frequency** dropdown (`Off (Manual only)`, `Daily`, `Weekly`) backed by `UpdateCheckFrequency` (`REG_DWORD`) with non-destructive legacy `CheckUpdatesOnStartup` migration and rollback mirroring.
- Added a zero-NuGet `net48` regression test runner (`tests/LenovoController.Tests.csproj`) covering Task Scheduler XML generation/parsing and `UpdateChecker` scheduling/URL validation as a CI gate before release packaging.

## [1.1.7]

- Eliminated the brief dark-mode white flash when opening and closing windows by cloaking HWNDs with `DWMWA_CLOAK` until content renders and during teardown.

## [1.1.6]

- Added a themed **Settings** modal dialog accessible from a compact gear button beside `Refresh`, preserving the native Windows DWM title bar.
- Added Windows Task Scheduler autostart (`LenovoController-Next`, `HighestAvailable`, battery-friendly, no 72-hour kill limit) with silent `--minimized` startup support and explicit path migration when moved.
- Added a GitHub Releases `/releases/latest` update checker that is offline by default (manual **Check Now** plus opt-in weekly startup checks, 5-second timeout, HKCU preferences, zero API rate limits) with a themed 3-button update dialog and de-elevated `explorer.exe` browser launch.

## [1.1.5]

- Made `Refresh()` strictly read-only for all non-battery controls (`PowerMode`, `AlwaysOnUsb`, `OverDrive`, `TouchpadLock`, `FnLock`) and re-enables controls after a successful read following transient errors.
- Fixed `AlwaysOnUsb` radio buttons sending two driver IOCTLs per mode switch by removing the redundant `Unchecked` handler.
- Disposed all `IDisposable` WMI/COM objects (`ManagementObjectSearcher`, `ManagementObjectCollection`, `ManagementObject`, and in/out `ManagementBaseObject`s) in `AbstractWmiFeature` without changing queries, method names, offsets, or enum casts.
- Added graceful error handling/resync for non-battery click handlers, guarded `ProcessAcTransitionAsync` close and deferred reconciliation paths, hardened `ThemeManager` registry/dispatcher shutdown handling, and removed confirmed unused members.
- Sharpened `CheckBox` tick mark rendering in Light and Dark themes with an unstretched, centered, integer-aligned vector `Path` (`Stretch="None"`, `StrokeThickness="1.8"`).

## [1.1.4]

- Migrated to an SDK-style `.csproj` targeting `.NET Framework 4.8` (`net48`) with zero NuGet dependencies, explicit `Prefer32Bit` bitness parity, and updated solution GUID and `App.config` runtime SKU.
- Added `/restore`, clean `source/bin/Release` staging, and standard compiler warnings in `build.ps1`, plus a CI concurrency guard to prevent SemVer tag races.
- Removed unused Visual Studio `Settings` and `Resources` template files from `source/Properties/`.

## [1.1.3]

- Added a coalesced WPF `SizeToContent` resync workaround for the black right-side band after minimize/restore, sleep/wake, and display or DPI changes.

## [1.1.2]

- Added opt-in **Auto-switch on AC**: automatically changes Conservation to Normal on unplug and restores Conservation on AC only when the app owns the pending automatic change.
- Monitors AC transitions through native `WM_POWERBROADCAST` notifications for `GUID_ACDC_POWER_SOURCE`; runtime-only restore ownership and manual overrides prevent automation from undoing user changes.
- Persists the opt-in setting as a DWORD under `HKCU\Software\LenovoController-Next` (`AutoSwitchBatteryOnAc`).

## [1.1.1]

- Fixed horizontal window layout shift when selecting wider options (`SizeToContent`) by keeping option label font weights constant across checked and unchecked states.
- Refined Light Mode radio buttons with a thinner 1px ring and 6x6 indicator dot, and removed row hover background fill for a cleaner native look.

## [1.1.0]

- Added live Windows Light and Dark mode switching with DWM dark title bar interop and automatic High Contrast fallback.
- Froze all theme `SolidColorBrush` resources (`po:Freeze="True"`) and cached `DarkTheme`/`LightTheme` dictionaries in `ThemeManager` for zero-overhead theme switching.
- Enabled Per-Monitor V2 DPI awareness in `app.manifest` alongside layout rounding, pixel snapping, and ClearType display text rendering.
- Rebranded assembly metadata, window title (`v{Major}.{Minor}.{Build}`), and `build.ps1` packaging to `LenovoController-Next` with automated SemVer GitHub Releases.
- Preserved upstream hardware, driver, and WMI feature logic with zero added NuGet dependencies (.NET Framework 4.7.2 / C# 7.3).
