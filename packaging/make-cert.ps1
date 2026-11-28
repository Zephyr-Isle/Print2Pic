# Creates a self-signed code-signing certificate for local Print2Pic MSIX
# deployments and exports Print2Pic.pfx (password: print2pic) + Print2Pic.cer
# next to this script. Run once per machine.
$ErrorActionPreference = 'Stop'

$existing = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq 'CN=Print2PicDev' } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($null -eq $existing) {
    Write-Host '==> creating self-signed certificate CN=Print2PicDev'
    $existing = New-SelfSignedCertificate -Type CodeSigningCert `
        -Subject 'CN=Print2PicDev' `
        -KeyUsage DigitalSignature `
        -FriendlyName 'Print2Pic dev certificate' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotAfter (Get-Date).AddYears(5)
} else {
    Write-Host "==> reusing existing certificate $($existing.Subject) ($($existing.Thumbprint))"
}

$password = ConvertTo-SecureString -String 'print2pic' -Force -AsPlainText
Export-PfxCertificate -Cert $existing -FilePath (Join-Path $PSScriptRoot 'Print2Pic.pfx') -Password $password | Out-Null
Export-Certificate -Cert $existing -FilePath (Join-Path $PSScriptRoot 'Print2Pic.cer') | Out-Null
Write-Host "==> exported Print2Pic.pfx / Print2Pic.cer (thumbprint $($existing.Thumbprint))"
