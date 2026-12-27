[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,

    [string]$Date = (Get-Date -Format 'yyyy-MM-dd'),

    [string]$ChangelogEntry = '',

    [switch]$SkipChangelog,

    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

if ($Date -notmatch '^\d{4}-\d{2}-\d{2}$') {
    throw "-Date mora biti u formatu yyyy-MM-dd."
}

$root = Split-Path -Parent $PSScriptRoot

$paths = [ordered]@{
    WpfProject   = Join-Path $root 'src\Yamb.Presentation.Wpf\Yamb.Presentation.Wpf.csproj'
    SetupProject = Join-Path $root 'tools\installer\YambSetup\YambSetup.csproj'
    Manifest     = Join-Path $root 'src\Yamb.Presentation.Wpf\app.manifest'
    BuildInfo    = Join-Path $root 'src\Yamb.Presentation.Wpf\BuildInfo.cs'
    WpfTests     = Join-Path $root 'tests\Yamb.Presentation.Wpf.Tests\WpfHelpersTests.cs'
    E2E          = Join-Path $root 'tools\wpf-e2e-test.ps1'
    BuildScript  = Join-Path $root 'tools\build-release.ps1'
    Readme       = Join-Path $root 'README.md'
    ReleaseDocs  = Join-Path $root 'docs\RELEASE.md'
    Changelog    = Join-Path $root 'CHANGELOG.md'
}

foreach ($path in $paths.Values) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Nedostaje fajl: $path"
    }
}

$wpfText = Get-Content -LiteralPath $paths.WpfProject -Raw -Encoding UTF8
if ($wpfText -notmatch '<Version>([^<]+)</Version>') {
    throw 'Ne mogu da pročitam trenutnu verziju iz WPF projekta.'
}

$currentVersion = $Matches[1]
if ([version]$Version -le [version]$currentVersion) {
    throw "Nova verzija $Version mora biti veća od trenutne $currentVersion."
}

$escapedVersion = [regex]::Escape($Version)
$changes = [System.Collections.Generic.List[string]]::new()

function Write-TextPreservingBom {
    param(
        [string]$Path,
        [string]$Text
    )

    $bytes = [IO.File]::ReadAllBytes($Path)
    $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    [IO.File]::WriteAllText($Path, $Text, [Text.UTF8Encoding]::new($hasBom))
}

function Set-VersionText {
    param(
        [string]$Path,
        [string]$Label,
        [System.Collections.IDictionary]$Replacements
    )

    $text = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    $updated = $text

    foreach ($pattern in $Replacements.Keys) {
        $replacement = [string]$Replacements[$pattern]
        $found = [regex]::Matches($updated, [string]$pattern)
        if ($found.Count -ne 1) {
            throw "$Label`: očekivano je tačno jedno poklapanje za '$pattern', pronađeno $($found.Count)."
        }

        $updated = [regex]::Replace(
            $updated,
            [string]$pattern,
            [System.Text.RegularExpressions.MatchEvaluator] { param($match) $replacement })
    }

    if ($updated -eq $text) {
        return
    }

    if (-not $DryRun) {
        Write-TextPreservingBom -Path $Path -Text $updated
    }

    $changes.Add($Label)
}

Set-VersionText $paths.WpfProject 'WPF projekat' ([ordered]@{
    '<Version>[^<]+</Version>'                     = "<Version>$Version</Version>"
    '<AssemblyVersion>[^<]+</AssemblyVersion>'     = "<AssemblyVersion>$Version.0</AssemblyVersion>"
    '<FileVersion>[^<]+</FileVersion>'             = "<FileVersion>$Version.1</FileVersion>"
    '<InformationalVersion>[^<]+</InformationalVersion>' = "<InformationalVersion>$Version</InformationalVersion>"
})

Set-VersionText $paths.SetupProject 'Installer projekat' ([ordered]@{
    '<Version>[^<]+</Version>'                     = "<Version>$Version</Version>"
    '<AssemblyVersion>[^<]+</AssemblyVersion>'     = "<AssemblyVersion>$Version.0</AssemblyVersion>"
    '<FileVersion>[^<]+</FileVersion>'             = "<FileVersion>$Version.1</FileVersion>"
    '<InformationalVersion>[^<]+</InformationalVersion>' = "<InformationalVersion>$Version</InformationalVersion>"
})

