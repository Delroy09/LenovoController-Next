# LenovoController-Next

> A lightweight alternative to Lenovo Vantage

> An active fork of the archived [ViRb3/LenovoController](https://github.com/ViRb3/LenovoController) repository, maintained at [Delroy09/LenovoController-Next](https://github.com/Delroy09/LenovoController-Next). Prebuilt binaries are available under [Releases](https://github.com/Delroy09/LenovoController-Next/releases).

---

## Screenshots

| Light Mode | Dark Mode |
| :---: | :---: |
| ![LenovoController-Next main window in Light Mode](assets/Home_Light.png) | ![LenovoController-Next main window in Dark Mode](assets/Home_Dark.png) |
| ![LenovoController-Next Settings in Light Mode](assets/Settings_Light.png) | ![LenovoController-Next Settings in Dark Mode](assets/Settings_Dark.png) |

## What's New in -Next

- **Modern zero-dependency build:** Targets `.NET Framework 4.8` (`net48`) and C# 7.3 with **zero NuGet dependencies**.
- **System-aware Light & Dark themes:** Live Windows theme switching with native DWM dark title bars, flicker-hardened startup/close (`DWMWA_CLOAK` and theme-matched background erase), themed `ComboBox` popups and wrapped tooltips, and automatic Windows High Contrast fallback.
- **High-DPI clarity:** Per-Monitor V2 DPI awareness with layout rounding, pixel snapping, and ClearType rendering.
- **Battery automation & safety:** Opt-in **Auto-switch on AC** (Conservation ↔ Normal on unplug/replug) and opt-in **Force Conservation above 76% on AC** (locks `Normal` and `Rapid Charge` with disabled-control tooltips while active), backed by lazy cold-boot `EnergyDrv` initialization, monotonic debounce, and strictly read-only `Refresh()`.
- **Task Scheduler autostart:** Optional logon task (`HighestAvailable`, battery-friendly) with `--minimized` support, configurable startup delay (`None / 10s / 15s / 30s / 60s`), custom-delay preservation, and path-mismatch protection.
- **Offline-by-default update checks:** Manual **Check Now** plus opt-in `Off / Daily / Weekly` GitHub Releases checks (5-second timeout, de-elevated browser launch).
- **Automated CI releases:** GitHub Actions on `windows-latest` runs deterministic regression tests (`tests/LenovoController.Tests.csproj`), bumps SemVer tags synced with assembly and title-bar versions, and publishes `LenovoController-Next-<tag>.zip` with SHA-256 checksums.

## Tested laptops

- Legion 7 2020
- Ideapad 510S-14ISK
- Lenovo LOQ Gen 9
- Ideapad Gaming 3

## Disclaimer ⚠️

While this program is made with best efforts to be safe, stable, and support all Lenovo laptops, I cannot guarantee that it won't break something on your device. Use it at your own risk.

## Features

- No ads or telemetry
- Uses far fewer resources than Lenovo Vantage
- Core controls preserved: Battery mode, Always on USB, Power mode, Over Drive, Fn Lock, and Touchpad Lock
- Opt-in battery automation (**Auto-switch on AC** and **Force Conservation above 76% on AC**)
- System-aware Light & Dark Mode with High Contrast fallback
- Task Scheduler startup with configurable delay and `--minimized` launch
- Offline-by-default update checks (`Off / Daily / Weekly` and manual **Check Now**)

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for technical guidelines, test requirements, Conventional Commits expectations, and contribution licensing/relicensing terms.

## License

LenovoController-Next additions, modifications, and combined releases are licensed under the **PolyForm Noncommercial License 1.0.0**. The upstream base from [ViRb3/LenovoController](https://github.com/ViRb3/LenovoController) remains under its original **MIT License**. See [LICENSE](LICENSE) for both full license texts and required notices.
