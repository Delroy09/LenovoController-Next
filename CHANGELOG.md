# Changelog

All notable changes to LenovoController-Next are documented in this file.

## [Unreleased]

- Extended `AcPowerStatusMonitor` with zero-polling `GUID_BATTERY_PERCENTAGE_REMAINING` and `PBT_APMRESUMESUSPEND` monitoring, independent initial-notification guards, `PowerSnapshot`, and a coalesced `PowerSnapshotChanged` event.
- Made `EnergyDrv` feature initialization lazy and cold-boot safe in `MainWindow` so a delayed driver at logon never crashes startup into `Environment.Exit(-1)`.
- Added opt-in **Force Conservation above 76% on AC** (`ForceConservationAbove76`, `REG_DWORD`, independent of **Auto-switch on AC**) in Settings, locking `Normal` and `Rapid Charge` only while active in `Conservation` with a write-failure latch, read-only `Refresh()`, and unified `_isAutomationBusy` coordination.
- Added 11 deterministic battery automation state-matrix regression tests (`tests/BatteryAutomationPolicyTests.cs`) to the zero-NuGet CI test runner.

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
