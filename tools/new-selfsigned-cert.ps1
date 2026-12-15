[CmdletBinding()]
param(
    [string]$Subject = 'CN=Yamb Self-Signed Code Signing',
    [int]$ValidYears = 3,
    [string]$CerPath = '',
    [string]$PfxPath = '',
    [string]$PfxPassword = '',
    [switch]$Trust,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CerPath)) {
    $CerPath = Join-Path $root 'artifacts\signing\YambSelfSigned.cer'
}

if ($ValidYears -lt 1 -or $ValidYears -gt 10) {
    throw 'ValidYears must be between 1 and 10.'
}

$existing = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -eq $Subject -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

$certificate = $null
if ($existing -and -not $Force) {
    $certificate = $existing
    Write-Host "Reusing existing self-signed code-signing certificate: $($certificate.Thumbprint)" -ForegroundColor Cyan
}
else {
    if ($existing -and $Force) {
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($existing.Thumbprint)" -Force
    }

    $params = @{
        Type               = 'CodeSigningCert'
        Subject            = $Subject
        KeyAlgorithm       = 'RSA'
        KeyLength          = 3072
        HashAlgorithm      = 'SHA256'
        KeyUsage           = 'DigitalSignature'
        NotAfter           = (Get-Date).AddYears($ValidYears)
        CertStoreLocation  = 'Cert:\CurrentUser\My'
    }
    try {
        $certificate = New-SelfSignedCertificate @params -KeyExportPolicy Exportable -ErrorAction Stop
    }
    catch {
        $certificate = New-SelfSignedCertificate @params -ErrorAction Stop
    }
    Write-Host "Created self-signed code-signing certificate: $($certificate.Thumbprint)" -ForegroundColor Green
}

$cerDirectory = Split-Path -Parent $CerPath
if (-not [string]::IsNullOrWhiteSpace($cerDirectory)) {
    New-Item -ItemType Directory -Path $cerDirectory -Force | Out-Null
}
[System.IO.File]::WriteAllBytes(
    $CerPath,
    $certificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
Write-Host "Public certificate: $CerPath"

if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
    if ([string]::IsNullOrWhiteSpace($PfxPassword)) {
        throw 'PfxPassword is required when PfxPath is specified.'
    }
    $pfxDirectory = Split-Path -Parent $PfxPath
    if (-not [string]::IsNullOrWhiteSpace($pfxDirectory)) {
        New-Item -ItemType Directory -Path $pfxDirectory -Force | Out-Null
    }
    [System.IO.File]::WriteAllBytes(
        $PfxPath,
        $certificate.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $PfxPassword))
    Write-Host "PFX exported: $PfxPath"
}

if ($Trust) {
    $publicBytes = [System.IO.File]::ReadAllBytes($CerPath)
    foreach ($storeName in @('Root', 'TrustedPublisher')) {
        $store = New-Object System.Security.Cryptography.X509Certificates.X509Store(
            $storeName,
            [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        try {
            $publicCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(,$publicBytes)
            $store.Add($publicCert)
        }
        finally {
            $store.Close()
        }
    }
    Write-Host 'Certificate added to CurrentUser Root and TrustedPublisher stores (this user only).' -ForegroundColor Yellow
}

Write-Host ''
Write-Host 'Thumbprint:' -ForegroundColor Cyan
Write-Host $certificate.Thumbprint
Write-Host ''
Write-Host 'Sign a local release build with:' -ForegroundColor Cyan
Write-Host "  `$env:YAMB_SIGNING_THUMBPRINT = '$($certificate.Thumbprint)'"
Write-Host '  pwsh -NoProfile -File tools/build-release.ps1'
Write-Host ''
Write-Host 'Note: a self-signed certificate is not trusted by Windows on other computers.' -ForegroundColor Yellow
Write-Host 'Users can choose to import the public .cer into Trusted Root / Trusted Publishers, but' -ForegroundColor Yellow
Write-Host 'SmartScreen may still warn until reputation is built. Use the public .cer only.' -ForegroundColor Yellow
