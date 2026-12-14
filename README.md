# Yamb

[![CI](https://github.com/Gligorijes/Yamb-C-/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Gligorijes/Yamb-C-/actions/workflows/ci.yml)

A modern Windows implementation of the Balkan dice game **Yamb**, built with .NET 10 and WPF.

![Yamb game view](docs/screenshots/06-game-light.png)

The application icon is a five-pip die on a dark rounded tile; sources are kept in `ikonice(folder za sad)` and packaged from `src/Yamb.Presentation.Wpf/Assets`.

## Features

- Single-player, local two-player and play-against-bot games with expected-value dice holding, stop/roll comparison, announcement decisions, maximum-column targeting, upper-section bonus planning and Max–Min optimization.
- Bot opponent with four difficulty levels (Normal, Hard, Expert, Master). Expert and Master use exact dice outcomes, a full-game rollout simulator and all legal announcement candidates; Master allows a larger rollout budget (1500 ms) and more candidates. Normal and Hard use progressively cheaper turn search.
- Persistent local bot experience is coarsely generalized across similar positions and capped so learned bias cannot override a clearly better move.
- Smooth high-refresh-rate animations with a configurable 24–999 FPS slider, reduced roll dead time and fewer redundant UI rebuilds.
- 4 to 10 score columns, with 5 or 6 dice.
- Live score totals with an option to hide them until the game ends.
- Manual announcement confirmation right after the first roll of a turn.
- Saved-game chooser with player summaries, progress, continue and delete actions.
- Local top-50 leaderboard per column count, with a separate entry for each player.
- Seven themes: Light (default, white and light blue), Dark (navy and white), Midnight, Emerald, Sunset, Rose and a Custom theme maker with per-colour hex input, quick presets and live preview.
- Serbian and English interface.
- Keyboard shortcuts, F1 help and searchable rules.
- Pips, numbers and Roman-numeral dice faces.
- Special celebration for a handwritten Jamb in the Hand column.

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
- `Yamb.Presentation` - console front end.
- `Yamb.Presentation.Wpf` - WPF desktop application.
- `tests` - domain, application and infrastructure tests.

## Requirements

- Windows 10 22H2 or newer. Windows 11 is recommended because Windows 10 reached end of support in October 2025.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

## Build and run

```powershell
dotnet build YambGame.sln -c Release
dotnet run --project src/Yamb.Presentation.Wpf/Yamb.Presentation.Wpf.csproj -c Release
```

The console front end is available too:

```powershell
dotnet run --project src/Yamb.Presentation/Yamb.Presentation.csproj -c Release
```

## Tests

```powershell
dotnet test YambGame.sln -c Release
```

To collect coverage and enforce the 80% line gate locally:

```powershell
dotnet test YambGame.sln -c Release --collect:"XPlat Code Coverage;Format=cobertura" --results-directory coverage
powershell -ExecutionPolicy Bypass -File tools/check-coverage.ps1
```

CI runs the same build, test and coverage gate on `windows-latest`. Mutation testing with Stryker.NET (`stryker-config.json`) runs weekly and on manual workflow dispatch, with a 60% break threshold.

## Development tools

Build the Release configuration first, then run:

```powershell
powershell -ExecutionPolicy Bypass -File tools/wpf-e2e-test.ps1
powershell -ExecutionPolicy Bypass -File tools/wpf-screenshots.ps1
```

- `wpf-e2e-test.ps1` drives the real WPF app through UI Automation and checks the main flows. It runs against an isolated temporary data directory via `YAMB_DATA_DIR`, so your real saved games are never touched. Set `YAMB_E2E_CLEANUP=0` to keep the temporary data for debugging.
- `wpf-screenshots.ps1` regenerates the images in `docs/screenshots`, also restoring local data afterwards.
- `wpf-visual-check.ps1` captures diagnostic screenshots and colour metrics for theme checks.
- `check-coverage.ps1` aggregates all Cobertura reports and fails below the configured line-coverage threshold.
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

Saved games, settings, the leaderboard and best-effort local telemetry (`analytics.jsonl`, `domain-events.jsonl`) are stored in:

```text
%LOCALAPPDATA%\Yamb
```

Telemetry stays on the machine and never leaves it. It is not anonymous: the analytics log can contain player names entered during the game. The database and local settings are intentionally excluded from the repository.

## Release build

A release consists of two self-contained artifacts for Windows x64:

- `Yamb.exe` — a single portable file; no .NET runtime and no extra files are required.
- `YambSetup.exe` — a real installer that embeds the game, asks for the target directory, creates Start Menu/desktop shortcuts, writes an uninstall entry and preserves saved games/settings on uninstall.

Build both with:

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-release.ps1 -Version 1.0.0
```

Artifacts and their SHA-256 hashes are printed at the end and written to `artifacts/release`. Use `-SkipTests` only when re-publishing an already verified build.

To Authenticode-sign both artifacts, pass a PFX certificate (requires `signtool.exe` from the Windows SDK):

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-release.ps1 -Version 1.0.0 `
  -CertificatePath C:\secure\yamb.pfx -CertificatePassword $env:YAMB_CERT_PASSWORD
```

The standalone `Yamb.exe` is signed before the installer embeds it, so the installed copy is signed as well. Without `-CertificatePath`, artifacts are built unsigned.

## Versioning

The version shown under **Help > About** comes from assembly metadata and is `1.0.0` for this release. Build history is documented in [CHANGELOG.md](CHANGELOG.md).
