param(
    [int]$MinimumLineCoverage = 80,
    [string]$CoverageDirectory = 'coverage'
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$coveragePath = Join-Path $root $CoverageDirectory
if (-not (Test-Path $coveragePath)) {
    throw "Coverage directory not found: $coveragePath"
}

$reports = @(Get-ChildItem -Path $coveragePath -Filter 'coverage.cobertura.xml' -Recurse -File)
if ($reports.Count -eq 0) {
    throw "No Cobertura reports found under $coveragePath"
}

# One source line can appear in several reports. Count it as covered if any
# test project exercised it, and ignore generated/migration scaffolding.
# Front ends are intentionally outside the line gate: WPF is driven by the
# UI Automation E2E suite, and generated XAML code would swamp core coverage.
$hitsByLine = @{}
foreach ($report in $reports) {
    [xml]$xml = Get-Content -Path $report.FullName -Raw
    foreach ($class in @($xml.coverage.packages.package.classes.class)) {
        $file = [string]$class.filename
        if ([string]::IsNullOrWhiteSpace($file)) { continue }
        $normalized = $file.Replace('\', '/')
        if ($normalized -notmatch '(^|/)Yamb\.' -or
            $normalized -match '^Yamb\.Presentation(\.Wpf)?/' -or
            $normalized -match '(/obj/|AssemblyInfo\.cs$|\.Designer\.cs$|/Migrations/)') {
            continue
        }

        foreach ($line in @($class.lines.line)) {
            $key = "$normalized|$($line.number)"
            $hits = [int]$line.hits
            if (-not $hitsByLine.ContainsKey($key) -or $hits -gt $hitsByLine[$key]) {
                $hitsByLine[$key] = $hits
            }
        }
    }
}

if ($hitsByLine.Count -eq 0) {
    throw 'Coverage reports contain no production source lines.'
}

$covered = @($hitsByLine.Values | Where-Object { $_ -gt 0 }).Count
$total = $hitsByLine.Count
$rate = [math]::Round(100.0 * $covered / $total, 2)

Write-Host "Line coverage: $covered/$total ($rate%)"
if ($rate -lt $MinimumLineCoverage) {
    throw "Coverage gate failed: $rate% < $MinimumLineCoverage%"
}

Write-Host "Coverage gate passed (minimum $MinimumLineCoverage%)."
