# E2E v3: everything inside one PowerShell process.
# notepad -> File menu -> Print -> print dialog (select Print2Pic) -> Save
# dialog automation -> verify PNGs.
param(
    [string]$SavePath = 'D:\zephyrisle\Desktop\Print2Pic\build\out\e2e-test.png'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$printerName = 'Print2Pic'
$root = [Windows.Automation.AutomationElement]::RootElement

function Find-TopWindow([string]$name) {
    $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)
    $root.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
}
function Find-In([Windows.Automation.AutomationElement]$scope, [Windows.Automation.ControlType]$type) {
    $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, $type)
    $scope.FindAll([Windows.Automation.TreeScope]::Descendants, $cond)
}
function Invoke-Pattern($element) {
    foreach ($p in @([Windows.Automation.InvokePattern]::Pattern)) {
        try { if ($element.GetCurrentPattern($p)) { $element.GetCurrentPattern($p).Invoke(); return $true } } catch {}
    }
    try { $element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); return $true } catch {}
    return $false
}

$firstPage  = $SavePath
$secondPage = [IO.Path]::Combine([IO.Path]::GetDirectoryName($SavePath), [IO.Path]::GetFileNameWithoutExtension($SavePath) + '-2' + [IO.Path]::GetExtension($SavePath))
Remove-Item $firstPage, $secondPage -ErrorAction SilentlyContinue
$log = Join-Path $env:TEMP 'Print2Pic\print2pic.log'
if (Test-Path $log) { Clear-Content $log }

$testFile = Join-Path $env:TEMP 'print2pic-e2e.txt'
@('Print2Pic E2E test, page one.', 'Line two of page one.') | Set-Content -Path $testFile -Encoding Unicode
$notepadPath = Join-Path $env:SystemRoot 'System32\notepad.exe'
$proc = Start-Process -FilePath $notepadPath -ArgumentList ('"'+$testFile+'"') -PassThru
Start-Sleep -Seconds 3

# 1. notepad window
$npCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, 'Notepad')
$np = $root.FindFirst([Windows.Automation.TreeScope]::Children, $npCond)
if (-not $np) { throw 'notepad not found' }
Write-Host '==> notepad found'

# 2. File menu (classic-style menubar exposed by new notepad)
$fileMenu = $np.FindFirst([Windows.Automation.TreeScope]::Descendants,
    (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, '文件')))
if (-not $fileMenu) { $fileMenu = $np.FindFirst([Windows.Automation.TreeScope]::Descendants,
    (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'File'))) }
if (-not $fileMenu) { throw 'File menu not found' }
Write-Host '==> File menu found; opening'
[void](Invoke-Pattern $fileMenu)
Start-Sleep -Seconds 2

# 3. locate the Print item inside the flyout (popup window or descendant)
$printItem = $null
$deadline = (Get-Date).AddSeconds(10)
while (-not $printItem -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 400
    foreach ($w in $root.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
        $printItem = $w.FindFirst([Windows.Automation.TreeScope]::Descendants,
            (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, '打印')))
        if (-not $printItem) { $printItem = $w.FindFirst([Windows.Automation.TreeScope]::Descendants,
            (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Print'))) }
        if ($printItem) { break }
    }
}
if (-not $printItem) { throw 'Print menu item not found' }
Write-Host '==> Print item found; clicking'
[void](Invoke-Pattern $printItem)
Start-Sleep -Seconds 4

# 4. print dialog: select the Print2Pic printer and press 打印
$printDialog = $null
$deadline = (Get-Date).AddSeconds(25)
while (-not $printDialog -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    foreach ($w in $root.FindAll([Windows.Automation.TreeScope]::Children, [Windows.Automation.Condition]::TrueCondition)) {
        if ($w.Current.Name -match '^(打印|Print)$') { $printDialog = $w; break }
    }
}
if (-not $printDialog) { throw 'print dialog not found' }
Write-Host '==> print dialog found'

$printerItem = $printDialog.FindFirst([Windows.Automation.TreeScope]::Descendants,
    (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $printerName)))
if (-not $printerItem) { throw "printer '$printerName' not found in dialog" }
Write-Host '==> printer entry found'
try { $printerItem.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() } catch {
    try { $printerItem.GetCurrentPattern([Windows.Automation.LegacyIAccessiblePattern]::Pattern).DoDefaultAction() } catch { $printerItem.SetFocus() }
}
Start-Sleep -Seconds 1

$printButton = Find-In $printDialog ([Windows.Automation.ControlType]::Button) | Where-Object { $_.Current.Name -match '^(打印|Print)$' } | Select-Object -First 1
if (-not $printButton) { throw 'Print button not found' }
[void](Invoke-Pattern $printButton)
Write-Host '==> print pressed'

# 5. Save Print Output As dialog
$saveDialog = $null
$deadline = (Get-Date).AddSeconds(60)
while (-not $saveDialog -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    $saveDialog = Find-TopWindow '保存打印输出为'
    if (-not $saveDialog) { $saveDialog = Find-TopWindow 'Save Print Output As' }
}
if (-not $saveDialog) { throw 'save dialog did not appear' }
Write-Host '==> save dialog found'

$edit = Find-In $saveDialog ([Windows.Automation.ControlType]::Edit) | Select-Object -First 1
if (-not $edit) { throw 'filename edit not found' }
($edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)).SetValue($SavePath)
$saveButton = Find-In $saveDialog ([Windows.Automation.ControlType]::Button) | Where-Object { $_.Current.Name -match '保存|Save' } | Select-Object -First 1
if (-not $saveButton) { throw 'save button not found' }
[void](Invoke-Pattern $saveButton)
Write-Host '==> save pressed'

# 6. wait for output files
$fileDeadline = (Get-Date).AddSeconds(120)
while ((Get-Date) -lt $fileDeadline) {
    if (Test-Path $firstPage) { break }
    Start-Sleep -Milliseconds 800
}
if (Test-Path $firstPage)  { Write-Host "==> page 1 OK: $firstPage ($((Get-Item $firstPage).Length) bytes)" } else { Write-Warning 'page 1 NOT created' }
if (Test-Path $secondPage) { Write-Host "==> page 2 OK: $secondPage ($((Get-Item $secondPage).Length) bytes)" } else { Write-Host 'page 2 not created (single-page job?)' }

Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue

if (Test-Path $log) { Write-Host '==> task log:'; Get-Content $log | ForEach-Object { Write-Host "    $_" } } else { Write-Host 'task log absent - background task did not run' }
