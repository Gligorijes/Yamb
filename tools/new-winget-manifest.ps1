<#
.SYNOPSIS
    Generates winget manifests for a Yamb release.

.DESCRIPTION
    Reads the built YambSetup.exe, computes its SHA-256 and writes the three
    manifest files expected by microsoft/winget-pkgs. The manifests are written
    under packaging/winget/manifests/<first-letter>/<Publisher>/<Package>/<Version>
    and are ready for local validation and submission.

.EXAMPLE
    pwsh -NoProfile -File tools/new-winget-manifest.ps1 -Version 1.2.1

.EXAMPLE
    pwsh -NoProfile -File tools/new-winget-manifest.ps1 -Version 1.2.1 `
        -InstallerPath artifacts/release/YambSetup.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,

    [string]$InstallerPath = '',

    [string]$PackageIdentifier = 'Gligorijes.Yamb',

    [string]$Repository = 'Gligorijes/Yamb',

    [string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($InstallerPath)) {
    $InstallerPath = Join-Path $root 'artifacts\release\YambSetup.exe'
}
if (-not (Test-Path -LiteralPath $InstallerPath)) {
    throw "Installer not found: $InstallerPath. Run tools/build-release.ps1 first."
}

$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash

if ($PackageIdentifier -notmatch '^(?<publisher>[^.]+)\.(?<package>.+)$') {
    throw 'PackageIdentifier must look like Publisher.Package.'
}
$publisherId = $Matches.publisher
$packageId = $Matches.package

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $root 'packaging\winget\manifests'
}

$manifestDir = Join-Path $OutputRoot (Join-Path $publisherId[0].ToString().ToLowerInvariant() (Join-Path $publisherId (Join-Path $packageId $Version)))
New-Item -ItemType Directory -Path $manifestDir -Force | Out-Null

$manifestVersion = '1.6.0'
$installerUrl = "https://github.com/$Repository/releases/download/v$Version/YambSetup.exe"

$versionManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.$manifestVersion.schema.json
PackageIdentifier: $PackageIdentifier
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $manifestVersion
"@

$installerManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.$manifestVersion.schema.json
PackageIdentifier: $PackageIdentifier
PackageVersion: $Version
InstallerType: exe
Scope: user
UpgradeBehavior: install
InstallerSwitches:
  Silent: --silent
  SilentWithProgress: --silent
Installers:
  - Architecture: x64
    InstallerUrl: $installerUrl
    InstallerSha256: $hash
    InstallerType: exe
    Scope: user
    InstallerSwitches:
      Silent: --silent
      SilentWithProgress: --silent
ManifestType: installer
ManifestVersion: $manifestVersion
"@

$localeManifest = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.$manifestVersion.schema.json
PackageIdentifier: $PackageIdentifier
PackageVersion: $Version
PackageLocale: en-US
Publisher: Yamb
PublisherUrl: https://github.com/$Repository
PublisherSupportUrl: https://github.com/$Repository/issues
PackageName: Yamb
PackageUrl: https://github.com/$Repository
License: GPL-3.0-or-later
LicenseUrl: https://github.com/$Repository/blob/main/LICENSE
ShortDescription: A modern Windows implementation of the Balkan dice game Yamb.
Description: Yamb is a single-player, local 2-4 player and bot-enabled dice game for Windows, built with .NET and WPF. It includes saved games, 16 achievements, a tutorial, local statistics and history, a leaderboard with filters, eight themes including high contrast, optional LAN play over TLS, and Serbian, English and German interfaces.
Moniker: yamb
Tags:
  - game
  - dice
  - yamb
  - board-game
ReleaseNotesUrl: https://github.com/$Repository/releases/tag/v$Version
ManifestType: defaultLocale
ManifestVersion: $manifestVersion
"@

$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $manifestDir "$PackageIdentifier.yaml"), $versionManifest + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $manifestDir "$PackageIdentifier.installer.yaml"), $installerManifest + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $manifestDir "$PackageIdentifier.locale.en-US.yaml"), $localeManifest + "`n", $utf8)

Write-Host ''
Write-Host "winget manifests for $PackageIdentifier $Version" -ForegroundColor Cyan
Write-Host "  folder: $manifestDir"
Write-Host "  sha256: $hash"
Write-Host ''
Write-Host 'Next steps:'
Write-Host "  1. Validate: winget validate --manifest `"$manifestDir`""
Write-Host "  2. Submit:   wingetcreate submit `"$manifestDir`""
Write-Host '  3. Or open a PR in microsoft/winget-pkgs with these files.'
Write-Host '  See docs/WINGET.md for details.'