# Removes Print2Pic (the printer queue is deleted automatically with it).
# Note: a queue can linger in PendingDeletion until the spooler finishes its
# async delete; restarting the Print Spooler service (as admin) clears it.
$ErrorActionPreference = 'Stop'
Get-AppxPackage -Name Print2Pic | ForEach-Object {
    Write-Host "==> removing $($_.Name) $($_.Version)"
    Remove-AppxPackage -Package $_.PackageFullName
}
Start-Sleep -Seconds 2
$leftover = Get-Printer | Where-Object { $_.Name -like '*Print2Pic*' }
if ($leftover) {
    $leftover | ForEach-Object {
        Write-Warning "printer queue '$($_.Name)' still present after removal"
        Write-Warning '  -> it is pending deletion; restart the Print Spooler service (admin) to clear it'
    }
} else {
    Write-Host '==> printer queues removed'
}
Write-Host '==> done'
