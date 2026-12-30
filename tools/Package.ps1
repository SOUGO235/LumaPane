#Requires -Version 5.1
<#
.SYNOPSIS
    Package an existing LumaPane x64 build and its notices without executing it.
.EXAMPLE
    .\tools\Package.ps1
.EXAMPLE
    .\tools\Package.ps1 -ExecutablePath .\build\x64\LumaPane.exe -OutputDirectory .\release
#>
[CmdletBinding()]
param(
    [Alias('ExePath', 'Executable', 'Exe')]
    [ValidateNotNullOrEmpty()][string] $ExecutablePath,
    [ValidateNotNullOrEmpty()][string] $OutputDirectory
)
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression

$root = [IO.Path]::GetDirectoryName($PSScriptRoot)
if (!$ExecutablePath) { $ExecutablePath = [IO.Path]::Combine($root, 'build\x64\LumaPane.exe') }
if (!$OutputDirectory) { $OutputDirectory = [IO.Path]::Combine($root, 'dist') }
function Resolve-LumaPackagePath([string] $Path) {
    # Windows PowerShell can start in PSHOME when -File is launched from a
    # directory containing square brackets. Honor that process's original cwd.
    $cwd = [Environment]::CurrentDirectory
    if ($PSVersionTable.PSVersion.Major -eq 5 -and $PWD.Path -eq $PSHOME -and
        $cwd.Contains('[') -and [Environment]::GetCommandLineArgs() -contains '-File' -and
        ![IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath([IO.Path]::Combine($cwd, $Path))
    }
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}
$executable = Resolve-LumaPackagePath $ExecutablePath
$output = Resolve-LumaPackagePath $OutputDirectory
$zipName = 'LumaPane-0.2.6-win-x64.zip'
$zipPath = [IO.Path]::Combine($output, $zipName)
$checksumPath = $zipPath + '.sha256'
$utf8 = [Text.UTF8Encoding]::new($false, $true)

# Keep the script itself ASCII for Windows PowerShell 5.1. All archive names
# and both checksum lists use UTF-8. Only these ten payloads are included.
$guide = 'docs/' + (-join [char[]]@(0x4F7F, 0x7528, 0x6307, 0x5357)) + '.md'
$files = [ordered]@{
    'LumaPane.exe' = $executable
    'README.md' = [IO.Path]::Combine($root, 'README.md')
    'README.en.md' = [IO.Path]::Combine($root, 'README.en.md')
    'SECURITY.md' = [IO.Path]::Combine($root, 'SECURITY.md')
    'CHANGELOG.md' = [IO.Path]::Combine($root, 'CHANGELOG.md')
    $guide = [IO.Path]::Combine($root, $guide)
    'docs/Guide.en.md' = [IO.Path]::Combine($root, 'docs\Guide.en.md')
    'docs/Verification.md' = [IO.Path]::Combine($root, 'docs\Verification.md')
    'licenses/GoogleSans/OFL.txt' = [IO.Path]::Combine($root, 'assets\fonts\OFL.txt')
    'licenses/GoogleSans/TRADEMARKS.md' = [IO.Path]::Combine($root, 'assets\fonts\TRADEMARKS.md')
}

function Get-LumaPackageDigest([byte[]] $Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Add-LumaPackageEntry($Archive, [string] $Name, [byte[]] $Bytes) {
    $entry = $Archive.CreateEntry($Name, [IO.Compression.CompressionLevel]::Optimal)
    $entry.LastWriteTime = $buildTime
    $stream = $entry.Open()
    try { $stream.Write($Bytes, 0, $Bytes.Length) }
    finally { $stream.Dispose() }
}

foreach ($pair in $files.GetEnumerator()) {
    $file = [IO.FileInfo]::new($pair.Value)
    if (!$file.Exists -or !$file.Length) { throw ('Missing or empty package input for ' + $pair.Key) }
    if ($file.FullName -in @($zipPath, $checksumPath)) { throw 'An input aliases a package output.' }
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('Linked package input for ' + $pair.Key) }
    for ($item = $file.Directory; $null -ne $item; $item = $item.Parent) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw ('Linked package directory for ' + $pair.Key)
        }
    }
}

# Hash and write the same bytes. A new run against the same build uses a
# consistent archive timestamp, independent of the packaging clock.
$buildTime = [DateTimeOffset]::new([IO.File]::GetLastWriteTimeUtc($executable))
if ($buildTime.Year -lt 1980 -or $buildTime.Year -gt 2107) {
    $buildTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
}
$buffer = [IO.MemoryStream]::new()
try {
    # .NET Framework sets the ZIP UTF-8 flag only for its standard UTF8 instance.
    $archive = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true, [Text.Encoding]::UTF8)
    try {
        $checksums = foreach ($pair in $files.GetEnumerator()) {
            $bytes = [IO.File]::ReadAllBytes($pair.Value)
            if (!$bytes.Length) { throw ('Empty package input for ' + $pair.Key) }
            if ($pair.Key -ne 'LumaPane.exe') { [void]$utf8.GetCharCount($bytes) }
            Add-LumaPackageEntry $archive $pair.Key $bytes
            (Get-LumaPackageDigest $bytes) + '  ' + $pair.Key
        }
        Add-LumaPackageEntry $archive 'SHA256SUMS' ($utf8.GetBytes(($checksums -join "`n") + "`n"))
    } finally { $archive.Dispose() }
    $zipBytes = $buffer.ToArray()
} finally { $buffer.Dispose() }
$digest = Get-LumaPackageDigest $zipBytes
$sidecar = $utf8.GetBytes($digest + '  ' + $zipName + "`n")

# Keep previous outputs intact until all inputs are read. Publish on the
# same volume under a create-new lock and roll back if the second rename fails.
[void][IO.Directory]::CreateDirectory($output)
$guard = [IO.FileStream]::new($zipPath + '.lock', [IO.FileMode]::CreateNew,
    [IO.FileAccess]::Write, [IO.FileShare]::None, 4096, [IO.FileOptions]::DeleteOnClose)
try {
    $token = [IO.Path]::Combine($output, '.lp-' + [Guid]::NewGuid().ToString('N'))
    $stageZip = $token + '.zip.tmp'
    $stageHash = $token + '.hash.tmp'
    $oldZip = $token + '.zip.bak'
    $oldHash = $token + '.hash.bak'
    try {
        [IO.File]::WriteAllBytes($stageZip, $zipBytes)
        [IO.File]::WriteAllBytes($stageHash, $sidecar)
        $existing = [IO.File]::Exists($zipPath)
        if ($existing) { [IO.File]::Replace($stageZip, $zipPath, $oldZip) }
        else { [IO.File]::Move($stageZip, $zipPath) }
        try {
            if ([IO.File]::Exists($checksumPath)) { [IO.File]::Replace($stageHash, $checksumPath, $oldHash) }
            else { [IO.File]::Move($stageHash, $checksumPath) }
        } catch {
            if ($existing) { [IO.File]::Replace($oldZip, $zipPath, $stageZip) }
            else { [IO.File]::Delete($zipPath) }
            throw
        }
        [IO.File]::Delete($oldZip)
        [IO.File]::Delete($oldHash)
    } finally {
        [IO.File]::Delete($stageZip)
        [IO.File]::Delete($stageHash)
    }
} finally { $guard.Dispose() }
Write-Output $zipPath
Write-Output $checksumPath
