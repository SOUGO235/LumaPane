#Requires -Version 5.1
<#
.SYNOPSIS
    Download, verify (SHA-256), install, and launch LumaPane for the current user.
.EXAMPLE
    irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | iex
.EXAMPLE
    $s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1; & ([scriptblock]::Create($s)) -AutoStart
#>
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$InstallDir = '',
    [switch]$AutoStart,
    [switch]$NoLaunch
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $env:LOCALAPPDATA 'LumaPane\App'
}
$InstallDir = [IO.Path]::GetFullPath($InstallDir)
if ($InstallDir.Length -le 3) {
    throw 'Refusing to install into a drive root directory.'
}

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$headers = @{ 'User-Agent' = 'LumaPane-Installer' }
$apiUrl = 'https://api.github.com/repos/SOUGO235/LumaPane/releases?per_page=10'

Write-Host '[LumaPane] Fetching latest release metadata...'
$releases = Invoke-RestMethod -Uri $apiUrl -Headers $headers -UseBasicParsing
$target = $null
foreach ($rel in @($releases)) {
    if ($rel.draft) { continue }
    if ($Version -and $rel.tag_name -ne $Version -and $rel.tag_name -ne ("v" + $Version.TrimStart('v'))) {
        continue
    }
    $zipAsset = @($rel.assets) | Where-Object { $_.name -match '^LumaPane-.+-win-x64\.zip$' } | Select-Object -First 1
    if ($null -eq $zipAsset) { continue }
    $hashAsset = @($rel.assets) | Where-Object { $_.name -eq ($zipAsset.name + '.sha256') } | Select-Object -First 1
    if ($null -eq $hashAsset) { continue }
    $target = [pscustomobject]@{
        Tag  = [string]$rel.tag_name
        Zip  = $zipAsset
        Hash = $hashAsset
    }
    break
}
if ($null -eq $target) {
    if ($Version) { throw "Release '$Version' with win-x64 ZIP and SHA-256 checksum was not found." }
    throw 'No release with win-x64 ZIP and SHA-256 checksum was found.'
}

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('lumapane-install-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
try {
    $zipPath = Join-Path $tempDir $target.Zip.name
    $hashPath = Join-Path $tempDir $target.Hash.name

    Write-Host ("[LumaPane] Downloading " + $target.Tag + " (" + $target.Zip.name + ")...")
    Invoke-WebRequest -Uri $target.Zip.browser_download_url -Headers $headers -OutFile $zipPath -UseBasicParsing
    Invoke-WebRequest -Uri $target.Hash.browser_download_url -Headers $headers -OutFile $hashPath -UseBasicParsing

    $rawHashLine = (Get-Content -LiteralPath $hashPath -TotalCount 1 -Encoding UTF8).Trim()
    if ($rawHashLine -notmatch '^([0-9a-fA-F]{64})\b') {
        throw 'Invalid SHA-256 checksum file format.'
    }
    $expectedHash = $Matches[1].ToUpperInvariant()
    $actualHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zipPath).Hash.ToUpperInvariant()
    if ($actualHash -ne $expectedHash) {
        throw ("SHA-256 mismatch. Expected " + $expectedHash + ", got " + $actualHash + ".")
    }
    Write-Host '[LumaPane] SHA-256 verified.'

    $existingExe = Join-Path $InstallDir 'LumaPane.exe'
    if (Test-Path -LiteralPath $existingExe) {
        Write-Host '[LumaPane] Stopping existing instance...'
        try { & $existingExe --exit | Out-Null } catch { }
        Start-Sleep -Milliseconds 1200
    }

    if (Test-Path -LiteralPath $InstallDir) {
        Remove-Item -LiteralPath $InstallDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $InstallDir)

    $exePath = Join-Path $InstallDir 'LumaPane.exe'
    if (!(Test-Path -LiteralPath $exePath)) {
        throw 'LumaPane.exe was not found after extraction.'
    }

    $menuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    if (Test-Path -LiteralPath $menuDir) {
        $shortcutPath = Join-Path $menuDir 'LumaPane.lnk'
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut($shortcutPath)
        $link.TargetPath = $exePath
        $link.WorkingDirectory = $InstallDir
        $link.IconLocation = $exePath + ',0'
        $link.Description = 'LumaPane - Wallpaper Engine for Codex, Antigravity and Claude Code'
        $link.Save()
    }

    if ($AutoStart) {
        $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
        if (!(Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }
        Set-ItemProperty -Path $runKey -Name 'LumaPane' -Value ('"' + $exePath + '" --resident')
        Write-Host '[LumaPane] Auto-start enabled for the current user.'
    }

    Write-Host ("[LumaPane] Installed " + $target.Tag + " to " + $InstallDir)
    if (!$NoLaunch) {
        Start-Process -FilePath $exePath -WorkingDirectory $InstallDir
        Write-Host '[LumaPane] Launched! Click the LumaPane icon in the top-right corner of Codex, Antigravity, or Claude Desktop.'
    }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
