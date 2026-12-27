# Architecture

Yamb follows a Clean Architecture layout. Game rules stay independent of storage and UI, and the WPF application is the only supported front end.

## Layers

| Project | Responsibility |
| --- | --- |
| `Yamb.Domain` | Pure rules: `YambGame`, `Player`, `Scoresheet`, `ScoringEngine`, `ColumnValidator`, snapshots, domain events/exceptions. No external dependencies. |
| `Yamb.Application` | Use cases and contracts: `GameService` (per-game locks, retryable completion), `LeaderboardService` (column/dice/mode buckets), `StatsService`, `AchievementsService`, bot advisor v2 and repository interfaces/DTOs. |
| `Yamb.Infrastructure` | EF Core SQLite persistence and migrations, JSON achievement/experience stores, local file logging and JSONL telemetry. |
| `Yamb.Presentation.Wpf` | WPF UI (view models plus views), themes, resx localization (sr/en/de), update pipeline and TLS LAN host/client. |
| `Yamb.Presentation` | Legacy console front end for developers. |

## Game and data flow

1. `GameService` serializes mutations per game with a keyed async lock, applies moves through `YambGame` and saves snapshots.
2. Completion is idempotent: leaderboard submission, `GameHistory` recording and achievement evaluation are retried on the next load if any step fails; `CompletionRecorded` is stored only after success.
3. `StatsService` reads aggregates from `IGameHistoryAggregateRepository` (SQL implementation) and falls back to in-memory aggregation for simple repositories. Best/average scores count every human participant; per-name records follow the human player in bot games.
4. Snapshots carry the full `GameRuleset` and `RulesVersion`; `FromSnapshot` sanitizes corrupt values, validates names and player counts and rejects duplicate names.

## Persistence and migrations

- Migrations: Initial schema -> `AddLeaderboardGameId` -> `LeaderboardByColumnCount` (upstream 1.2.4+) -> `AddLeaderboardMetadataAndGameHistory` (1.3.0, adds `DiceCount`, `Mode`, `GameHistory`, the filtered unique `(GameId, PlayerName)` index and dedupe cleanup).
- Legacy databases without migration history are stamped by `InitializeYambDatabaseAsync`; a legacy database that already contains the merged columns/tables is stamped through the latest migration.
- Settings/achievements JSON files use atomic temp writes; achievements keep a `.bak` copy and only report an unlock after a successful write.
- Infrastructure warnings are written through `ILogger` to `logs/infrastructure.log`; WPF pre-DI diagnostics use `AppLog`/`CrashReporter`.

## Update and LAN

- `UpdateService` is the single check/cache/persistence path used by the title-bar updater (opt-in auto-check only) and Help (manual check always available). `UpdateChecker` validates the GitHub release payload, `UpdateInstaller` enforces the exact host allowlist, manual redirect validation, strict `sha256:<64 hex>` digest and 256 MB cap, and hands the installer `--silent --wait-pid <pid> --restart`.
- LAN uses TLS with an ephemeral certificate, certificate pinning, HMAC-bound PIN and a verification code fallback (protocol v4). Each connection handshakes in its own task (at most 8 pending), frames are capped at 256 KiB, and optional UDP discovery uses port 47777 (`yamb-discover-v1`). Read-only requests may be retried after reconnect; mutating requests raise `LanRequestOutcomeUnknownException` instead of being replayed.

## Testing

- Domain tests include corrupted-snapshot fuzzing; application tests cover completion retry, stats, achievements and leaderboard buckets; infrastructure tests cover fresh/legacy/1.2.3/1.2.6 migration paths and SQL/fallback parity.
- `tools/wpf-e2e-test.ps1` drives the WPF app through UI Automation; `tools/wpf-visual-regression.ps1` compares screenshots; CI enforces coverage, formatting and the transitive vulnerability audit.
