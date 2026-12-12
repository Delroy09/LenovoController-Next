# LenovoController-Next

> A lightweight alternative to Lenovo Vantage

> An active fork of the archived [ViRb3/LenovoController](https://github.com/ViRb3/LenovoController) repository, maintained at [Delroy09/LenovoController-Next](https://github.com/Delroy09/LenovoController-Next). Prebuilt binaries are available under [Releases](https://github.com/Delroy09/LenovoController-Next/releases).

---

## What's New in -Next

- **Automatic Windows theme detection:** Light and Dark modes switch live with native dark title bar support, frozen brushes, cached dictionaries, and Windows High Contrast support.
- **High-DPI clarity:** Per-Monitor V2 DPI awareness with layout rounding, pixel snapping, and ClearType rendering.
- **Unchanged core functionality:** No changes to hardware, driver, or WMI functionality, and no added dependencies.
- **Automated GitHub Releases:** GitHub Actions builds on `windows-latest`, auto-increments SemVer tags (`v1.1.0`+) synced with assembly and title-bar versions, and publishes `LenovoController-Next-<tag>.zip` with SHA-256 checksums.

## Tested laptops

- Legion 7 2020
- Ideapad 510S-14ISK
- Lenovo LOQ Gen 9
- Ideapad Gaming 3

## Disclaimer ⚠️

While this program is made with best efforts to be safe, stable, and support all Lenovo laptops, I cannot guarantee that it won't break something on your device. Use it at your own risk.

## Features

- No ads or telemetry
- Uses less resources than Lenovo Vantage
- Automatic Light & Dark Mode

## Contributing

Contributions are welcome. Bug reports, documentation improvements, and focused pull requests are appreciated.

When reporting a bug, include your Lenovo model, Windows version, and steps to reproduce it. For hardware-related changes, describe the device and driver setup you tested.

Please keep changes compatible with .NET Framework 4.7.2 and C# 7.3, avoid adding NuGet dependencies, and explain what you tested in your pull request.

## License

This fork remains available under the MIT License. See [LICENSE](LICENSE); the original copyright and permission notice are retained.
