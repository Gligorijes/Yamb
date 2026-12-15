param(
    [string]$Dotnet = '',
    [string]$Version = '1.2.4',
    [int]$BuildNumber = 1,
    [string]$Runtime = 'win-x64',
    [string]$SigningPfx = $env:YAMB_SIGNING_PFX,
    [string]$SigningPassword = $env:YAMB_SIGNING_PASSWORD,
    [string]$SigningThumbprint = $env:YAMB_SIGNING_THUMBPRINT,
    [string]$TimestampUrl = $(if ($env:YAMB_TIMESTAMP_URL) { $env:YAMB_TIMESTAMP_URL } else { 'http://timestamp.digicert.com' }),
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Dotnet)) {
    if ($env:DOTNET_ROOT) {
        $candidate = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
        $Dotnet = if (Test-Path -LiteralPath $candidate) { $candidate } else { 'dotnet' }
    }
    else { $Dotnet = 'dotnet' }
}

$root = Split-Path -Parent $PSScriptRoot
$gameProject = Join-Path $root 'src\Yamb.Presentation.Wpf\Yamb.Presentation.Wpf.csproj'
$setupProject = Join-Path $root 'tools\installer\YambSetup\YambSetup.csproj'
$payloadDir = Join-Path $root 'tools\installer\YambSetup\Payload'
$artifactDir = Join-Path $root 'artifacts\release'

if ($Version -match '^\d+\.\d+\.\d+$') {
    if ($BuildNumber -lt 0 -or $BuildNumber -gt 65535) {
        throw 'BuildNumber must be between 0 and 65535.'
    }
    $fileVersion = "$Version.$BuildNumber"
}
else { $fileVersion = $Version }

$common = @(
    '-c', 'Release',
    '-r', $Runtime,
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:PublishTrimmed=false',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-p:IncludeSourceRevisionInInformationalVersion=false',
    "-p:Version=$Version",
    "-p:AssemblyVersion=$Version.0",
    "-p:FileVersion=$fileVersion",
    "-p:InformationalVersion=$Version"
)

function Resolve-SignTool {
    if ($env:SIGNTOOL_PATH -and (Test-Path $env:SIGNTOOL_PATH)) { return $env:SIGNTOOL_PATH }

    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $kits = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin",
        "$env:ProgramFiles\Windows Kits\10\bin"
    ) | Where-Object { $_ -and (Test-Path $_) }

    foreach ($root in $kits) {
        $candidate = Get-ChildItem -Path $root -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($candidate) { return $candidate.FullName }
    }

    return $null
}

function Resolve-SigningCertificate([string]$Thumbprint) {
    $normalized = ($Thumbprint -replace '\s', '').ToUpperInvariant()
    $stores = @(
        [pscustomobject]@{ Name = 'CurrentUser\My'; Path = 'Cert:\CurrentUser\My'; Machine = $false },
        [pscustomobject]@{ Name = 'LocalMachine\My'; Path = 'Cert:\LocalMachine\My'; Machine = $true }
    )

    foreach ($store in $stores) {
        $certificate = Get-ChildItem $store.Path -CodeSigningCert -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $normalized } |
            Select-Object -First 1
        if ($certificate) {
            return [pscustomobject]@{
                Certificate = $certificate
                Store       = $store.Name
                Machine     = $store.Machine
            }
        }
    }

    return $null
}

