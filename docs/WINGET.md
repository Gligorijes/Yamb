# winget packaging

Yamb can be published to the [Windows Package Manager](https://learn.microsoft.com/windows/package-manager/)
community repository (`microsoft/winget-pkgs`). The installer is already prepared for unattended use:

- `YambSetup.exe --silent` installs into `%LOCALAPPDATA%\Programs\Yamb` without UI and without admin rights.
- `YambSetup.exe --install <dir>` installs into an explicit directory.
- `YambSetup.exe --uninstall --silent` removes the app without UI.
- The uninstall registry key exposes both `UninstallString` and `QuietUninstallString`.

## Generate manifests

Build the release first, then run:

```powershell
pwsh -NoProfile -File tools/new-winget-manifest.ps1 -Version 1.2.1
```

By default the script reads `artifacts/release/YambSetup.exe`, computes its SHA-256 and writes three
files under `packaging/winget/manifests/g/Gligorijes/Yamb/1.2.1/`:

- `Gligorijes.Yamb.yaml` — package version
- `Gligorijes.Yamb.installer.yaml` — URL, SHA-256 and silent switches
- `Gligorijes.Yamb.locale.en-US.yaml` — name, description, licence and links

Use `-InstallerPath` when the installer is somewhere else, and `-OutputRoot` to write the manifests
outside the repository.

## Validate and submit

1. Install [wingetcreate](https://github.com/microsoft/winget-create):
   `winget install Microsoft.WingetCreate`
2. Validate the generated folder:

   ```powershell
   winget validate --manifest packaging/winget/manifests/g/Gligorijes/Yamb/1.2.1
   ```

3. Submit a pull request:

   ```powershell
   wingetcreate submit packaging/winget/manifests/g/Gligorijes/Yamb/1.2.1
   ```

   `wingetcreate` forks `microsoft/winget-pkgs`, copies the manifests, runs validation and opens the
   PR. You can also copy the three files manually into a fork and open the PR from the GitHub UI.

The first submission needs a maintainer review. Later versions only need the new version folder and
a `PackageVersion` update; the package identifier stays `Gligorijes.Yamb`.

## Release checklist

- The `InstallerSha256` must match the asset actually uploaded to the GitHub release.
- Generate the manifests **after** the release workflow finishes, from the same `YambSetup.exe`.
- Keep the version in the manifest equal to the tag (`v1.2.1` -> `1.2.1`).
- If the installer switches change, update `tools/new-winget-manifest.ps1` and this document.

The manifests are intentionally not committed for every release; regenerate them per version so the
hash can never go stale.
