# Yamb

[![CI](https://github.com/Gligorijes/Yamb/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Gligorijes/Yamb/actions/workflows/ci.yml)

A modern Windows implementation of the Balkan dice game **Yamb**, built with .NET 10 and WPF.

![Yamb game view](docs/screenshots/06-game-light.png)

The application icon is a five-pip die on a dark rounded tile; sources are kept in `assets/icons` and packaged from `src/Yamb.Presentation.Wpf/Assets`.

## Features

- Single-player, local two-to-four-player and play-against-bot games with expected-value dice holding, stop/roll comparison, announcement decisions, maximum-column targeting, upper-section bonus planning and Max-Min optimization.
- Local multiplayer for 2, 3 or 4 players on one PC with active-sheet switching and live standings, plus distinct player results at game over.
- Bot opponent with four difficulty levels (Normal, Hard, Expert, Master). Expert and Master use exact dice outcomes, a full-game rollout simulator and all legal announcement candidates; Master allows a larger rollout budget (1500 ms) and more candidates. Normal and Hard use progressively cheaper turn search.
- Persistent local bot experience is coarsely generalized across similar positions and capped so learned bias cannot override a clearly better move.
- Smooth high-refresh-rate animations with an optional reduced-motion mode, reduced roll dead time and fewer redundant UI rebuilds.
- Weighty dice throws with tumble, bounce and landing impact, plus optional synthesised sound cues for rolls, holds, scores, Jamb and game over.
- Per-monitor DPI awareness, so the UI stays sharp when moved between displays with different scaling.
- Local crash log with a copyable diagnostic report; manual in-app update check under Help and an opt-in startup check in Settings (off by default). Downloads come only from allowlisted HTTPS GitHub hosts, require a strict `sha256:<64 hex>` digest, follow manually validated redirects, are capped at 256 MB, and install silently with `--restart`.
- Encrypted two-player LAN play over TLS with optional PIN/verification code, per-session reconnect tokens, PIN lockout, bounded handshakes, UDP discovery, safe rematch requests and preview scores (protocol v4). Read-only requests retry after reconnect; mutating requests never replay automatically.
- Progress screen with 16 local achievements and player records, plus a six-step interactive tutorial.
- 4 to 10 score columns, with 5 or 6 dice.
- Live score totals with an option to hide them until the game ends.
- Manual announcement confirmation right after the first roll of a turn.
- Saved-game chooser with player summaries, progress, continue and delete actions, plus JSON export/import backup of all saved games.
- One-click safe mode in Settings that disables animations and sound.
- Leaderboard tabs per column count with dice-count and mode filters, a stats strip (games, bot record, average, best) and player records. Scores are kept locally per variant, dice count and mode.
- Eight themes: Light (default, white and light blue), Dark (navy and white), Midnight, Emerald, Sunset, Rose, High contrast and a Custom theme maker with per-colour hex input, quick presets and live preview.
- Serbian, English and German interface with full resource parity across all three languages.
- Keyboard shortcuts (`R`/`Space` roll, `1`–`6` hold, arrow keys select, `Enter` writes, `F1` help) and searchable rules.
- Pips, numbers and Roman-numeral dice faces.
- Special celebration for a handwritten Jamb in the Hand column.
- Optional Ko-fi support card in Settings for anyone who wants to help fund development.

## Install

Download `YambSetup.exe` from the [latest release](https://github.com/Gligorijes/Yamb/releases/latest) and run it. The installer is per-user and needs no administrator rights; it installs to `%LOCALAPPDATA%\Programs\Yamb` by default and creates a Start Menu shortcut.

1. Run `YambSetup.exe`.
2. Keep the default folder or choose another one.
3. Launch Yamb from the Start Menu.

The current installer is signed with a **self-signed** certificate, so Windows SmartScreen may still show **Windows protected your PC** or an unknown publisher warning. If you downloaded the file from this repository's Releases page, choose **More info -> Run anyway**. Saved games and settings live in `%LOCALAPPDATA%\Yamb` and are preserved across upgrades and uninstalls.

Windows 10 or newer is required; the .NET runtime is bundled, so nothing else needs to be installed.

## Support the project

Yamb is developed in the open and stays free. If you enjoy the game and want to support further development, you can buy the developer a coffee:

[![Support on Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/gligorijes)

The same option is available in the app inside **Settings**, in the support card. Donations are always optional and never unlock or lock any game content.

## Screenshots

| Menu | Saved games |
| --- | --- |
| ![Main menu](docs/screenshots/03-menu-light.png) | ![Saved games](docs/screenshots/07-saved-games.png) |

| Settings | Help and rules |
| --- | --- |
| ![Settings](docs/screenshots/05-settings-light.png) | ![Help](docs/screenshots/08-help-rules.png) |

| Rose settings | Rose menu |
| --- | --- |
| ![Rose settings](docs/screenshots/10-settings-rose.png) | ![Rose menu](docs/screenshots/11-menu-rose.png) |

| Bot mode | Bot game |
| --- | --- |
| ![Bot mode](docs/screenshots/12-bot-mode.png) | ![Bot game](docs/screenshots/13-bot-game.png) |

| Settings – support card |
| --- |
| ![Support card](docs/screenshots/14-settings-support.png) |

## Keyboard shortcuts

| Key | Action |
| --- | --- |
| `R` or `Space` | Roll the dice |
| `1` to `6` | Hold or release the matching die |
| `Enter` | Write the announced cell after the third roll |
| `F1` | Open Help on the columns page |

Shortcuts are ignored while a dialog is open.

## Architecture

The solution follows a Clean Architecture layout:

- `Yamb.Domain` - game rules, scoring and domain model.
- `Yamb.Application` - use cases, DTOs and service interfaces.
- `Yamb.Infrastructure` - SQLite persistence with EF Core.
- `Yamb.Presentation` - legacy console front end for developers; it shares the domain and bot logic, but does not have WPF feature parity.
- `Yamb.Presentation.Wpf` - WPF desktop application (the supported front end).
- `tests` - domain, application, infrastructure and WPF helper tests.

## Requirements

- Windows 10 22H2 or newer. Windows 11 is recommended because Windows 10 reached end of support in October 2025.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

## Build and run

```powershell
dotnet build YambGame.sln -c Release
dotnet run --project src/Yamb.Presentation.Wpf/Yamb.Presentation.Wpf.csproj -c Release
```

The console front end is a legacy developer tool for exercising rules and bot decisions; it is not the supported game UI:

```powershell
dotnet run --project src/Yamb.Presentation/Yamb.Presentation.csproj -c Release
```

Builds treat warnings as errors and run the .NET analyzers. NuGet versions are pinned centrally in `Directory.Packages.props`.

## Tests

```powershell
dotnet test YambGame.sln -c Release
```

To collect coverage and enforce the 85% line gate locally:

```powershell
dotnet test YambGame.sln -c Release --collect:"XPlat Code Coverage;Format=cobertura" --results-directory coverage
powershell -ExecutionPolicy Bypass -File tools/check-coverage.ps1 -MinimumLineCoverage 85
```

CI runs the same build, EF Core pending-model check, NuGet vulnerability audit (with NU1901–NU1904 as errors), `dotnet format --verify-no-changes`, test and 85% coverage gate on `windows-latest`. The line gate covers the domain, application and infrastructure layers; the WPF and console front ends are excluded because the WPF UI is validated by the UI Automation E2E suite. Mutation testing with Stryker.NET (`stryker-config.json`) runs weekly and on manual workflow dispatch, with a 60% break threshold. Dependabot keeps NuGet and GitHub Actions current, and CodeQL scans the C# code on every push to `main`.

## Development tools

Build the Release configuration first, then run:

```powershell
powershell -ExecutionPolicy Bypass -File tools/wpf-e2e-test.ps1
powershell -ExecutionPolicy Bypass -File tools/wpf-screenshots.ps1
```

- `wpf-e2e-test.ps1` drives the real WPF app through UI Automation and checks the main flows. It runs against an isolated temporary data directory via `YAMB_DATA_DIR`, so your real saved games are never touched. Set `YAMB_E2E_CLEANUP=0` to keep the temporary data for debugging.
- `wpf-screenshots.ps1` regenerates the images in `docs/screenshots` against an isolated temporary data directory (`YAMB_DATA_DIR`), leaving your real saved games untouched.
- `wpf-visual-check.ps1` captures diagnostic screenshots and colour metrics for theme checks.
- `wpf-visual-regression.ps1` regenerates all screenshots into a temporary folder and compares each one against `docs/screenshots` with a pixel-difference tolerance. Run it locally after UI changes (`-TolerancePercent 5`); CI currently runs it as a non-blocking report because hosted runner DPI/window size differs from the baseline captures.
- `check-coverage.ps1` aggregates all Cobertura reports and fails below the configured line-coverage threshold.
- `check-vulnerable-packages.ps1` restores the solution and fails if `dotnet list package --vulnerable --include-transitive` reports any vulnerable top-level or transitive NuGet package; CI runs it on every push and pull request.
- `Yamb.Bot.Benchmark` (part of the solution) plays headless bot-vs-bot matches:

  ```powershell
  dotnet run --project tools/Yamb.Bot.Benchmark -c Release -- --games 100 --variant Seven --dice 6 --seed 12345 --fixed-rollouts
  ```

  `--seed` controls the game dice stream; `--fixed-rollouts` disables the wall-clock cutoff so each bot runs its full rollout count and the run is reproducible. Omit `--fixed-rollouts` for time-budgeted play, and use `--expert-budget` / `--master-budget` to override the per-decision rollout budgets for faster scaled benchmarks. Add `--audit-every N` (with optional `--audit-budget ms`) to independently audit every Nth move decision and report rollout-estimated regret, including decisions made in lost games.
- `Yamb.Bot.Trainer` (part of the solution) runs offline bot-vs-bot self-play and writes the persistent experience model:

  ```powershell
  dotnet run --project tools/Yamb.Bot.Trainer -c Release -- --games 100 --difficulty Normal --seed 12345 --out artifacts/bot-experience.json
  ```

  Use `--difficulty Normal` or `Hard` so the accumulated experience is used by `MoveValue`; Expert/Master primarily rely on rollout search.

## Local data

Saved games, game history, achievements, settings, the leaderboard, logs and best-effort local telemetry (`analytics.jsonl`, `domain-events.jsonl`) are stored in:

```text
%LOCALAPPDATA%\Yamb
```

Telemetry stays on the machine and never leaves it. It is not anonymous: the analytics log can contain player names entered during the game. The database, settings and achievements are intentionally excluded from the repository. `settings.json` carries a schema version and keeps a `.bak` copy, so a corrupt file is recovered from backup or safely reset with a startup notice. Unhandled errors are appended to `%LOCALAPPDATA%\Yamb\logs\crash.log`, LAN diagnostics to `logs\lan.jsonl`, and infrastructure warnings to `logs\infrastructure.log`; only one running game per data directory is allowed, and a second launch focuses the existing window.

## Release build

The build script produces two self-contained Windows x64 artifacts locally:

- `Yamb.exe` – a portable file; no .NET runtime and no extra files are required.
- `YambSetup.exe` – the published installer. It embeds the game, asks for the target directory, creates Start Menu/desktop shortcuts, writes an uninstall entry and preserves saved games/settings on uninstall.

Build both with:

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-release.ps1 -Version 1.3.0
```

Artifacts and their SHA-256 hashes are printed at the end and written to `artifacts/release`. Use `-SkipTests` only when re-publishing an already verified build.

The release workflow is tag-driven: pushing a tag such as `v1.3.0` builds and attaches `YambSetup.exe`, the portable single-file `Yamb.exe` and the CycloneDX SBOM `sbom.cdx.json`. All three assets are attested with GitHub build provenance and their SHA-256 hashes are appended to the release notes. The frozen `v1.0.0` release stays exactly as it was. See [docs/RELEASE.md](docs/RELEASE.md) for the full checklist.

Code signing is optional: set `YAMB_SIGNING_PFX` and `YAMB_SIGNING_PASSWORD`, or `YAMB_SIGNING_THUMBPRINT` for a certificate already installed in the Windows store (plus optional `YAMB_TIMESTAMP_URL` / `SIGNTOOL_PATH`). In CI, use the `WINDOWS_SIGNING_PFX_BASE64` and `WINDOWS_SIGNING_PFX_PASSWORD` secrets.

This repository currently uses a **self-signed** code-signing certificate, created with:

```powershell
powershell -ExecutionPolicy Bypass -File tools/new-selfsigned-cert.ps1
```

The script creates `CN=Yamb Self-Signed Code Signing` in `CurrentUser\My`, exports the public certificate to `artifacts/signing/YambSelfSigned.cer`, and prints the thumbprint. Sign a local release build with:

```powershell
$env:YAMB_SIGNING_THUMBPRINT = '<thumbprint>'
powershell -ExecutionPolicy Bypass -File tools/build-release.ps1
```

`build-release.ps1` uses `signtool.exe` when available and otherwise falls back to PowerShell `Set-AuthenticodeSignature`. A self-signed certificate is trusted only on machines where its public `.cer` is imported into Trusted Root / Trusted Publishers (the script's `-Trust` switch does this for the current user), so other users will still see an untrusted publisher / SmartScreen warning. Use `tools/check-signing.ps1` to list available certificates and verify the produced executables.

## License

This project is licensed under the **GNU General Public License v3.0 or later** (`GPL-3.0-or-later`). See [LICENSE](LICENSE) for the full text.

- Source code: <https://github.com/Gligorijes/Yamb>
- Third-party components and their licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)
- Security notes and update/LAN trust model: [SECURITY.md](SECURITY.md)
- Versions published before the license change remain available under the MIT License.

## Versioning

The version shown under **Help > About** comes from assembly metadata and is `1.3.0` for this release. Patch releases (`1.2.1`, `1.2.2`) are used for fixes and small changes; minor releases (`1.3.0`) are reserved for larger feature sets. Bump every reference with `tools/bump-version.ps1`, then follow [docs/RELEASE.md](docs/RELEASE.md). Build history is documented in [CHANGELOG.md](CHANGELOG.md).
