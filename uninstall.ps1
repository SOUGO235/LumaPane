#Requires -Version 5.1
<#
.SYNOPSIS
    Uninstall LumaPane for the current user.
.DESCRIPTION
    Exit the tray application first. Uninstall only an intact release.
    -Purge removes recognized settings and backup files for the default installation.
    Permission revocations and separately installed client plugins are preserved.
.EXAMPLE
    .\uninstall.ps1
.EXAMPLE
    .\uninstall.ps1 -Purge
#>
[CmdletBinding()]
param(
    [string]$InstallDir = '',
    [switch]$Purge
)
& {
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Keep this block identical in install.ps1 and uninstall.ps1. Both can run via irm | iex.
$guide = 'docs/' + (-join [char[]]@(0x4F7F,0x7528,0x6307,0x5357)) + '.md'
$files = @('LumaPane.exe','README.md','README.en.md','SECURITY.md','CHANGELOG.md',$guide,
    'docs/Guide.en.md','docs/Verification.md','licenses/GoogleSans/OFL.txt','licenses/GoogleSans/TRADEMARKS.md')
$folders = @('docs','licenses','licenses/GoogleSans')
$inventory = $files + 'SHA256SUMS'
$refuse = 'Not an intact LumaPane release. Keep this folder and use a new, dedicated installation path.'
$conflict = 'Refusing to change an unsafe, linked or modified path.'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$description = 'LumaPane - Wallpaper Engine for Codex, Antigravity and Claude Code'

function Get-LumaKind([string]$Path) {
    try { $a = [IO.File]::GetAttributes($Path) }
    catch [IO.FileNotFoundException] { return 0 }
    catch [IO.DirectoryNotFoundException] { return 0 }
    if ($a -band [IO.FileAttributes]::ReparsePoint) { throw $conflict }
    if ($a -band [IO.FileAttributes]::Directory) { return 2 }
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.LinkType -or ($a -band [IO.FileAttributes]::ReadOnly)) { throw $conflict }
    return 1
}

