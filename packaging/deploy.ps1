# Deploys Print2Pic:
# 1. If Windows Developer Mode is enabled, registers the staged package folder
#    directly (no signing/trust work needed, fastest for development).
# 2. Otherwise installs the signed .msix; the self-signed certificate is
#    imported into the current user's TrustedPeople store first, falling back
#    to an elevated LocalMachine import when required.
#
# Usage: powershell -ExecutionPolicy Bypass -File packaging\deploy.ps1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$stageDir = Join-Path $repoRoot 'build\pkg'
$msixPath = Join-Path $repoRoot 'build\out\Print2Pic.msix'
$cerPath  = Join-Path $PSScriptRoot 'Print2Pic.cer'

if (-not (Test-Path $stageDir)) { throw "package not built yet - run make-package.ps1 first ($stageDir missing)" }

function Test-DeveloperMode {
    $key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
    try {
        $value = Get-ItemProperty -Path $key -Name AllowDevelopmentWithoutDevLicense -ErrorAction Stop
        return [int]$value.AllowDevelopmentWithoutDevLicense -eq 1
    } catch { return $false }
}

if (Test-DeveloperMode) {
    Write-Host '==> Developer Mode enabled: registering staged package folder'
    Add-AppxPackage -Register (Join-Path $stageDir 'AppxManifest.xml') -ForceApplicationShutdown -ForceUpdateFromAnyVersion
} else {
    Write-Host '==> Developer Mode disabled: installing signed .msix'
    if (-not (Test-Path $msixPath)) { throw "signed package missing: $msixPath" }
    if (-not (Test-Path $cerPath)) { throw "certificate missing: run make-cert.ps1 first" }

    # Import the self-signed certificate so the signature chain validates.
    $imported = Get-ChildItem Cert:\CurrentUser\TrustedPeople |
        Where-Object { $_.Subject -eq 'CN=Print2PicDev' }
    if (-not $imported) {
        Write-Host '==> importing certificate into CurrentUser\TrustedPeople'
        Import-Certificate -FilePath $cerPath -CertStoreLocation Cert:\CurrentUser\TrustedPeople | Out-Null
    }

    try {
        Add-AppxPackage -Path $msixPath
    } catch {
        Write-Warning "Add-AppxPackage failed: $_"
        Write-Warning 'Attempting an elevated certificate import into LocalMachine\TrustedPeople (a UAC prompt may appear).'
        Start-Process powershell -Verb RunAs -Wait -ArgumentList @(
            '-NoProfile', '-Command',
            "Import-Certificate -FilePath '$cerPath' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
        )
        Add-AppxPackage -Path $msixPath
    }
}

Write-Host '==> installed. Verifying the printer queue:'
Get-Printer | Where-Object { $_.Name -like '*Print2Pic*' } | Format-Table Name, PrinterStatus, Type -AutoSize
