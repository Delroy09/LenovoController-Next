# Changelog

All notable changes to LenovoController-Next are documented in this file.

## [Unreleased]

### Changed

- Lowered idle memory, thread, and handle usage by switching WPF to software rendering (`RenderMode.SoftwareOnly`) before any window is created, avoiding Direct3D/GPU driver initialization while preserving ClearType, Per-Monitor V2 DPI, native DWM title bars, and Windows High Contrast support.
- Paused background AC and battery-percentage power-event monitoring (`RegisterPowerSettingNotification` and its window message hook) whenever both **Auto-switch on AC** and **Force Conservation above 76% on AC** are turned off, resuming with a fresh baseline as soon as either feature is enabled.
- Reorganized `README.md` with badges, a 3-step Quick Start guide (including the `Program Files` recommendation for elevated logon tasks), clearer plain-English feature bullets, and a collapsible technical overview.
- Polished `CHANGELOG.md` entries from `1.1.8` onward to lead with user-visible impact followed by concise technical context.

## [1.1.11]

### Added

- Styled tooltips to match the active Light or Dark theme with wrapped text (`260 DIP` max width), rounded corners, and no drop shadow (matching `ComboBox` popup colors and automatically bypassed in Windows High Contrast).
- Added hover explanations to disabled `Normal` and `Rapid Charge` radio buttons explaining when **Force Conservation above 76% on AC** locks them (`ToolTipService.ShowOnDisabled`), clearing the tooltip whenever unlocked or unavailable.
- Added [CONTRIBUTING.md](CONTRIBUTING.md) outlining technical rules, side-effect-free test requirements, and PolyForm Noncommercial 1.0.0 plus future OSI relicensing terms for pull requests.
- Embedded side-by-side Light and Dark screenshots of the main and Settings windows in `README.md` (replacing legacy images under `assets/`).

### Changed

- Shortened the **Auto-switch on AC** tooltip to clearly mention that **Force Conservation above 76% on AC** takes precedence above 76% on AC.
- Updated `LICENSE` to a dual-notice file covering `LenovoController-Next` additions, modifications, and combined releases under **PolyForm Noncommercial License 1.0.0** while keeping ViRb3's original **MIT License** verbatim for the upstream `ViRb3/LenovoController` base.

### Fixed

- Fixed long single-line tooltips stretching horizontally across the window by wrapping tooltip text through the application-level `ToolTip` template.

## [1.1.10]

### Added

- Expanded automated regression tests to cover battery automation edge cases (already-Conservation replugs, non-Conservation unplugs, offline ticks without AC changes, invalid percentages, and `100%` upper boundary), release URL whitespace/newline rejection, and startup path normalization fallbacks.

### Changed

- Kept a single **Auto-switch on AC** tooltip definition in XAML and clarified that **Force Conservation above 76% on AC** takes precedence over manual selection above 76% on AC.
- Removed repetitive phrasing between the **Force Conservation above 76% on AC** tooltip and visible subtext in Settings while keeping the `77-100%` range and lock behavior clear.
- Unified `ForceConservationAbove76` registry parsing behind the shared policy helper so unit tests exercise the same parsing logic used at runtime.

### Fixed

- Prevented queued AC plug/unplug events and cold-boot/resume battery probe requests from being dropped when Settings or power notifications arrive during an active battery mode transition.
- Enabled cold-boot and resume recovery of delayed `EnergyDrv` access while on AC even when **Force Conservation above 76% on AC** is disabled, clearing the stale unavailable status message once hardware responds.
- Prevented stale cached Battery Override enforcement while Settings is open after toggling **Force Conservation above 76% on AC**, keeping hardware mode writes and button lock updates deferred until Settings closes.
- Switched power-event debounce timers to monotonic `Stopwatch` ticks so backward system-clock adjustments after sleep/resume cannot stall power detection.
- Fixed Settings showing the "different folder" startup-task warning when the Task Scheduler XML simply failed to parse.

### Removed

- Removed unused legacy power-status event/helper members from `AcPowerStatusMonitor` (`AcPowerStatusChangedEventArgs`, `StatusChanged`, and `TryGetCurrentStatus`).
- Removed the unused `StartupTaskStatus.RawDelay` property and unused `xmlns:local` declarations from `App.xaml` and `MainWindow.xaml`.

## [1.1.9]

### Added

- Added opt-in **Force Conservation above 76% on AC** in Settings (`ForceConservationAbove76` `REG_DWORD`, independent of **Auto-switch on AC**), switching to `Conservation` above 76% on AC and locking `Normal` and `Rapid Charge` only while active, with a write-failure latch, read-only `Refresh()`, and serialized automation coordination.
- Extended power monitoring with zero-polling battery-percentage (`GUID_BATTERY_PERCENTAGE_REMAINING`) and wake (`PBT_APMRESUMESUSPEND`) notifications, independent initial-notification guards, and a coalesced `PowerSnapshotChanged` event.
- Added 11 deterministic battery automation policy regression tests (`tests/BatteryAutomationPolicyTests.cs`) to the CI test runner.

### Changed

- Made `EnergyDrv` feature initialization lazy and cold-boot safe so a delayed driver at logon disables the affected controls cleanly instead of crashing startup.

## [1.1.8]

### Added

- Added matching themed `ComboBox` and `ComboBoxItem` styles to Light and Dark themes with flat popups (eliminating Aero drop-shadow bleed without overriding `SystemColors`).
- Added configurable native Task Scheduler startup delay (`None`, `10s`, `15s`, `30s`, `60s`, plus preservation of custom externally edited delays and path-mismatch protection) via `<Delay>` after `<UserId>` inside `<LogonTrigger>`.
- Added a zero-NuGet `net48` regression test runner (`tests/LenovoController.Tests.csproj`) covering Task Scheduler XML and update checker logic as a CI gate before release packaging.

### Changed

- Replaced the weekly update checkbox with an **Update frequency** dropdown (`Off (Manual only)`, `Daily`, `Weekly`) stored in `UpdateCheckFrequency` (`REG_DWORD`) with non-destructive legacy `CheckUpdatesOnStartup` migration and rollback mirroring.

### Fixed

- Further eliminated cold-launch dark-mode flicker across the main window, Settings, and update dialog using cached theme-matched `WM_ERASEBKGND` GDI brushes (High Contrast bypassed) and `CompositionTarget.Rendering` uncloaking with local `DwmFlush()` and a `250 ms` fallback timer.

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
