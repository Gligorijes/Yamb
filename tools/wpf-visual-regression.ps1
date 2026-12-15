[CmdletBinding()]
param(
    [double]$TolerancePercent = 5.0,
    [string]$BaselineDir = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($BaselineDir)) {
    $BaselineDir = Join-Path $repoRoot 'docs\screenshots'
}
if (-not (Test-Path -LiteralPath $BaselineDir)) {
    throw "Baseline screenshot directory not found: $BaselineDir"
}

$tempDir = Join-Path $env:TEMP ("yamb-visual-regression-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$failed = 0
$checked = 0

function Compare-Png([string]$baselinePath, [string]$actualPath, [double]$tolerance) {
    $a = New-Object System.Drawing.Bitmap $baselinePath
    $b = New-Object System.Drawing.Bitmap $actualPath
    try {
        if ($a.Width -ne $b.Width -or $a.Height -ne $b.Height) {
            return [pscustomobject]@{
                ChangedPercent = 100.0
                Reason = "size mismatch $($a.Width)x$($a.Height) vs $($b.Width)x$($b.Height)"
            }
        }

        $step = 1
        if ($a.Width * $a.Height -gt 500000) { $step = 2 }
        $total = 0
        $changed = 0
        for ($y = 0; $y -lt $a.Height; $y += $step) {
            for ($x = 0; $x -lt $a.Width; $x += $step) {
                $ca = $a.GetPixel($x, $y)
                $cb = $b.GetPixel($x, $y)
                $delta = [Math]::Abs([int]$ca.R - [int]$cb.R) +
                         [Math]::Abs([int]$ca.G - [int]$cb.G) +
                         [Math]::Abs([int]$ca.B - [int]$cb.B)
                $total++
                if ($delta -gt 48) { $changed++ }
            }
        }

        $percent = if ($total -eq 0) { 0.0 } else { 100.0 * $changed / $total }
        return [pscustomobject]@{ ChangedPercent = $percent; Reason = '' }
    }
    finally {
        $a.Dispose()
        $b.Dispose()
    }
}

try {
    Write-Host '== Generating fresh screenshots ==' -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot 'wpf-screenshots.ps1') -OutputDir $tempDir
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'wpf-screenshots.ps1 failed.' }

    $baselines = Get-ChildItem -LiteralPath $BaselineDir -Filter '*.png' -File | Sort-Object Name
    if ($baselines.Count -eq 0) { throw "No baseline PNGs in $BaselineDir" }

    Write-Host '== Comparing against baseline ==' -ForegroundColor Cyan
    foreach ($baseline in $baselines) {
        $actual = Join-Path $tempDir $baseline.Name
        if (-not (Test-Path -LiteralPath $actual)) {
            Write-Host ("FAIL {0}: missing fresh screenshot" -f $baseline.Name) -ForegroundColor Red
            $failed++
            continue
        }

        $result = Compare-Png $baseline.FullName $actual $TolerancePercent
        $checked++
        $status = if ($result.ChangedPercent -le $TolerancePercent) { 'PASS' } else { 'FAIL' }
        $color = if ($status -eq 'PASS') { 'Green' } else { 'Red' }
        Write-Host ("{0} {1}: {2:N2}% pixels changed{3}" -f $status, $baseline.Name, $result.ChangedPercent,
            $(if ($result.Reason) { " ($($result.Reason))" } else { '' })) -ForegroundColor $color
        if ($status -eq 'FAIL') { $failed++ }
    }

    if ($failed -gt 0) {
        throw "$failed of $checked visual regression check(s) failed (tolerance $TolerancePercent%)."
    }
    Write-Host "Visual regression passed ($checked screenshots, tolerance $TolerancePercent%)." -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
