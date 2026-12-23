# LenovoController-Next — Agent Rules

## Architecture & Build Constraints

- Target `net48`, `LangVersion 7.3` (no C# 8+ syntax: no `using var`, `??=`, target-typed `new()`, switch expressions, file-scoped namespaces, `^`/`..`, or `or`/`and`/`not` patterns).
- Platform: `AnyCPU` with `Prefer32Bit=true`.
- **Zero NuGet dependencies repo-wide** (including `tests/`).
- Linux Codespaces lack the .NET Framework 4.8 targeting pack; authoritative build and test execution run in GitHub Actions (`windows-latest` + MSBuild).

## Protected Paths (Never Modify Unless Explicitly Instructed)

- `source/Features/`
- `source/Providers/`
- `source/app.manifest`

## Core Invariants

- Preserve the native Windows DWM title bar (no `WindowChrome`) and Windows High Contrast fallback (never override `SystemColors` globally).
- `Refresh()` must remain strictly read-only (never calls `SetState()`).
- Updates are offline-by-default (`Off (Manual only)`).
- Keep `EnergyDrv` initialization lazy and cold-boot safe in `MainWindow` (never eager field initializers that crash startup if the driver is delayed).
- Keep all battery automation serialized through the single `_isAutomationBusy` coordinator and generation counters.
- Release packaging (`build.ps1`) must ship only the app output from `source/bin/LenovoController-Next` (never test assemblies).

## Testing & Verification

- Regression tests live in `tests/LenovoController.Tests.csproj` (zero-NuGet console runner) and gate releases in `.github/workflows/main.yml`.
- All unit tests must have zero host side effects (never run `schtasks.exe`, never write to HKCU, never make network requests).
- Before committing, validate XML/XAML parsing, run a C# 7.3 syntax scan, and run `git diff --check`.

## Git & Reporting Workflow

- **Never run `git push`** unless explicitly instructed in the current turn.
- **Never run `git add .` or `git add -A`** — stage only exact intended files and never stage untracked audit/report `.md` files.
- For audits, cross-checks, or implementation diffs, export full reports to `AGENT_REPORT.md` in the repo root (always overwrite this single file instead of creating timestamped copies) and keep chat responses concise.

## Commit & Changelog Standards

- **Commits:** Use Conventional Commits (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`) with an imperative subject line `<= 72` characters and an optional concise bullet body explaining *why* and key changes.
- **Changelog:** Use Keep-a-Changelog sections (`### Added`, `### Changed`, `### Fixed`, `### Removed`) written in human-readable technical prose — describe user-visible behavior and relevant Win32, registry, or feature names, and avoid dumping internal private field names.
