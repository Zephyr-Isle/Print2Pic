# Builds Print2Pic.msix: dotnet publish -> stage package layout -> makepri ->
# makeappx -> optional signing (if a Print2Pic.pfx exists in packaging/).
#
# Usage: powershell -ExecutionPolicy Bypass -File packaging\make-package.ps1 [-SkipPublish]
param(
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$sdkTools = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64'
$makeAppx = Join-Path $sdkTools 'makeappx.exe'
$makePri  = Join-Path $sdkTools 'makepri.exe'
$signTool = Join-Path $sdkTools 'signtool.exe'

foreach ($tool in @($makeAppx, $makePri, $signTool)) {
    if (-not (Test-Path $tool)) { throw "Windows SDK tool not found: $tool" }
}

$publishDir  = Join-Path $repoRoot 'src\Print2Pic.Main\bin\x64\Release\net8.0-windows10.0.26100.0\win-x64\publish'
$stageDir    = Join-Path $repoRoot 'build\pkg'
$appFolder   = Join-Path $stageDir 'Print2Pic.Main'
$outDir      = Join-Path $repoRoot 'build\out'
$msixPath    = Join-Path $outDir 'Print2Pic.msix'

if (-not $SkipPublish) {
    Write-Host '==> dotnet publish Print2Pic.Main (win-x64, framework-dependent, ReadyToRun)'
    # ReadyToRun pre-compiles the component IL: PSA task activation has a short
    # system timeout, so faster cold-start JIT directly improves reliability.
    dotnet publish (Join-Path $repoRoot 'src\Print2Pic.Main\Print2Pic.Main.csproj') `
        -c Release -r win-x64 --self-contained false -p:Platform=x64 `
        -p:PublishReadyToRun=true -p:PublishReadyToRunShowWarnings=true
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
}

if (-not (Test-Path $publishDir)) { throw "publish output missing: $publishDir" }

Write-Host '==> staging package layout'
if (Test-Path $stageDir) {
    # The staging folder stays locked for a few seconds after the package
    # registered from it is removed - retry before giving up with guidance.
    $cleaned = $false
    for ($i = 1; $i -le 5 -and -not $cleaned; $i++) {
        try {
            Remove-Item $stageDir -Recurse -Force -ErrorAction Stop
            $cleaned = $true
        } catch {
            Write-Host "    staging locked (attempt $i): waiting for handle release..."
            Start-Sleep -Seconds 3
        }
    }
    if (-not $cleaned) {
        throw "cannot clean staging dir '$stageDir' - it is locked by the installed package. Run packaging\remove.ps1 first, then re-run make-package.ps1."
    }
}
New-Item -ItemType Directory -Path $appFolder -Force | Out-Null
Copy-Item "$publishDir\*" $appFolder -Recurse -Force

# The CsWinRT-generated winmd stays in the component project's output; the
# package needs it next to the app files so Add-AppxPackage can validate the
# declared activatable classes.
$tasksBin = Join-Path $repoRoot 'src\Print2Pic.Tasks\bin\x64\Release\net8.0-windows10.0.26100.0'
$tasksWinmd = Join-Path $tasksBin 'Print2Pic.Tasks.winmd'
if (-not (Test-Path (Join-Path $appFolder 'Print2Pic.Tasks.winmd')) -and (Test-Path $tasksWinmd)) {
    Copy-Item $tasksWinmd $appFolder -Force
}

# CRITICAL: WinRT.Host.dll bootstraps .NET through hostfxr, which requires
# WinRT.Host.runtimeconfig.json next to the host DLL. Without it every task
# activation fails (DllGetActivationFactory -> 0x80008093), the print system
# silently falls back to the built-in PDF file-printer pipeline, and the
# workflow task never runs. The file is generated into the component project's
# build output but is NOT copied by a framework-dependent publish.
$hostRuntimeConfig = Join-Path $tasksBin 'WinRT.Host.runtimeconfig.json'
if (Test-Path $hostRuntimeConfig) {
    Copy-Item $hostRuntimeConfig $appFolder -Force
}

# Copy the CONTENTS of Assets (not the folder itself - Copy-Item into an
# existing destination nests it, which once left Assets\Assets\ in the package
# and made the DEH silently skip printer creation because the declared
# PdcFile did not exist).
New-Item -ItemType Directory -Path (Join-Path $stageDir 'Assets') -Force | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'Assets\*') (Join-Path $stageDir 'Assets') -Recurse -Force

