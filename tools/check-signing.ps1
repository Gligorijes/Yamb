[CmdletBinding()]
param(
    [switch]$RequireValid
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$stores = @(
    [pscustomobject]@{ Name = 'CurrentUser\My'; Path = 'Cert:\CurrentUser\My' },
    [pscustomobject]@{ Name = 'LocalMachine\My'; Path = 'Cert:\LocalMachine\My' }
)

$certificates = foreach ($store in $stores) {
    Get-ChildItem $store.Path -CodeSigningCert -ErrorAction SilentlyContinue | ForEach-Object {
        [pscustomobject]@{
            Store         = $store.Name
            Subject       = $_.Subject
            Thumbprint    = $_.Thumbprint
            NotAfter      = $_.NotAfter
            HasPrivateKey = $_.HasPrivateKey
        }
    }
}

Write-Host '== Code-signing certificates =='
if ($certificates) {
    $certificates | Format-Table -AutoSize
}
else {
    Write-Host 'Nema code-signing sertifikata u CurrentUser\My ili LocalMachine\My.'
    Write-Host 'Za PFX build koristi YAMB_SIGNING_PFX i YAMB_SIGNING_PASSWORD.'
}

$artifacts = @(
    (Join-Path $root 'artifacts\release\YambSetup.exe'),
    (Join-Path $root 'artifacts\release\Yamb.exe')
) | Where-Object { Test-Path -LiteralPath $_ }

if (-not $artifacts) {
    Write-Host ''
    Write-Host 'Nema artifacts/release fajlova za proveru. Pokreni tools/build-release.ps1 prvo.'
    return
}

Write-Host ''
Write-Host '== Artifact signatures =='
$invalid = 0
foreach ($path in $artifacts) {
    $signature = Get-AuthenticodeSignature -LiteralPath $path
    $name = Split-Path -Path $path -Leaf
    Write-Host ("{0}: {1}" -f $name, $signature.Status)

    if ($signature.SignerCertificate) {
        Write-Host ("  potpisnik: {0}" -f $signature.SignerCertificate.Subject)
        Write-Host ("  ističe:    {0}" -f $signature.SignerCertificate.NotAfter)
        if ($signature.SignerCertificate.Subject -eq $signature.SignerCertificate.Issuer) {
            Write-Host '  napomena: self-signed sertifikat (drugi računari ga ne veruju bez importa .cer).'
        }
    }

    if ($signature.Status -ne 'Valid') {
        $invalid++
    }
}

if ($RequireValid -and $invalid -gt 0) {
    throw "$invalid artifact(s) nisu validno potpisani."
}
