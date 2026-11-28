# End-to-end test: spool a two-page document to the Print2Pic queue and drive
# the system "Save Print Output As" dialog via UI Automation.
#
# Usage: powershell -ExecutionPolicy Bypass -File packaging\e2e-print.ps1 [SavePath]
param(
    [string]$SavePath = 'D:\zephyrisle\Desktop\Print2Pic\build\out\e2e-test.png'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$printerName = 'Print2Pic'
if (-not (Get-Printer | Where-Object Name -eq $printerName)) { throw "printer '$printerName' not installed" }

# Remove leftovers from a previous run.
$firstPage  = $SavePath
$secondPage = [IO.Path]::Combine([IO.Path]::GetDirectoryName($SavePath), [IO.Path]::GetFileNameWithoutExtension($SavePath) + '-2' + [IO.Path]::GetExtension($SavePath))
Remove-Item $firstPage, $secondPage -ErrorAction SilentlyContinue
$log = Join-Path $env:TEMP 'Print2Pic\print2pic.log'
if (Test-Path $log) { Clear-Content $log }

# Print in the background: the spooler blocks on the Save dialog.
$printJob = Start-Job -ScriptBlock {
    param($printer)
    Add-Type -AssemblyName System.Drawing
    $doc = New-Object System.Drawing.Printing.PrintDocument
    $doc.PrinterSettings.PrinterName = $printer
    $pageCount = 0
    $doc.add_PrintPage({
        param($sender, $e)
        $script:pageCount++
        $font = New-Object System.Drawing.Font('Arial', 28)
        $e.Graphics.DrawString("Print2Pic E2E page $($script:pageCount)", $font, [System.Drawing.Brushes]::Black, 60, 80)
        $e.Graphics.DrawRectangle([System.Drawing.Pens]::Blue, 40, 40, 500, 320)
        $e.HasMorePages = ($script:pageCount -lt 2)
    })
    $doc.Print()
} -ArgumentList $printerName

try {
    Write-Host '==> waiting for the Save Print Output As dialog...'
    $deadline = (Get-Date).AddSeconds(40)
    $dialog = $null
    while (-not $dialog -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        $root = [Windows.Automation.AutomationElement]::RootElement
        $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Save Print Output As')
        $dialog = $root.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
        if (-not $dialog) {
            # zh-CN UI title
            $condZh = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, '保存打印输出为')
            $dialog = $root.FindFirst([Windows.Automation.TreeScope]::Children, $condZh)
        }
    }
    if (-not $dialog) { throw 'Save dialog did not appear within 40s' }
    Write-Host '==> dialog found'

    $editCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Edit)
    $edit = $dialog.FindFirst([Windows.Automation.TreeScope]::Descendants, $editCond)
    if (-not $edit) { throw 'filename edit control not found' }
    ($edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)).SetValue($SavePath)
    Write-Host "==> filename set: $SavePath"

    $buttonCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $saveButton = $dialog.FindAll([Windows.Automation.TreeScope]::Descendants, $buttonCond) |
        Where-Object { $_.Current.Name -match '保存|Save' } | Select-Object -First 1
    if (-not $saveButton) { throw 'save button not found' }
    ($saveButton.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)).Invoke()
    Write-Host '==> save clicked'

    $fileDeadline = (Get-Date).AddSeconds(90)
    while ((Get-Date) -lt $fileDeadline) {
        if ((Test-Path $firstPage) -and (Test-Path $secondPage)) { break }
        Start-Sleep -Milliseconds 800
    }

    if (Test-Path $firstPage) {
        Write-Host "==> page 1 saved: $firstPage ($((Get-Item $firstPage).Length) bytes)"
    } else {
        Write-Warning 'page 1 file NOT created'
    }
    if (Test-Path $secondPage) {
        Write-Host "==> page 2 saved: $secondPage ($((Get-Item $secondPage).Length) bytes)"
    } else {
        Write-Warning 'page 2 file NOT created'
    }
} finally {
    if ($printJob.State -eq 'Running') {
        Write-Host '==> waiting for the print job to finish...'
        Wait-Job $printJob -Timeout 30 | Out-Null
        if ($printJob.State -eq 'Running') { Stop-Job $printJob }
    }
    $jobOutput = Receive-Job $printJob -ErrorAction SilentlyContinue
    if ($jobOutput) { Write-Host "==> print job output: $jobOutput" }
    Remove-Job $printJob -Force -ErrorAction SilentlyContinue
}

if (Test-Path $log) {
    Write-Host '==> Print2Pic background task log:'
    Get-Content $log | ForEach-Object { Write-Host "    $_" }
}