# Multi-language strings: every strings\<lang>\resources.resw is indexed into
# a single merged resources.pri (the createconfig's Language
# auto-resource-package is stripped below, so makepri does NOT emit split
# resources.language-*.pri packages - queue creation was unreliable with
# split PRIs on the validation machine). The DEH resolves ms-resource:PrinterName
# against the user's UI language (e.g. zh-CN users get "Print2Pic 图片打印机").
Get-ChildItem (Join-Path $PSScriptRoot 'strings') -Directory | ForEach-Object {
    $langDir = Join-Path $stageDir ('strings\' + $_.Name)
    New-Item -ItemType Directory -Path $langDir -Force | Out-Null
    Copy-Item (Join-Path $_.FullName 'resources.resw') $langDir -Force
}
Copy-Item (Join-Path $PSScriptRoot 'AppxManifest.xml') $stageDir -Force

# Guard: the PDC must be well-formed XML. A syntax error here once caused
# the DEH to silently skip printer creation (no error surfaced anywhere).
$pdcPath = Join-Path $stageDir 'Assets\Config\Print2Pic.pdc'
if (-not (Test-Path $pdcPath)) { throw "PDC missing from staging: $pdcPath" }
[xml](Get-Content $pdcPath -Raw) | Out-Null

# Sanity checks for the CsWinRT hosting layout: the manifest points the
# in-process server at Print2Pic.Main\WinRT.Host.dll, so those files must be
# next to the app exe together with the component winmd/dll.
foreach ($required in @('WinRT.Host.dll', 'WinRT.Host.Shim.dll', 'WinRT.Host.runtimeconfig.json', 'Print2Pic.Tasks.dll', 'Print2Pic.Tasks.winmd')) {
    if (-not (Test-Path (Join-Path $appFolder $required))) {
        throw "missing $required in $appFolder - check the CsWinRT build output"
    }
}

Write-Host '==> makepri (ms-resource:PrinterName for the printer display name)'
$priConfig = Join-Path $stageDir 'priconfig.xml'
& $makePri createconfig /cf $priConfig /dq en-US /pv 10.0.0 /o | Out-Null
# Merge all languages into the single resources.pri (no split language packs).
$priXml = Get-Content $priConfig -Raw
$priXml = $priXml -replace '\s*<autoResourcePackage qualifier="Language"/>', ''
Set-Content $priConfig -Value $priXml -Encoding UTF8
& $makePri new /pr $stageDir /cf $priConfig /of (Join-Path $stageDir 'resources.pri') /in Print2Pic /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri failed' }
Remove-Item $priConfig -Force
if (Get-ChildItem $stageDir -Filter 'resources.language-*.pri' -ErrorAction SilentlyContinue) {
    throw 'split language PRI was generated; the Language autoResourcePackage strip failed'
}

# Guard: the staged PRI must be present and non-trivial; ms-resource
# resolution failures otherwise silently skip queue creation.
$priFile = Get-Item (Join-Path $stageDir 'resources.pri') -ErrorAction SilentlyContinue
if (-not $priFile -or $priFile.Length -lt 1KB) { throw 'resources.pri missing or suspiciously small after makepri' }

Write-Host '==> makeappx pack'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
& $makeAppx pack /d $stageDir /p $msixPath /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }

$pfxPath = Join-Path $PSScriptRoot 'Print2Pic.pfx'
if (Test-Path $pfxPath) {
    Write-Host '==> signtool sign'
    & $signTool sign /fd SHA256 /a /f $pfxPath /p print2pic $msixPath | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'signtool failed' }
} else {
    Write-Warning 'packaging\Print2Pic.pfx not found - package left UNSIGNED. Run make-cert.ps1 first for install by path.'
}

Write-Host "==> package ready: $msixPath"
Write-Host "==> staged package folder (for Add-AppxPackage -Register): $stageDir"
