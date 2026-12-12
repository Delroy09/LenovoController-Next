# Changelog

All notable changes to LenovoController-Next are documented in this file.

## [Unreleased]

- Fixed horizontal window layout shift when selecting wider options (`SizeToContent`) by keeping option label font weights constant across checked and unchecked states.
- Refined Light Mode radio buttons with a thinner 1px ring and 6x6 indicator dot, and removed row hover background fill for a cleaner native look.

## [1.1.0]

- Added live Windows Light and Dark mode switching with DWM dark title bar interop and automatic High Contrast fallback.
- Froze all theme `SolidColorBrush` resources (`po:Freeze="True"`) and cached `DarkTheme`/`LightTheme` dictionaries in `ThemeManager` for zero-overhead theme switching.
- Enabled Per-Monitor V2 DPI awareness in `app.manifest` alongside layout rounding, pixel snapping, and ClearType display text rendering.
- Rebranded assembly metadata, window title (`v{Major}.{Minor}.{Build}`), and `build.ps1` packaging to `LenovoController-Next` with automated SemVer GitHub Releases.
- Preserved upstream hardware, driver, and WMI feature logic with zero added NuGet dependencies (.NET Framework 4.7.2 / C# 7.3).