function Resolve-LumaDirectory([string]$Path) {
    # Validate every component from the drive down, before opening descendants.
    $full = $Path.Replace('/','\').TrimEnd('\')
    if ($full -notmatch '^[A-Za-z]:\\[^\\]' -or $full.Length -gt 246 -or
        [IO.DriveInfo]::new($full.Substring(0,3)).DriveType -notin 'Fixed','Removable','Ram') { throw $conflict }
    $dir = $full.Substring(0,3)
    foreach ($part in $full.Substring(3).Split('\')) {
        if (!$part -or $part -match '[<>:"|?*\x00-\x1f]|[ .]$|^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)') { throw $conflict }
        $dir = [IO.Path]::Combine($dir,$part)
        if ((Get-LumaKind $dir) -eq 1) { throw $conflict }
    }
    return $dir
}

function Get-LumaHash([string]$Path) {
    if ((Get-LumaKind $Path) -ne 1 -or [IO.FileInfo]::new($Path).Length -gt 16MB) { throw $conflict }
    # Never invoke the old binary. Refuse locked files before withdrawing any item.
    try { $stream = [IO.File]::Open($Path,'Open','ReadWrite','None') }
    catch { throw 'Exit LumaPane from the tray, then retry with the installation files unlocked.' }
    try { return (Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash.ToLowerInvariant() }
    finally { $stream.Dispose() }
}

function Confirm-LumaManifest($Hashes,[string]$Manifest) {
    # Never use a path read from a checksum file as a filesystem operand.
    $lines = foreach ($file in $files) { $Hashes[$file] + '  ' + $file }
    if (!$Manifest.Equals(($lines -join [char]10) + [char]10)) { throw $refuse }
}

function Read-LumaRelease([string]$Dir) {
    $Dir = Resolve-LumaDirectory $Dir
    $expected = $inventory + $folders
    $count = 0
    foreach ($folder in @('') + $folders) {
        $path = [IO.Path]::Combine($Dir,$folder)
        if ((Get-LumaKind $path) -ne 2) { throw $refuse }
        foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($path)) {
            if ($entry.Substring($Dir.Length + 1).Replace('\','/') -cnotin $expected) { throw $refuse }
            $count++
        }
    }
    if ($count -ne $expected.Count) { throw $refuse }
    $hashes = @{}
    foreach ($file in $inventory) { $hashes[$file] = Get-LumaHash ([IO.Path]::Combine($Dir,$file)) }
    Confirm-LumaManifest $hashes ([IO.File]::ReadAllText([IO.Path]::Combine($Dir,'SHA256SUMS')))
    $exe = [IO.Path]::Combine($Dir,'LumaPane.exe')
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    if ($info.ProductName -cne 'LumaPane' -or $info.InternalName -cne 'LumaPane.exe') { throw $refuse }
    return $hashes
}

function Remove-LumaRelease([string]$Dir, $Known) {
    if ((Read-LumaRelease $Dir).SHA256SUMS -cne $Known.SHA256SUMS) { throw $conflict }
    foreach ($file in $inventory) {
        $path = [IO.Path]::Combine($Dir,$file)
        [void](Resolve-LumaDirectory ([IO.Path]::GetDirectoryName($path)))
        if ((Get-LumaHash $path) -cne $Known[$file]) { throw $conflict }
        [IO.File]::Delete($path)
    }
    foreach ($folder in 'licenses/GoogleSans','licenses','docs','') {
        $path = Resolve-LumaDirectory ([IO.Path]::Combine($Dir,$folder))
        [IO.Directory]::Delete($path,$false)
    }
}

$default = [IO.Path]::Combine($env:LOCALAPPDATA,'LumaPane\App')
if (!$InstallDir) { $InstallDir = $default }
$InstallDir = Resolve-LumaDirectory $InstallDir
if ($InstallDir.Length -gt 175) { throw 'Choose a shorter installation path.' }
$parent = [IO.Path]::GetDirectoryName($InstallDir)
$exePath = [IO.Path]::Combine($InstallDir,'LumaPane.exe')
$startup = '"' + $exePath + '" --resident'
$menu = [IO.Path]::Combine($env:APPDATA,'Microsoft\Windows\Start Menu\Programs')
$linkPath = [IO.Path]::Combine($menu,'LumaPane.lnk')
$backup = [IO.Path]::Combine($parent,'.lp-prior-' + [Guid]::NewGuid().ToString('N'))

if ((Get-LumaKind $InstallDir) -eq 0) {
    Write-Host '[LumaPane] No installation found. Settings and shortcuts were left alone.'
    return
}
$old = Read-LumaRelease $InstallDir
$settings = @{}
if ($Purge) {
    if ($InstallDir -ne $default) { throw 'Use -Purge only for the default installation. Custom installations share the same settings.' }
    # Never glob settings.* or remove revocation markers. Validate both files first.
    foreach ($name in 'settings.json','settings.json.bak') {
        $path = [IO.Path]::Combine($parent,$name)
        if ((Get-LumaKind $path) -eq 0) { continue }
        $settings[$path] = Get-LumaHash $path
        if ([IO.FileInfo]::new($path).Length -gt 2MB) { throw $conflict }
        # Do not repeat file contents in a JSON parsing error.
        try {
            $data = [IO.File]::ReadAllText($path) | ConvertFrom-Json
            foreach ($app in 'codex','claude','antigravity','terminal') {
                $p = $data.Profiles.$app
                if ($p.Enabled -isnot [bool] -or $p.BaseAllowed -isnot [bool] -or $p.Project -isnot [string]) { throw $conflict }
            }
        } catch { throw 'Unrecognized settings. Retry without -Purge to preserve these files.' }
    }
}
$linkHash = $null
try {
    [void](Resolve-LumaDirectory $menu)
    if ((Get-LumaKind $linkPath) -eq 1) {
        $hash = Get-LumaHash $linkPath
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut($linkPath)
        if ($link.TargetPath -eq $exePath -and !$link.Arguments -and $link.WorkingDirectory -eq $InstallDir -and
            $link.Description -ceq $description -and $link.IconLocation -eq ($exePath + ',0')) { $linkHash = $hash }
    }
} catch { Write-Warning 'Left the unrecognized shortcut alone.' }

# Withdraw only a complete verified tree. Retain changed files and stop if anything races.
if ((Read-LumaRelease $InstallDir).SHA256SUMS -cne $old.SHA256SUMS) { throw $conflict }
[IO.Directory]::Move($InstallDir,$backup)
try { Remove-LumaRelease $backup $old }
catch {
    [void](Resolve-LumaDirectory $parent)
    try { [IO.Directory]::Move($backup,$InstallDir) }
    catch { throw "Uninstall interrupted. Remaining files retained at $backup" }
    throw
}

try {
    if (Test-Path -LiteralPath $runKey) {
        $key = Get-Item -LiteralPath $runKey
        $value = $key.GetValue('LumaPane',$null,'DoNotExpandEnvironmentNames')
        if ($value -is [string] -and $value.Trim().Equals($startup,[StringComparison]::OrdinalIgnoreCase) -and
            $key.GetValueKind('LumaPane') -eq 'String') {
            Remove-ItemProperty -LiteralPath $runKey -Name 'LumaPane'
        }
    }
} catch { Write-Warning 'Left the login entry alone.' }
if ($linkHash) {
    try {
        [void](Resolve-LumaDirectory $menu)
        if ((Get-LumaHash $linkPath) -ceq $linkHash) { [IO.File]::Delete($linkPath) }
    } catch { Write-Warning 'Left the Start Menu shortcut alone.' }
}
foreach ($path in $settings.Keys) {
    [void](Resolve-LumaDirectory $parent)
    if ((Get-LumaHash $path) -cne $settings[$path]) { throw $conflict }
    [IO.File]::Delete($path)
}
Write-Host '[LumaPane] Removed the application. Optional client plugins and permission revocations were preserved.'

}
