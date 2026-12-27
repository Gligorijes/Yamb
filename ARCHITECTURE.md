# Architecture

Yamb follows a Clean Architecture layout. Game rules stay independent of storage and UI, and the WPF application is the only supported front end.

## Layers

| Project | Responsibility |
| --- | --- |
| `Yamb.Domain` | Pure rules: `YambGame`, `Player`, `Scoresheet`, `ScoringEngine`, `ColumnValidator`, snapshots, domain events/exceptions. No external dependencies. |
| `Yamb.Application` | Use cases and contracts: `GameService` (per-game locks, retryable completion), `LeaderboardService` (column/dice/mode buckets), `StatsService`, `AchievementsService`, bot advisor v2 and repository interfaces/DTOs. |
| `Yamb.Infrastructure` | EF Core SQLite persistence and migrations, JSON achievement/experience stores, local file logging and JSONL telemetry. |
| `Yamb.Presentation.Wpf` | WPF MVVM UI (view models plus views), themes including High contrast, resx localization (sr/en/de), update pipeline and TLS LAN host/client. |
| `Yamb.Presentation` | Legacy console front end for developers. |

## Game and data flow

1. `GameService` serializes mutations per game with a keyed async lock, applies moves through `YambGame` and saves snapshots. Local games accept 2–4 players; bot and LAN games remain two-player.
2. Completion is idempotent: leaderboard submission, `GameHistory` recording and achievement evaluation are retried on the next load if any step fails; `CompletionRecorded` is stored only after success.
3. `StatsService` reads aggregates from `IGameHistoryAggregateRepository` (SQL implementation) and falls back to in-memory aggregation for simple repositories. Best/average scores count every human participant; per-name records follow the human player in bot games.
4. Snapshots carry the full `GameRuleset` and `RulesVersion`; `FromSnapshot` sanitizes corrupt values, validates names (`Player.NormalizeName`: trim, max 32, no control characters, unique in a game) and player counts and rejects duplicate names.
5. `GameViewModel` is the single game-screen source of truth: it owns `GameSession` (snapshot/preview state), the busy guard, `BotTurnRunner` and `LanGameCoordinator`. Views render state and forward input only.

## Persistence and migrations

- Migrations: Initial schema -> `AddLeaderboardGameId` -> `LeaderboardByColumnCount` (1.2.4+) -> `AddLeaderboardMetadataAndGameHistory` (1.3.0, adds `DiceCount`, `Mode`, `GameHistory`, the filtered unique `(GameId, PlayerName)` index and dedupe cleanup).
- Legacy databases without migration history are stamped by `InitializeYambDatabaseAsync`; a legacy database that already contains the merged columns/tables is stamped through the latest migration.
- Migration tests cover fresh databases, 1.0.0 legacy databases, 1.2.3 and 1.2.6 fixtures; tests also assert `HasPendingModelChanges()` is false and CI runs `dotnet ef migrations has-pending-model-changes`.
- Settings (`settings.json` with schema version and `.bak` recovery), achievements (`achievements.json` with `.bak`) and bot experience JSON files use atomic temp writes; achievements only report an unlock after a successful write.
- Infrastructure warnings are written through `ILogger` to `logs/infrastructure.log`; WPF pre-DI diagnostics use `AppLog`/`CrashReporter`.

## Update pipeline

- `UpdateService` is the single check/cache/persistence path. Manual checks in Help always run; the title-bar startup check only runs when `AutoCheckForUpdates` is enabled and uses the six-hour cache. Cached URLs and digests are revalidated on every read.
- `UpdateChecker` validates the GitHub release payload with an exact HTTPS host allowlist (`github.com` for releases; `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com` for downloads) and a strict `sha256:<64 hex>` digest.
- `UpdateInstaller` disables automatic redirects, validates every redirect hop before contacting it, caps downloads at 256 MB, verifies SHA-256, and hands the installer `--silent --wait-pid <pid> --restart` so the updated game starts after the old process exits.
- Title-bar download progress and Help share the same `UpdateService`; there is no separate update dialog or downloader pipeline.

## LAN protocol (v4)

- TLS wraps 4-byte little-endian length-prefixed JSON frames capped at 256 KiB. Optional UDP discovery uses port 47777 (`yamb-discover-v1`).
- The guest sends `LanHello` (protocol version 4, name, optional PIN, reconnect token). The host verifies TLS certificate binding/HMAC for PIN, shows a verification code when no PIN is configured, enforces `Player.NormalizeName`, lockout (5 attempts / 30 s per IP), and validates join approval.
- Each accepted connection runs its handshake in its own task with at most 8 pending handshakes, so a silent probe or slow approval cannot block a real guest or reconnect. `DisposeAsync` waits for pending handshakes.
- Requests carry a `LanMethod`; responses carry `Ok`, a stable `LanErrorCode`, optional safe `Error` text and a `GameDto`, moves, preview score or current game id. Unexpected host exceptions are logged locally and never leaked.
- The host is authoritative and always maps the guest to player index 1. Heartbeats, 40 requests/second rate limiting, request-id limits and enum validation remain in force.
- Read-only requests (`GetGame`, `GetAvailableMoves`, `GetAnnouncementCandidates`, `GetSession`, `Ping`, `PreviewScore`) may be retried after reconnect; mutating requests (`RollDice`, `ToggleHold`, `Announce`, `WriteScore`, `RequestRematch`) are never replayed and raise `LanRequestOutcomeUnknownException` so the UI can resync and show inline status.
- `RequestRematch` is bound to the current game id; a stale client cannot start a new game. LAN remains two-player.

## WPF presentation and localization

- View models: `MainWindowViewModel`, `GameViewModel`, `NewGameViewModel`, `SettingsViewModel`, `HelpViewModel`, `LeaderboardViewModel`.
- New game: local 2/3/4-player selection, four bot difficulty levels, LAN host/join with PIN and UDP discovery, localized name validation.
- Leaderboard: existing column tabs plus dice-count/mode filters, stats strip and player records.
- Game view: single/2-player/multi-sheet layouts with active-sheet switching and standings; game-over dialog with Play again, High scores and Menu plus newly unlocked achievements; LAN rematch and reconnect handling; inline result-unknown status.
- Additional screens: `AchievementsView` (16 achievements and player records), `TutorialView` (six steps), and the High contrast theme registered in `ThemeManager`.
- Localization: `Strings.resx`, `Strings.en.resx` and `Strings.de.resx` have identical keys and placeholders. `Localization.Format` uses the selected language culture (`sr-RS`, `en-US`, `de-DE`) for numeric formatting.
- Themes: Light, Dark, Midnight, Emerald, Sunset, Rose, High contrast and Custom (with contrast warning).

## Testing

- Domain tests include corrupted-snapshot fuzzing; application tests cover completion retry, stats, achievements, 3–4 players and leaderboard buckets; infrastructure tests cover fresh/legacy/1.2.3/1.2.6 migration paths and SQL/fallback parity; WPF tests cover view models, update/settings security, LAN hardening, MVVM collaborators and localization parity.
- `tools/wpf-e2e-test.ps1` drives the WPF app through UI Automation (including keyboard shortcuts, 3-player flow, tutorial, achievements and high-contrast persistence); `tools/wpf-visual-regression.ps1` compares screenshots when run on an interactive desktop.
- CI enforces the 85% line coverage gate, formatting, EF model sync and the transitive vulnerability audit.
