#Requires -Version 5.1
<#
.SYNOPSIS
    Uninstall LumaPane for the current user.
.EXAMPLE
    irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1 | iex
.EXAMPLE
    $s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1; & ([scriptblock]::Create($s)) -Purge
#>
[CmdletBinding()]
param(
    [string]$InstallDir = '',
    [switch]$Purge
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $env:LOCALAPPDATA 'LumaPane\App'
}
$InstallDir = [IO.Path]::GetFullPath($InstallDir)
if ($InstallDir.Length -le 3) {
    throw 'Refusing to remove a drive root directory.'
}

$exePath = Join-Path $InstallDir 'LumaPane.exe'
if (Test-Path -LiteralPath $exePath) {
    Write-Host '[LumaPane] Stopping running instance...'
    try { & $exePath --exit | Out-Null } catch { }
    Start-Sleep -Milliseconds 1200
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path -LiteralPath $runKey) {
    $existing = Get-ItemProperty -Path $runKey -Name 'LumaPane' -ErrorAction SilentlyContinue
    if ($null -ne $existing) {
        Remove-ItemProperty -Path $runKey -Name 'LumaPane' -ErrorAction SilentlyContinue
        Write-Host '[LumaPane] Removed login auto-start entry.'
    }
}

$shortcutPath = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\LumaPane.lnk'
if (Test-Path -LiteralPath $shortcutPath) {
    Remove-Item -LiteralPath $shortcutPath -Force -ErrorAction SilentlyContinue
    Write-Host '[LumaPane] Removed Start Menu shortcut.'
}

if (Test-Path -LiteralPath $InstallDir) {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force
    Write-Host ("[LumaPane] Removed " + $InstallDir)
} else {
    Write-Host ("[LumaPane] Directory not found: " + $InstallDir)
}

if ($Purge) {
    $dataDir = Join-Path $env:LOCALAPPDATA 'LumaPane'
    if (Test-Path -LiteralPath $dataDir) {
        Get-ChildItem -LiteralPath $dataDir -Filter 'settings.json*' -File -ErrorAction SilentlyContinue |
            Remove-Item -Force -ErrorAction SilentlyContinue
        Write-Host '[LumaPane] Removed saved settings.'
    }
}

Write-Host '[LumaPane] Done. If you installed optional client plugins earlier, remove them inside LumaPane before uninstalling.'
