#Requires -Version 5.1
param(
  [string]$InstallDir = "$env:LOCALAPPDATA\Scanner",
  [string]$TaskName = "ScannerAgent"
)

$ErrorActionPreference = "Stop"

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Remove-ItemProperty -Path $runKey -Name $TaskName -ErrorAction SilentlyContinue

Get-CimInstance Win32_Process -Filter "Name='Scanner.exe'" -ErrorAction SilentlyContinue |
  Where-Object { $_.ExecutablePath -and $_.ExecutablePath -like "$InstallDir*" } |
  ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

if (Test-Path $InstallDir) {
  Start-Sleep -Seconds 1
  Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "Scanner removido (tarefa, Run e pasta de instalação)."
