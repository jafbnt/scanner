#Requires -Version 5.1
<#
.SYNOPSIS
  Publica o Scanner e gera dist\GEDConnectorSetup.exe (Inno Setup).
#>
param(
  [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "Scanner.Agent\Scanner.Agent.csproj"
$appOut = Join-Path $root "dist\app"
$distOut = Join-Path $root "dist"
$iss = Join-Path $root "installer\Scanner.iss"

$iscc = @(
  "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
  "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
  throw "Inno Setup não encontrado. Instale com: winget install JRSoftware.InnoSetup"
}

Write-Host "Publicando app self-contained em dist\app ..."
if (Test-Path $appOut) { Remove-Item $appOut -Recurse -Force }
dotnet publish $project -c $Configuration -r win-x64 --self-contained -o $appOut
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou." }

if (-not (Test-Path (Join-Path $appOut "GedWebScanner.exe"))) {
  throw "GedWebScanner.exe não foi gerado em $appOut"
}

New-Item -ItemType Directory -Force -Path $distOut | Out-Null
Write-Host "Compilando instalador com Inno Setup..."
# Aspas no valor: caminhos com espaço (ex.: C:\Users\Celula Tech\...)
& $iscc "/DDistDir=""$appOut""" "/DOutDir=""$distOut""" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC falhou." }

$setup = Join-Path $distOut "GedWebScanner.exe"
if (-not (Test-Path $setup)) { throw "GedWebScanner.exe (instalador) não foi gerado." }

$sizeMb = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host ""
Write-Host "OK: $setup ($sizeMb MB)"
Write-Host "3 telas: Bem-vindo → Licença → Instalar. Atalho e auto-start já vêm ativos."
