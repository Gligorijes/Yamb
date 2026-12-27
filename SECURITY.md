# Security Policy

## Supported versions

Security fixes are made on the latest `main` branch and the latest published release. Older releases are kept for historical reference only.

## Reporting a vulnerability

Please do not open a public issue for security problems. Use GitHub's private vulnerability reporting on the repository (Security -> Advisories -> Report a vulnerability), or contact the maintainer through the repository profile. Include the affected version, reproduction steps and relevant logs from `%LOCALAPPDATA%\Yamb\logs\`. No bounty program is currently offered.

## Trust model

### Updates

- Manual update checks (Help) always work. Automatic checks at startup are opt-in via `AutoCheckForUpdates` (default off) and send only the application version in `User-Agent`, with no game data.
- Release metadata is cached in `settings.json` only after URLs and digest pass validation; cached URLs and digests are revalidated on every read.
- Installers must use HTTPS on an exact GitHub host allowlist (`github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com`) and carry a SHA-256 digest in strict `sha256:<64 hex>` format. Redirects are validated hop-by-hop without automatic redirects; downloads are capped at 256 MB and the SHA-256 is verified before installation.
- The installer runs with `--silent --wait-pid <pid> --restart` so the updated game starts after the old process exits.
- Release builds are code-signed with a self-signed certificate unless a trusted certificate is configured; Windows SmartScreen may warn on first run for other users.

### LAN play

- LAN mode uses TLS with an ephemeral self-signed certificate (protocol v4): the guest validates the host certificate fingerprint, and the optional PIN is bound to the certificate with HMAC. When no PIN is configured the host shows a short verification code that the guest confirms, protecting against a man-in-the-middle on the local network.
- Protocol v4 is not compatible with v3 clients (TLS v3 was never released on the stable channel); both peers must run 1.3.0 or later.
- PIN and token comparisons use constant-time equality. After five wrong PIN attempts from one address, further attempts are rejected for 30 seconds; a reconnect with a valid per-session token is not blocked by the PIN lockout.
- Handshakes run concurrently with a bounded number of pending connections so a silent peer or a join waiting for host approval cannot block a real guest or reconnect. LAN frames are capped at 256 KB by one shared protocol constant.
- The host is authoritative and always maps the guest to player index 1. Error responses use stable `LanErrorCode` values; unexpected host exceptions are logged locally and never sent to the guest.
- A mutating request interrupted by a dropped connection is never replayed automatically. The client raises `LanRequestOutcomeUnknownException` and refreshes state from the host; read-only requests may be retried after reconnect.
- Rematch requests are bound to the current game id, so a stale client cannot start a new game. LAN hosts are also discoverable on the local network through a best-effort UDP query on port 47777 (`yamb-discover-v1`).
- LAN play is intended for a trusted local network and remains limited to two players. No server, cloud account or telemetry upload is involved.

### Local data

Saved games, history, achievements, settings and logs live under `%LOCALAPPDATA%\Yamb` (or `YAMB_DATA_DIR` when set). Exported saved-game backups contain player names and scores and should be stored carefully. Local telemetry (`analytics.jsonl`, `domain-events.jsonl`) never leaves the machine. `settings.json` includes a schema version, keeps a `.bak` copy and is recovered from backup (or safely reset) after corruption; a startup notice explains which recovery happened.

### Dependencies and CI

- Central package management pins NuGet versions in `Directory.Packages.props`; `Microsoft.Extensions.*` is at 11.0.1 and NuGet audit warnings are build errors.
- CI runs `tools/check-vulnerable-packages.ps1` over the full transitive graph and `dotnet format --verify-no-changes`.
- GitHub Actions are pinned to full commit SHAs. CI uses `contents: read`; the release job elevates permissions only for publishing, SBOM generation, SHA-256 release notes and build provenance attestations for `YambSetup.exe`, `Yamb.exe` and `sbom.cdx.json`. CI enforces an 85% line coverage gate and checks EF migrations against the model snapshot.
- CodeQL scans C# on pushes and pull requests; Dependabot keeps packages and GitHub Actions updated.
