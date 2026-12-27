# Security Policy

## Supported versions

Security fixes are made on the latest `main` branch and the latest published release. Older releases are kept for historical reference only.

## Reporting a vulnerability

Please do not open a public issue for security problems. Use GitHub's private vulnerability reporting on the repository (Security -> Advisories -> Report a vulnerability), or contact the maintainer through the repository profile. Include the affected version, reproduction steps and relevant logs from `%LOCALAPPDATA%\Yamb\logs\`. No bounty program is currently offered.

## Trust model

### Updates

- Update checks call the public GitHub releases API over HTTPS and send only the application version in `User-Agent`.
- Installers must come from HTTPS GitHub hosts and carry a SHA-256 digest in GitHub's `sha256:<64 hex>` format; the download is verified before installation.
- The installer runs with `--silent --wait-pid <pid> --restart` so the updated game starts after the old process exits.
- Release builds are code-signed with a self-signed certificate unless a trusted certificate is configured; Windows SmartScreen may warn on first run for other users.

### LAN play

- LAN mode uses TLS with an ephemeral self-signed certificate (protocol v3): the guest validates the host certificate fingerprint, and the optional PIN is bound to the certificate with HMAC. When no PIN is configured the host shows a short verification code that the guest confirms, protecting against a man-in-the-middle on the local network.
- Reconnect uses a per-session token. Heartbeats and rate limiting reduce stale sessions and basic abuse.
- LAN play is intended for a trusted local network. No server, cloud account or telemetry upload is involved.

### Local data

Saved games, history, achievements, settings and logs live under `%LOCALAPPDATA%\Yamb` (or `YAMB_DATA_DIR` when set). Exported saved-game backups contain player names and scores and should be stored carefully. Local telemetry (`analytics.jsonl`, `domain-events.jsonl`) never leaves the machine.

### Dependencies and CI

- Central package management pins NuGet versions in `Directory.Packages.props`; `Microsoft.Extensions.*` is at 11.0.1 and NuGet audit warnings are build errors.
- CI runs `tools/check-vulnerable-packages.ps1` over the full transitive graph and `dotnet format --verify-no-changes`.
- GitHub Actions are pinned to full commit SHAs. CI uses `contents: read`; the release job elevates permissions only for publishing, SBOM generation, SHA-256 release notes and build provenance attestations.
- CodeQL scans C# on pushes and pull requests; Dependabot keeps packages and GitHub Actions updated.

## Known integration notes (1.3.0 development branch)

The 1.3.0 branch is being integrated from upstream 1.2.6 in slices. The LAN hardening additions from the reference branch (PIN lockout, bounded handshake slots, stable error codes, protocol v4 rematch/preview fields) are planned as the next slice and are not yet part of this tree; TLS v3 with certificate pinning and verification code is the current LAN baseline.
