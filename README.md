# LenovoController-Next

A lightweight, ad-free alternative to Lenovo Vantage for controlling battery charge mode, Always on USB, power mode, Over Drive, Fn Lock, and Touchpad Lock on Lenovo laptops. Actively maintained as a fork of the archived [ViRb3/LenovoController](https://github.com/ViRb3/LenovoController).

[![Latest Release](https://img.shields.io/github/v/release/Delroy09/LenovoController-Next)](https://github.com/Delroy09/LenovoController-Next/releases/latest)
[![License](https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0.0-blue)](LICENSE)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)
[![Zero Dependencies](https://img.shields.io/badge/Dependencies-0%20NuGet-brightgreen)](#under-the-hood-technical-details)

## Screenshots

| Light Mode | Dark Mode |
| :---: | :---: |
| ![LenovoController-Next main window in Light Mode](assets/Home_Light.png) | ![LenovoController-Next main window in Dark Mode](assets/Home_Dark.png) |
| ![LenovoController-Next Settings in Light Mode](assets/Settings_Light.png) | ![LenovoController-Next Settings in Dark Mode](assets/Settings_Dark.png) |

## Features

- **Core Lenovo controls without the bloat:** Switch Battery mode (`Conservation`, `Normal`, `Rapid Charge`), Always on USB, Power mode (`Quiet`, `Balance`, `Performance`), Over Drive, Fn Lock, and Touchpad Lock with no ads, accounts, or telemetry.
- **Automatic Light & Dark Mode:** Follows your Windows theme live with native dark title bars, flicker-free window startup, wrapped themed tooltips, and automatic Windows High Contrast support.
- **Auto-switch on AC (opt-in):** Switches Conservation to Normal when you unplug and restores Conservation when you plug back in while the app stays open (minimized is fine).
- **Force Conservation above 76% on AC (opt-in):** Keeps the battery capped at `Conservation` whenever plugged in at `77-100%`, locking `Normal` and `Rapid Charge` with clear hover explanations while active.
- **Optional Start with Windows:** Creates a Windows Task Scheduler logon task with optional `--minimized` launch, configurable startup delay (`None / 10s / 15s / 30s / 60s`), custom-delay preservation, and a warning if you move the app folder.
- **Offline-by-default updates:** Never contacts the internet unless you click **Check Now** or enable `Daily` / `Weekly` checks in Settings.
- **Minimal resource footprint:** Runs as a lightweight software-rendered WPF app (no Direct3D/GPU driver overhead) and pauses power-event listeners when both battery automations are off.

## Quick Start

1. **Download:** Grab the latest `LenovoController-Next-<version>.zip` from [GitHub Releases](https://github.com/Delroy09/LenovoController-Next/releases/latest) (each release includes a SHA-256 checksum).
2. **Extract:** Unzip the `LenovoController-Next` folder to a permanent location. If you plan to use **Start with Windows**, extract it to a protected folder such as `C:\Program Files\LenovoController-Next\` so an elevated logon task cannot be tampered with by standard users.
3. **Run:** Launch `LenovoController-Next.exe`. Windows displays a UAC prompt once so the app can talk to Lenovo's `EnergyDrv` / WMI hardware interfaces; if you enable **Start with Windows**, Task Scheduler launches future sessions automatically at logon without a prompt.

## Tested Laptops

- Legion 7 2020
- Ideapad 510S-14ISK
- Lenovo LOQ Gen 9
- Ideapad Gaming 3

## Disclaimer ⚠️

While this program is made with best efforts to be safe, stable, and support all Lenovo laptops, I cannot guarantee that it won't break something on your device. Use it at your own risk.

## Under the Hood (Technical Details)

<details>
<summary>Expand architecture, resource, and CI details</summary>

- **Build & platform:** SDK-style project targeting `.NET Framework 4.8` (`net48`), C# 7.3, `AnyCPU` with `Prefer32Bit=true`, and **zero NuGet dependencies** across the entire repository (including `tests/`).
- **Low-overhead WPF rendering:** Uses `RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly` at startup before any window or `HwndSource` is created, avoiding Direct3D/GPU driver stack overhead while preserving ClearType, Per-Monitor V2 DPI awareness, native DWM title bars, and Windows High Contrast fallback. Startup/close flicker is suppressed with `DWMWA_CLOAK`, cached theme-matched `WM_ERASEBKGND` GDI brushes, and `CompositionTarget.Rendering` uncloaking with a `250 ms` fallback timer.
- **Event-driven, idle-aware power monitoring:** `AcPowerStatusMonitor` listens to `WM_POWERBROADCAST` (`GUID_ACDC_POWER_SOURCE`, `GUID_BATTERY_PERCENTAGE_REMAINING`, and resume events) with monotonic `Stopwatch` debounce and automatically unregisters/pauses notifications and its message hook whenever both **Auto-switch on AC** and **Force Conservation above 76% on AC** are disabled.
- **Cold-boot safety & read-only refresh:** `EnergyDrv` feature objects are initialized lazily so a delayed driver at logon cannot crash startup. `Refresh()` is strictly read-only and never writes hardware state. Battery automation writes are serialized with generation counters and a write-failure latch.
- **Task Scheduler & safe update launch:** Autostart registers an interactive `HighestAvailable` logon task (`LenovoController-Next`) with battery-friendly settings, no 72-hour execution timeout, and `<Delay>` emitted after `<UserId>` inside `<LogonTrigger>`. Update checks query GitHub's `/releases/latest` redirect with a 5-second timeout, validate canonical release tag URLs, and launch the browser de-elevated via `explorer.exe`.
- **Automated CI verification:** GitHub Actions on `windows-latest` runs deterministic, side-effect-free regression tests (`tests/LenovoController.Tests.csproj`) before packaging app-only release ZIPs (`build.ps1`) and publishing SemVer GitHub Releases.

</details>

## Contributing

Contributions are welcome! See [CONTRIBUTING.md](CONTRIBUTING.md) for technical constraints, test guidelines, Conventional Commits conventions, and contribution licensing/relicensing terms.

## License

LenovoController-Next additions, modifications, and combined releases are licensed under the **PolyForm Noncommercial License 1.0.0**. The upstream base from [ViRb3/LenovoController](https://github.com/ViRb3/LenovoController) remains under its original **MIT License**. See [LICENSE](LICENSE) for both full license texts and required notices.
