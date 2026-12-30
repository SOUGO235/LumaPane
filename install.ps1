#Requires -Version 5.1
<#
.SYNOPSIS
    Download, verify (SHA-256), install, and launch LumaPane for the current user.
.DESCRIPTION
    Quit LumaPane first. Choose a new local directory or an intact release.
    The download and checksum come from the same repository. Use a trusted source.
.EXAMPLE
    .\install.ps1
.EXAMPLE
    .\install.ps1 -AutoStart
#>
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$InstallDir = '',
    [switch]$AutoStart,
    [switch]$NoLaunch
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

function Get-LumaDownload {
    $repo = 'SOUGO235/LumaPane'
    $headers = @{ 'User-Agent' = 'LumaPane-Installer' }
    $releases = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases?per_page=10" -Headers $headers -UseBasicParsing
    foreach ($release in @($releases)) {
        $tag = [string]$release.tag_name
        if ($release.draft -or $tag -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') { continue }
        $number = $tag.Substring(1)
        if ($Version -and $Version -notin $tag,$number) { continue }
        $name = "LumaPane-$number-win-x64.zip"
        $assets = @($release.assets | ForEach-Object { $_.name })
        if ($name -cnotin $assets -or ($name + '.sha256') -cnotin $assets) { continue }

        $url = "https://github.com/$repo/releases/download/$tag/$name"
        $check = (Invoke-WebRequest -Uri ($url + '.sha256') -Headers $headers -UseBasicParsing).RawContentStream
        try { $line = [Text.Encoding]::ASCII.GetString($check.ToArray()).TrimEnd([char]13,[char]10) }
        finally { $check.Dispose() }
        if ($line -notmatch ('^([0-9a-f]{64})  ' + [regex]::Escape($name) + '$')) { throw 'Invalid release checksum.' }
        $expected = $Matches[1]
        $zip = (Invoke-WebRequest -Uri $url -Headers $headers -UseBasicParsing).RawContentStream
        $zip.Position = 0
        if ($zip.Length -gt 32MB -or (Get-FileHash -InputStream $zip -Algorithm SHA256).Hash -ne $expected) {
            $zip.Dispose()
            throw 'Invalid release size or SHA-256 mismatch.'
        }
        $zip.Position = 0
        return [pscustomobject]@{ Version = $number; Stream = $zip }
    }
    throw 'No matching LumaPane x64 ZIP with a checksum was found.'
}

function Expand-LumaDownload($Package, [string]$Dir) {
    Add-Type -AssemblyName System.IO.Compression
    $archive = [IO.Compression.ZipArchive]::new($Package.Stream,'Read')
    $sha = [Security.Cryptography.SHA256]::Create()
    $hashes = @{}
    try {
        if ($archive.Entries.Count -ne $inventory.Count) { throw $refuse }
        # Look up only exact, fixed names. Ignore archive paths, links and permissions.
        $content = @{}
        foreach ($name in $inventory) {
            $entry = $archive.GetEntry($name)
            if (!$entry -or $entry.FullName -cne $name -or $entry.Length -lt 1 -or
                $entry.Length -gt 16MB -or ($name -ne 'LumaPane.exe' -and $entry.Length -gt 1MB)) { throw $refuse }
            if ($entry.PSObject.Properties['ExternalAttributes'] -and
                (($entry.ExternalAttributes -band 0x400) -or (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000)) { throw $refuse }
            $reader = [IO.BinaryReader]::new($entry.Open())
            try {
                $content[$name] = $reader.ReadBytes([int]$entry.Length + 1)
                if ($content[$name].Length -ne $entry.Length) { throw $refuse }
            } finally { $reader.Dispose() }
            $hashes[$name] = [BitConverter]::ToString($sha.ComputeHash($content[$name])).Replace('-','').ToLowerInvariant()
        }
        Confirm-LumaManifest $hashes ([Text.Encoding]::UTF8.GetString($content['SHA256SUMS']))
    } finally { $archive.Dispose(); $sha.Dispose() }
    if ((Get-LumaKind $Dir) -ne 0) { throw $conflict }
    [void][IO.Directory]::CreateDirectory((Resolve-LumaDirectory $Dir))
    foreach ($folder in $folders) {
        [void][IO.Directory]::CreateDirectory((Resolve-LumaDirectory ([IO.Path]::Combine($Dir,$folder))))
    }
    foreach ($name in $inventory) {
        $path = [IO.Path]::Combine($Dir,$name)
        [void](Resolve-LumaDirectory ([IO.Path]::GetDirectoryName($path)))
        $out = [IO.File]::Open($path,'CreateNew','Write','None')
        try { $out.Write($content[$name],0,$content[$name].Length) } finally { $out.Dispose() }
    }
    $new = Read-LumaRelease $Dir
    if ($new.SHA256SUMS -cne $hashes.SHA256SUMS) { throw $conflict }
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo([IO.Path]::Combine($Dir,'LumaPane.exe')).ProductVersion -cne $Package.Version) { throw $refuse }
    return $new
}

$old = $null
if ((Get-LumaKind $InstallDir) -eq 2) { $old = Read-LumaRelease $InstallDir }
$stage = [IO.Path]::Combine($parent,'.lp-next-' + [Guid]::NewGuid().ToString('N'))
$protocols = [Net.ServicePointManager]::SecurityProtocol
try {
    if ($PSVersionTable.PSVersion.Major -eq 5) { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 }
    $package = Get-LumaDownload
} finally { [Net.ServicePointManager]::SecurityProtocol = $protocols }

# Both renames are local to the installation parent. Never overwrite a concurrent install.
$moved = $published = $false
$new = $null
try {
    $new = Expand-LumaDownload $package $stage
    if ($old) {
        if ((Read-LumaRelease $InstallDir).SHA256SUMS -cne $old.SHA256SUMS) { throw $conflict }
        [IO.Directory]::Move($InstallDir,$backup)
        $moved = $true
        if ((Read-LumaRelease $backup).SHA256SUMS -cne $old.SHA256SUMS) { throw $conflict }
    }
    if ((Read-LumaRelease $stage).SHA256SUMS -cne $new.SHA256SUMS) { throw $conflict }
    [IO.Directory]::Move($stage,$InstallDir)
    $published = $true
    if ((Read-LumaRelease $InstallDir).SHA256SUMS -cne $new.SHA256SUMS) { throw $conflict }
} catch {
    if ($moved) {
        try {
            if ($published) {
                if ((Read-LumaRelease $InstallDir).SHA256SUMS -cne $new.SHA256SUMS) { throw $conflict }
                [IO.Directory]::Move($InstallDir,$stage)
            }
            [void](Resolve-LumaDirectory $parent)
            [IO.Directory]::Move($backup,$InstallDir)
        } catch { throw "Could not safely roll back. Previous version retained at $backup" }
    }
    if ($new -and (Get-LumaKind $stage) -eq 2) { Remove-LumaRelease $stage $new }
    throw
} finally { $package.Stream.Dispose() }
if ($moved) {
    try { Remove-LumaRelease $backup $old }
    catch { Write-Warning "Update complete. Review the retained backup at $backup" }
}

# These optional integrations must never replace an existing value or shortcut.
try {
    if ((Get-LumaKind (Resolve-LumaDirectory $menu)) -eq 2 -and (Get-LumaKind $linkPath) -eq 0) {
        $tempLink = [IO.Path]::Combine($menu,[Guid]::NewGuid().ToString('N') + '.lnk')
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut($tempLink)
        $link.TargetPath = $exePath
        $link.WorkingDirectory = $InstallDir
        $link.IconLocation = $exePath + ',0'
        $link.Description = $description
        $link.Save()
        [IO.File]::Move($tempLink,$linkPath)
    }
} catch { Write-Warning 'Could not create the optional Start Menu shortcut.' }
if ($AutoStart) {
    try {
        if (!(Test-Path -LiteralPath $runKey)) { [void](New-Item -Path $runKey) }
        $value = (Get-Item -LiteralPath $runKey).GetValue('LumaPane',$null,'DoNotExpandEnvironmentNames')
        if ($null -eq $value) {
            [void](New-ItemProperty -LiteralPath $runKey -Name 'LumaPane' -PropertyType String -Value $startup)
        } elseif ($value -isnot [string] -or !$value.Trim().Equals($startup,[StringComparison]::OrdinalIgnoreCase)) {
            Write-Warning 'Preserved the existing login entry.'
        }
    } catch { Write-Warning 'Could not enable login auto-start.' }
}
Write-Host ("[LumaPane] Installed v" + $package.Version + " to " + $InstallDir)
if (!$NoLaunch) {
    if ((Get-LumaHash $exePath) -cne $new['LumaPane.exe']) { throw $conflict }
    Start-Process -FilePath $exePath -WorkingDirectory $InstallDir
}

}