function Invoke-CodeSign([string]$Path) {
    $hasPfx = -not [string]::IsNullOrWhiteSpace($SigningPfx)
    $hasThumbprint = -not [string]::IsNullOrWhiteSpace($SigningThumbprint)

    if (-not $hasPfx -and -not $hasThumbprint) {
        Write-Host "Code signing skipped (no certificate configured): $Path" -ForegroundColor Yellow
        return
    }
    if ($hasPfx -and $hasThumbprint) {
        throw 'Configure either YAMB_SIGNING_PFX or YAMB_SIGNING_THUMBPRINT, not both.'
    }

    $signTool = Resolve-SignTool

    if ($hasPfx) {
        if (-not $signTool) {
            throw 'signtool.exe was not found. Install the Windows SDK or set SIGNTOOL_PATH for PFX signing.'
        }
        if (-not (Test-Path -LiteralPath $SigningPfx)) {
            throw "Signing certificate not found: $SigningPfx"
        }
        $signArgs = @('sign', '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256',
            '/f', (Resolve-Path -LiteralPath $SigningPfx).Path)
        if (-not [string]::IsNullOrWhiteSpace($SigningPassword)) {
            $signArgs += @('/p', $SigningPassword)
        }
        $signArgs += $Path
        & $signTool @signArgs
        if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $Path" }
        $description = 'PFX'
    }
    else {
        $resolved = Resolve-SigningCertificate $SigningThumbprint
        if (-not $resolved) {
            throw "Code-signing certificate '$SigningThumbprint' was not found in CurrentUser\My or LocalMachine\My."
        }
        if (-not $resolved.Certificate.HasPrivateKey) {
            throw "Certificate '$($resolved.Certificate.Thumbprint)' has no private key available."
        }
        $now = Get-Date
        if ($resolved.Certificate.NotAfter -lt $now) {
            throw "Certificate expired on $($resolved.Certificate.NotAfter)."
        }
        if ($resolved.Certificate.NotBefore -gt $now) {
            throw "Certificate is not valid before $($resolved.Certificate.NotBefore)."
        }

        if ($signTool) {
            $signArgs = @('sign', '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256',
                '/sha1', $resolved.Certificate.Thumbprint)
            if ($resolved.Machine) { $signArgs += '/sm' }
            $signArgs += $Path
            & $signTool @signArgs
            if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $Path" }
            $description = "store $($resolved.Store)"
        }
        else {
            # Windows SDK / signtool may be absent on machines that only build locally.
            # PowerShell can sign directly from the certificate store instead.
            $signParams = @{
                FilePath      = $Path
                Certificate   = $resolved.Certificate
                HashAlgorithm = 'SHA256'
            }
            $usedTimestamp = $false
            if (-not [string]::IsNullOrWhiteSpace($TimestampUrl)) {
                $signParams['TimestampServer'] = $TimestampUrl
                $usedTimestamp = $true
            }

            try {
                $signResult = Set-AuthenticodeSignature @signParams -ErrorAction Stop
            }
            catch {
                if (-not $usedTimestamp) { throw }
                $signParams.Remove('TimestampServer')
                $signResult = Set-AuthenticodeSignature @signParams -ErrorAction Stop
            }

            if ($null -eq $signResult -or $signResult.Status -in @('NotSigned', 'HashMismatch')) {
                throw "Code signing failed for $Path ($($signResult.Status))."
            }
            if ($signResult.Status -ne 'Valid') {
                Write-Host "  note: signature status is $($signResult.Status) (expected for a self-signed certificate that is not in Trusted Root)." -ForegroundColor Yellow
            }
            $description = "store $($resolved.Store), PowerShell"
        }
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -in @('NotSigned', 'HashMismatch')) {
        throw "Code signing verification failed for $Path ($($signature.Status))."
    }

    Write-Host "Signed ($description): $Path [$($signature.Status)]" -ForegroundColor Green
}

if (-not $SkipTests) {
    Write-Host '== Build + tests ==' -ForegroundColor Cyan
    & $Dotnet test (Join-Path $root 'YambGame.sln') -c Release --logger 'console;verbosity=minimal'
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; release aborted.' }
}

Write-Host '== Publish standalone game exe ==' -ForegroundColor Cyan
if (Test-Path $payloadDir) { Remove-Item -Recurse -Force $payloadDir }
$null = New-Item -ItemType Directory -Path $payloadDir -Force
& $Dotnet publish $gameProject @common -o $payloadDir
if ($LASTEXITCODE -ne 0) { throw 'Game publish failed.' }

$publishedGame = Join-Path $payloadDir 'Yamb.Presentation.Wpf.exe'
if (-not (Test-Path $publishedGame)) { throw 'Published game exe not found.' }
$standaloneGame = Join-Path $payloadDir 'Yamb.exe'
Move-Item -LiteralPath $publishedGame -Destination $standaloneGame -Force
Invoke-CodeSign $standaloneGame

Write-Host '== Publish installer exe ==' -ForegroundColor Cyan
if (Test-Path $artifactDir) { Remove-Item -Recurse -Force $artifactDir }
$null = New-Item -ItemType Directory -Path $artifactDir -Force
& $Dotnet publish $setupProject @common -o $artifactDir
if ($LASTEXITCODE -ne 0) { throw 'Installer publish failed.' }

Copy-Item -LiteralPath $standaloneGame -Destination (Join-Path $artifactDir 'Yamb.exe') -Force
Invoke-CodeSign (Join-Path $artifactDir 'YambSetup.exe')

Write-Host ''
Write-Host '== Release artifacts ==' -ForegroundColor Green
Get-ChildItem $artifactDir | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    $size = [int64]$_.Length
    '{0,-20} {1,12:N0} bytes  SHA256={2}' -f $_.Name, $size, $hash
}
Write-Host ''
Write-Host ('Standalone: ' + (Join-Path $artifactDir 'Yamb.exe')) -ForegroundColor Green
Write-Host ('Installer:  ' + (Join-Path $artifactDir 'YambSetup.exe')) -ForegroundColor Green
