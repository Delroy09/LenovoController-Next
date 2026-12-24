# Contributing to LenovoController-Next

Thank you for helping improve LenovoController-Next! Bug reports, documentation improvements, and focused pull requests are welcome.

## Reporting Bugs

Include your Lenovo laptop model, Windows version/build, and steps to reproduce the issue. For hardware or driver issues, include your Lenovo Energy Management / `EnergyDrv` driver details if available.

## Technical Guidelines

- **Target framework & language:** `.NET Framework 4.8` (`net48`) and **C# 7.3** (`AnyCPU` with `Prefer32Bit=true`). Avoid C# 8+ syntax (`using var`, `??=`, target-typed `new()`, switch expressions, file-scoped namespaces, `^`/`..`, or `or`/`and`/`not` patterns).
- **Zero NuGet dependencies:** Do not add NuGet packages anywhere in the repository, including `tests/`.
- **Hardware & driver code:** Leave `source/Features/`, `source/Providers/`, and `source/app.manifest` untouched unless your change explicitly requires modifying them, and explain the hardware testing you performed.
- **Core invariants:** Preserve the native Windows DWM title bar, Windows High Contrast fallback, read-only `Refresh()`, offline-by-default update checks, and lazy cold-boot `EnergyDrv` initialization.
- **Tests:** Add or update deterministic, side-effect-free regression tests in `tests/LenovoController.Tests.csproj` (never invoke `schtasks.exe`, write to `HKCU`, or make network requests). Tests run on `windows-latest` in GitHub Actions before release packaging.
- **Commits:** Use Conventional Commits (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`) with an imperative subject line of 72 characters or fewer.

## License & Relicensing Agreement

By submitting a Pull Request to LenovoController-Next, you agree that:

1. Your contributions are licensed under the repository's **PolyForm Noncommercial License 1.0.0** (see [LICENSE](LICENSE)); and
2. You grant the project maintainer permission to relicense your contributions under an OSI-approved open-source license (such as GPLv3 or MIT) in the future.
