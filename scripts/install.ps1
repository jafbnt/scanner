#Requires -Version 5.1
<#
.SYNOPSIS
  Publica o Scanner e configura auto-start no logon do Windows
  (equivalente prático ao Dynamic Web TWAIN Service, sem Session 0).
#>
param(
  [string]$InstallDir = "$env:LOCALAPPDATA\GedWebScanner",
  [string]$TaskName = "ScannerAgent",
  [int]$Port = 7227
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "Scanner.Agent\Scanner.Agent.csproj"

Write-Host "Publicando Ged Web Scanner (self-contained)..."
dotnet publish $project -c Release -r win-x64 --self-contained -o $InstallDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou." }

$exe = Join-Path $InstallDir "GedWebScanner.exe"
if (-not (Test-Path $exe)) { throw "GedWebScanner.exe não encontrado em $InstallDir" }

# Encerra instância anterior (se houver) antes de registrar/iniciar.
Get-CimInstance Win32_Process -Filter "Name='GedWebScanner.exe'" -ErrorAction SilentlyContinue |
  Where-Object { $_.ExecutablePath -and $_.ExecutablePath -like "$InstallDir*" } |
  ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue

$action = New-ScheduledTaskAction -Execute $exe -Argument "--autostart" -WorkingDirectory $InstallDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$settings = New-ScheduledTaskSettingsSet `
  -AllowStartIfOnBatteries `
  -DontStopIfGoingOnBatteries `
  -StartWhenAvailable `
  -RestartCount 3 `
  -RestartInterval (New-TimeSpan -Minutes 1) `
  -ExecutionTimeLimit ([TimeSpan]::Zero)
$principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Limited

Register-ScheduledTask `
  -TaskName $TaskName `
  -Action $action `
  -Trigger $trigger `
  -Settings $settings `
  -Principal $principal `
  -Description "Agente local Ged Web Scanner (http://127.0.0.1:$Port). Inicia no logon; precisa da sessão do usuário para TWAIN." `
  -Force | Out-Null

# Também no Run (fallback se a tarefa for desativada).
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Set-ItemProperty -Path $runKey -Name $TaskName -Value "`"$exe`" --autostart"

Start-ScheduledTask -TaskName $TaskName
Start-Sleep -Seconds 2

$ok = $false
try {
  $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/health" -UseBasicParsing -TimeoutSec 5
  $ok = $resp.StatusCode -eq 200
} catch { }

Write-Host ""
Write-Host "Instalado em: $InstallDir"
Write-Host "Auto-start: tarefa '$TaskName' + HKCU Run"
Write-Host "URL: http://127.0.0.1:$Port"
if ($ok) { Write-Host "Status: rodando" } else { Write-Host "Status: agendado (se não abriu, rode a tarefa no Agendador)" }
Write-Host ""
Write-Host "Obs.: não é serviço Session 0 (como o DynamicWebTWAIN) de propósito — TWAIN exige a sessão logada."