Set-VersionText $paths.Manifest 'app.manifest' ([ordered]@{
    '<assemblyIdentity\s+version="[^"]+"'          = "<assemblyIdentity version=`"$Version.0`""
})

Set-VersionText $paths.BuildInfo 'BuildInfo fallback' ([ordered]@{
    '\?\?\s*"[^"]+"'                              = "?? `"$Version`""
})

Set-VersionText $paths.WpfTests 'WPF testovi' ([ordered]@{
    '(BuildInfo\.Version\.Should\(\)\.Be\(")[^"]+(")'          = "BuildInfo.Version.Should().Be(`"$Version`""
    '(BuildInfo\.Display\.Should\(\)\.StartWith\("Release )[^"]+(")' = "BuildInfo.Display.Should().StartWith(`"Release $Version`""
})

Set-VersionText $paths.E2E 'E2E skripta' ([ordered]@{
    'Release\s+\d+\\\.\d+\\\.\d+'                  = "Release $escapedVersion"
})

Set-VersionText $paths.BuildScript 'build-release.ps1' ([ordered]@{
    '\[string\]\$Version\s*=\s*''[^'']+'''         = "[string]`$Version = '$Version'"
})

Set-VersionText $paths.Readme 'README' ([ordered]@{
    '\s-Version\s+\d+\.\d+\.\d+'                    = " -Version $Version"
    '`\d+\.\d+\.\d+` for this release'              = "``$Version`` for this release"
    'such as `v\d+\.\d+\.\d+`'                      = "such as ``v$Version``"
})

Set-VersionText $paths.ReleaseDocs 'docs/RELEASE.md' ([ordered]@{
    'git tag v\d+\.\d+\.\d+'                        = "git tag v$Version"
    'git push origin v\d+\.\d+\.\d+'                = "git push origin v$Version"
})

if (-not $SkipChangelog) {
    $changelog = Get-Content -LiteralPath $paths.Changelog -Raw -Encoding UTF8
    if ($changelog -match "(?m)^## \[$([regex]::Escape($Version))\]") {
        Write-Host "CHANGELOG.md već ima sekciju za $Version."
    }
    else {
        $newline = if ($changelog.Contains("`r`n")) { "`r`n" } else { "`n" }
        $entry = if ([string]::IsNullOrWhiteSpace($ChangelogEntry)) {
            '- _Dopuni spisak izmena pre objave._'
        }
        else {
            "- $ChangelogEntry"
        }

        $block = "## [$Version] - $Date$newline$entry$newline"
        $pattern = '(?m)^## \[Unreleased\][^\r\n]*(?:\r?\n)'
        if ($changelog -notmatch $pattern) {
            throw 'CHANGELOG.md nema "## [Unreleased]" naslov.'
        }

        $updated = [regex]::new($pattern).Replace(
            $changelog,
            [System.Text.RegularExpressions.MatchEvaluator] { param($match) $match.Value + $newline + $block },
            1)

        if (-not $DryRun) {
            Write-TextPreservingBom -Path $paths.Changelog -Text $updated
        }

        $changes.Add('CHANGELOG.md')

        if ([string]::IsNullOrWhiteSpace($ChangelogEntry)) {
            Write-Warning 'CHANGELOG sekcija je dodata sa placeholder tekstom — dopuni je pre objave.'
        }
    }
}

$existingTag = @(git -C $root tag --list "v$Version" 2>$null)
if ($existingTag.Count -gt 0) {
    Write-Warning "Tag v$Version već postoji. Koristi drugu verziju ili obriši postojeći tag."
}

$mode = if ($DryRun) { ' (DRY RUN)' } else { '' }
Write-Host ''
Write-Host "Verzija: $currentVersion -> $Version$mode" -ForegroundColor Cyan
if ($changes.Count -eq 0) {
    Write-Host 'Nema izmena.'
}
else {
    $changes | ForEach-Object { Write-Host "  - $_" }
}

Write-Host ''
Write-Host 'Sledeći koraci:'
Write-Host '  1. Dopuni CHANGELOG.md ako je potrebno.'
Write-Host '  2. dotnet test YambGame.sln -c Release'
Write-Host '  3. pwsh -NoProfile -File tools/wpf-e2e-test.ps1'
Write-Host "  4. git add -A; git commit -m `"Release $Version`""
Write-Host "  5. git tag v$Version; git push origin main --follow-tags"
