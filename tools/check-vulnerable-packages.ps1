[CmdletBinding()]
param(
    [string]$Dotnet = '',
    [string]$Solution = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($Dotnet)) {
    if ($env:DOTNET_ROOT) {
        $candidate = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
        $Dotnet = if (Test-Path -LiteralPath $candidate) { $candidate } else { 'dotnet' }
    }
    else { $Dotnet = 'dotnet' }
}

if ([string]::IsNullOrWhiteSpace($Solution)) {
    $Solution = Join-Path $root 'YambGame.sln'
}

Write-Host '== NuGet vulnerability audit ==' -ForegroundColor Cyan
& $Dotnet restore $Solution --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet restore failed.'
}

$raw = & $Dotnet list $Solution package --vulnerable --include-transitive --format json --no-restore 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    Write-Host $raw
    throw 'dotnet list package failed.'
}

$report = $raw | ConvertFrom-Json
$vulnerabilities = foreach ($project in $report.projects) {
    $projectName = Split-Path -Leaf ([string]$project.path)
    foreach ($framework in @($project.frameworks)) {
        if ($null -eq $framework) { continue }
        foreach ($kind in @('topLevelPackages', 'transitivePackages')) {
            $packages = $framework.$kind
            if ($null -eq $packages) { continue }
            foreach ($package in @($packages)) {
                foreach ($advisory in @($package.vulnerabilities)) {
                    if ($null -eq $advisory) { continue }
                    [pscustomobject]@{
                        Project   = $projectName
                        Framework = $framework.framework
                        Package   = $package.id
                        Resolved  = $package.resolvedVersion
                        Severity  = $advisory.severity
                        Advisory  = $advisory.advisoryurl
                    }
                }
            }
        }
    }
}

if ($vulnerabilities) {
    $vulnerabilities | Format-Table -AutoSize | Out-String | Write-Host
    throw "Found $($vulnerabilities.Count) vulnerable NuGet package advisory entries."
}

Write-Host 'No vulnerable NuGet packages found.' -ForegroundColor Green
