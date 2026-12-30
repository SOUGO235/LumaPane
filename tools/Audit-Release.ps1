#Requires -Version 5.1
<#
.SYNOPSIS
    Check a LumaPane 0.2 portable ZIP without extracting or executing it.
.DESCRIPTION
    Require the executable, seven documents, two Google Sans notices and a
    SHA256SUMS list covering all ten. Use root-relative names without a wrapper.
    Pass -SourceRoot to scan source text and compare the packaged documentation
    and embedded UI, wallpaper layers, fonts and plugins against the build tree.
    Reject debug endpoints, user settings and chat records in wallpaper layers.
    Git and build directories are excluded. The executable is never loaded
    as an assembly.
    Failures identify an entry number and category only. Never log file data.
    Signature status is advisory. This is a release hygiene check, not a
    substitute for reviewing the files or independently verifying the signer.
.EXAMPLE
    .\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.5-win-x64.zip -SourceRoot .
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateNotNullOrEmpty()][string] $PackagePath,
    [Parameter(Position = 1)]
    [ValidateNotNullOrEmpty()][string] $SourceRoot
)
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
$stage = 'initialization'
$reason = 'input could not be read'
$files = @{}
$reference = @{}
$maximumFile = 32MB
$utf8 = [Text.UTF8Encoding]::new($false, $true)
# Keep the script ASCII so Windows PowerShell 5.1 reads it without a BOM.
$guide = 'docs/' + (-join [char[]]@(0x4F7F,0x7528,0x6307,0x5357)) + '.md'
$notices = @{
    'assets/fonts/OFL.txt' = 'licenses/GoogleSans/OFL.txt'
    'assets/fonts/TRADEMARKS.md' = 'licenses/GoogleSans/TRADEMARKS.md'
}
$documents = @('README.md','README.en.md','SECURITY.md','CHANGELOG.md',$guide,'docs/Guide.en.md','docs/Verification.md')
$payload = @('LumaPane.exe') + $documents + @($notices.Values)
$directories = @('docs','licenses','licenses/GoogleSans')
$fontWeights = @{'assets/fonts/GoogleSans-Regular.ttf' = 400; 'assets/fonts/GoogleSans-SemiBold.ttf' = 600}
$woff = 'assets/fonts/GoogleSans-Latin.woff2'
$layers = @('src/CodexLayer.js','src/CodexLayer.css','src/AntigravityLayer.css')
$debugEndpoint = '(?:remote[-_]?debugging|debug(?:ging|ger)?|devtools|cdp)[-_]?port|--inspect\b|webSocketDebuggerUrl|DevToolsActivePort|/devtools/|/json/(?:version|list)|(?:localhost|127(?:\.\d+){3}|0\.0\.0\.0|\[::1\])\s*:\s*\d+'
$assets = @{
    'src/Picker.html' = 'LumaPane.Picker.html'
    'src/Window.xaml' = 'LumaPane.Window.xaml'
    'clients/antigravity/plugin.json' = 'LumaPane.antigravity.plugin.json'
    'clients/antigravity/skills/lumapane/SKILL.md' = 'LumaPane.antigravity.skills.lumapane.SKILL.md'
    'clients/codex/plugins/lumapane/.codex-plugin/plugin.json' = 'LumaPane.codex.plugin.json'
    'clients/codex/plugins/lumapane/skills/lumapane/SKILL.md' = 'LumaPane.codex.SKILL.md'
    'clients/claude/.claude-plugin/plugin.json' = 'LumaPane.claude..claude-plugin.plugin.json'
    'clients/claude/hooks/hooks.json' = 'LumaPane.claude.hooks.hooks.json'
    'clients/claude/hooks/register.js' = 'LumaPane.claude.hooks.register.js'
    'clients/deepseek/package.json' = 'LumaPane.deepseek.package.json'
    'clients/deepseek/cordis.patch.yml' = 'LumaPane.deepseek.cordis.patch.yml'
    'clients/deepseek/index.js' = 'LumaPane.deepseek.index.js'
    'clients/deepseek/client.js' = 'LumaPane.deepseek.client.js'
    'assets/fonts/GoogleSans-Latin.woff2' = 'LumaPane.GoogleSans.woff2'
    'assets/fonts/OFL.txt' = 'LumaPane.GoogleSans.OFL.txt'
}
foreach ($layer in $layers) { $assets[$layer] = 'LumaPane.' + $layer.Substring(4) }
# ISO-8859-1 maps each byte to one distinct character for ordinal matching.
$raw = [Text.Encoding]::GetEncoding(28591)

function Stop-ReleaseAudit([string] $Category) {
    $script:reason = $Category
    throw [IO.InvalidDataException]::new('Release audit failed')
}

function Get-ReleaseName([string] $Raw) {
    $name = $Raw.Replace('\', '/').Normalize([Text.NormalizationForm]::FormC)
    if ($name.EndsWith('/')) { $name = $name.Substring(0, $name.Length - 1) }
    if (!$name -or $name.Length -gt 240 -or $name -match '[\p{Cc}\p{Cf}\uFFFD:*?"<>|]') {
        Stop-ReleaseAudit 'invalid entry name'
    }
    Test-ReleaseData 'entry-name' ($utf8.GetBytes($name))
    foreach ($part in $name.Split('/')) {
        # Includes dot segments, Windows filename aliases and drive/device paths.
        if (!$part -or $part -match '[. ]$|^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3])(?:\s*\.|$)') {
            Stop-ReleaseAudit 'unsafe or ambiguous path'
        }
    }
    if ($name -match '(?:^|/)(?:\.git|\.vs|\.vscode|\.idea|\.codex|\.claude|\.gemini|\.ssh|\.aws|\.env(?:\.[^/]*)?|bin|obj|build|dist|node_modules|__pycache__|SteamApps|workshop|431960|wallpaper_engine|myprojects|backups?|cache|logs?|\.DS_Store|Thumbs\.db|desktop\.ini)(?:/|$)' -or
        $name -match '(?:^|/)(?:perf-results|TestResults|BenchmarkDotNet\.Artifacts)(?:/|$)|\.(?:etl|nettrace|diagsession|vspx|mdmp|gcdump|binlog)$' -or
        $name -match '(?:^|/)(?:auth|cookies?|credentials?|secrets?|settings|tokens?|passwords?|id_rsa|id_ed25519)(?:[./]|$)|\.(?:bak|tmp|dmp|obj|pdb|log|db|sqlite3?|jsonl|pem|pfx|p12|key|user|suo|pyc|dll|zip|7z|rar|pkg)$') {
        Stop-ReleaseAudit 'private, Workshop or build file'
    }
    return $name
}

function Get-ReleaseHash([byte[]] $Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-ResourceBytes([byte[]] $Bytes) {
    # Both csc /resource files and WPF resource streams use a 4-byte size prefix.
    return $raw.GetString([BitConverter]::GetBytes([int]$Bytes.Length)) + $raw.GetString($Bytes)
}

function Test-ReleaseLayer([string] $Name, [string] $Text) {
    # Checking the shell's hostname and location.port is intentional. A
    # concrete endpoint, listener, browser store or client record is not.
    if ($Text -match $debugEndpoint -or $Text -match '(?:https?|wss?)://|\bport\b["'']?\s*[:=]\s*["'']?\d+' -or
        $Text -match '\b(?:localStorage|sessionStorage|indexedDB|document\s*\.\s*cookie|navigator\s*\.\s*clipboard|WebSocket|XMLHttpRequest|fetch|sendBeacon|EventSource)\b' -or
        ($Name.EndsWith('.css') -and $Text -match '@import\b|\burl\s*\(')) {
        Stop-ReleaseAudit 'debug endpoint, network or storage access in wallpaper layer'
    }
    if ($Text -match '(?<!\w)[a-z]:[\\/]|[\\/]\.(?:codex|claude|gemini)[\\/]|\b(?:CODEX_HOME|USERPROFILE|LOCALAPPDATA|APPDATA|config\.toml|(?:settings(?:\.local)?|auth|credentials|cookies|history|transcript|messages?|chats?)\.jsonl?)\b' -or
        $Text -match '(?m)^\s*\[(?:plugins|marketplaces|mcp_servers|agents|profiles)(?:\.|\])|\b(?:(?:user|client|codex)?(?:config(?:uration)?|settings)|credentials|userData|profilePath|userDataDir|mcp[_-]?servers)\b["'']?\s*[:=]') {
        Stop-ReleaseAudit 'possible private configuration in wallpaper layer'
    }
    if ($Text -match '(?m)^\s*(?:(?://|/\*|\*)\s*)?(?:user|assistant|system|developer|tool|\u7528\u6237|\u52a9\u624b)\s*[:\uff1a]|\brole\b["'']?\s*[:=]\s*["''](?:user|assistant|system|developer|tool)["'']' -or
        $Text -match '\b(?:messages?|prompt|transcript|chats?|conversations?|(?:chat|thread|conversation|session|message)[_-]?(?:id|history|text|content|messages)|input_text|output_text)\b["'']?\s*[:=]') {
        Stop-ReleaseAudit 'possible chat record in wallpaper layer'
    }
    if (!$Text.Contains('lumapane-wall') -or
        ($Name -ceq 'src/CodexLayer.js' -and !$Text.Contains('__LUMAPANE_IS_ANTIGRAVITY__')) -or
        ($Name -ceq 'src/CodexLayer.css' -and !$Text.Contains('[data-app-shell-frame]')) -or
        ($Name -ceq 'src/AntigravityLayer.css' -and !$Text.Contains('.agy-shell'))) {
        Stop-ReleaseAudit 'unrecognized wallpaper layer'
    }
}

function Test-ReleaseData([string] $Name, [byte[]] $Bytes) {
    $binary = $Name -match '\.(?:exe|jpe?g|png|gif|ico|webp|ttf|woff2)$'
    if ($Name -match '\.(?:ttf|woff2)$' -and $Name -cne $woff -and $Name -cnotin $fontWeights.Keys) {
        Stop-ReleaseAudit 'unexpected font file'
    }
    if ($binary) {
        # Diagnostic and metadata strings can be narrow or UTF-16LE.
        $text = [Text.Encoding]::ASCII.GetString($Bytes).Replace([string][char]0, '')
    } elseif ($Bytes.Length -ge 2 -and $Bytes[0] -eq 255 -and $Bytes[1] -eq 254) {
        $text = [Text.UnicodeEncoding]::new($false, $true, $true).GetString($Bytes)
    } elseif ($Bytes.Length -ge 2 -and $Bytes[0] -eq 254 -and $Bytes[1] -eq 255) {
        $text = [Text.UnicodeEncoding]::new($true, $true, $true).GetString($Bytes)
    } else {
        $text = $utf8.GetString($Bytes)
    }
    if (!$binary -and $text.Contains([char]0)) { Stop-ReleaseAudit 'unexpected binary content' }
    if ($Name -cin $layers) { Test-ReleaseLayer $Name $text }
    if (($Name -ceq 'LumaPane.exe' -or $Name -match '^src/.+\.cs$') -and $text -match $debugEndpoint) {
        Stop-ReleaseAudit 'unexpected debugging endpoint in application'
    }
    if ($Name -cin $notices.Values) {
        if ($text -notmatch 'Google Sans' -or $text -notmatch 'Copyright') { Stop-ReleaseAudit 'incomplete font notice' }
        if ($Name.EndsWith('/OFL.txt') -and $text -notmatch 'SIL OPEN FONT LICENSE[,\s]+Version 1\.1') {
            Stop-ReleaseAudit 'expected Google Sans OFL 1.1'
        }
    }
    if ($text -cmatch '(?:gh[pousr]_[a-zA-Z0-9]{20,}|github_pat_[a-zA-Z0-9_]{24,}|sk-(?:proj-|ant-)?[a-zA-Z0-9_-]{20,}|AIza[0-9A-Za-z_-]{32,}|(?:AKIA|ASIA)[A-Z0-9]{16}|xox[bpars]-[a-zA-Z0-9-]{16,}|-----BEGIN (?:[A-Z0-9 ]+ )?PRIVATE KEY-----)' -or
        $text -match '\bBearer\s+[a-z0-9._~+/=-]{12,}|https?://[^/\s@:]+:[^/\s@]{3,}@' -or
        $text -match '(?:^|[^\w])(?:[a-z0-9_-]{1,64}[_-])?(?:api[_-]?key|(?:access|auth|refresh)?[_-]?token|client[_-]?secret|secret|password|passwd)["'']?\s*[:=]\s*(?:["''][^"''\r\n$<]{6,}["'']|[a-z0-9_-]{10,}(?:[\s,]|$))') {
        Stop-ReleaseAudit 'possible embedded credential'
    }
    if ($text -match '(?<!\w)[A-Z]:[\\/]+(?:Users|Documents and Settings)[\\/]+[\w.-]+|(?<!\w)/(?:Users|home)/[\w.-]+/|[\\/]steamapps[\\/]+workshop[\\/]+content[\\/]+431960[\\/]+\d{4,}') {
        Stop-ReleaseAudit 'personal profile or Workshop path'
    }
    if ($Name -match '\.(?:jsonc?|toml|ini|config|yaml|yml|xml)(?:\.in)?$') {
        $normalized = $text -replace '\\u003a', ':' -replace '\\u005c|\\u002f', '/'
        if ($normalized -match '(?<![\w])[a-z]:[\\/]|(?:["'']|^\s*)[\\]{2}[^\\\s]') {
            Stop-ReleaseAudit 'absolute path in portable configuration'
        }
    }
}

function Read-ReleaseSource([string] $Source) {
    $base = [IO.DirectoryInfo]::new($Source)
    if (!$base.Exists -or !$base.Parent -or ($base.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Stop-ReleaseAudit 'invalid source directory'
    }
    $dirs = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $dirs.Push($base)
    $index = 0
    while ($dirs.Count) {
        $folder = $dirs.Pop()
        foreach ($item in $folder.EnumerateFileSystemInfos()) {
            if ($item.Name -in @('.git','bin','obj','build','dist')) { continue }
            $index++
            $script:stage = "source item $index"
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                Stop-ReleaseAudit 'symlink or reparse point in source'
            }
            $name = Get-ReleaseName $item.FullName.Substring($base.FullName.TrimEnd('\').Length + 1)
            if ($item -is [IO.DirectoryInfo]) { $dirs.Push($item); continue }
            if ($name -match '\.exe$' -or $item.Length -gt $maximumFile) {
                Stop-ReleaseAudit 'unexpected executable or oversized source file'
            }
            $data = [IO.File]::ReadAllBytes($item.FullName)
            Test-ReleaseData $name $data
            if ($name -cin $assets.Keys -or $name -cin $fontWeights.Keys) {
                if (!$data.Length -or $data.Length -gt 1MB) { Stop-ReleaseAudit 'invalid client resource' }
                $reference[$name] = Get-ResourceBytes $data
            }
            if ($name -cin $documents -or $name -cin $notices.Keys) {
                if (!$data.Length -or $data.Length -gt 1MB) { Stop-ReleaseAudit 'invalid release document' }
                $entryName = if ($name -cin $notices.Keys) { $notices[$name] } else { $name }
                $reference[$entryName] = $raw.GetString($data)
            }
        }
    }
    $script:sourceCount = $index
    foreach ($asset in (@($assets.Keys) + @($fontWeights.Keys) + @($notices.Values) + $documents)) {
        if (!$reference.ContainsKey($asset)) { Stop-ReleaseAudit ('required source missing: ' + $asset) }
    }
}

function Read-ReleaseExtra($Reader, [int] $Size) {
    $end = $Reader.BaseStream.Position + $Size
    while ($Reader.BaseStream.Position -lt $end) {
        $kind = $Reader.ReadUInt16()
        $length = $Reader.ReadUInt16()
        # Alternate path and comment records can override the audited name.
        if ($kind -in @(0x7075, 0x6375) -or ($Reader.BaseStream.Position + $length) -gt $end) {
            Stop-ReleaseAudit 'ambiguous ZIP metadata'
        }
        $Reader.BaseStream.Position += $length
    }
}

function Test-ReleaseHeaders([string] $ZipPath) {
    # ZipArchive exposes central directory names, while streaming extractors
    # may use the local header instead. Require both names to agree. This
    # release format is a single disk, with no comments or ZIP64 directory.
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($ZipPath))
    try {
        $end = $reader.BaseStream.Length - 22
        $reader.BaseStream.Position = $end
        if ($reader.ReadUInt32() -ne 0x06054b50 -or $reader.ReadUInt32() -ne 0) {
            Stop-ReleaseAudit 'unexpected ZIP trailer, comment or split archive'
        }
        $count = $reader.ReadUInt16()
        if ($reader.ReadUInt16() -ne $count -or $count -lt ($payload.Count + 1) -or
            $count -gt ($payload.Count + 1 + $directories.Count)) { Stop-ReleaseAudit 'unexpected package entry count' }
        $length = $reader.ReadUInt32()
        $start = $reader.ReadUInt32()
        if ($start + [long]$length -ne $end -or $reader.ReadUInt16() -ne 0) {
            Stop-ReleaseAudit 'inconsistent ZIP directory'
        }
        $reader.BaseStream.Position = $start
        for ($i = 1; $i -le $count; $i++) {
            $script:stage = "ZIP header $i"
            $record = $reader.ReadBytes(46)
            $flags = [BitConverter]::ToUInt16($record, 8)
            $size = [BitConverter]::ToUInt16($record, 28)
            if ([BitConverter]::ToUInt32($record, 0) -ne 0x02014b50 -or ($flags -band 1) -or $size -gt 960 -or
                [BitConverter]::ToUInt32($record, 32) -ne 0) { Stop-ReleaseAudit 'invalid, annotated or encrypted entry' }
            $name = $reader.ReadBytes($size)
            Read-ReleaseExtra $reader ([BitConverter]::ToUInt16($record, 30))
            $next = $reader.BaseStream.Position
            $reader.BaseStream.Position = [BitConverter]::ToUInt32($record, 42)
            $local = $reader.ReadBytes(30)
            if ([BitConverter]::ToUInt32($local, 0) -ne 0x04034b50 -or
                [BitConverter]::ToUInt16($local, 6) -ne $flags -or [BitConverter]::ToUInt16($local, 26) -ne $size -or
                [Convert]::ToBase64String($reader.ReadBytes($size)) -cne [Convert]::ToBase64String($name)) {
                Stop-ReleaseAudit 'local and central ZIP headers disagree'
            }
            Read-ReleaseExtra $reader ([BitConverter]::ToUInt16($local, 28))
            if ($reader.BaseStream.Position + [BitConverter]::ToUInt32($record, 20) -gt $start) {
                Stop-ReleaseAudit 'compressed stream overlaps ZIP directory'
            }
            $reader.BaseStream.Position = $next
        }
        if ($reader.BaseStream.Position -ne $end) { Stop-ReleaseAudit 'inconsistent ZIP directory size' }
    } finally { $reader.Dispose() }
}

function Read-ReleaseBytes($Entry) {
    $stream = $Entry.Open()
    try {
        $bytes = [byte[]]::new([int]$Entry.Length)
        $offset = 0
        while ($offset -lt $bytes.Length) {
            $read = $stream.Read($bytes, $offset, $bytes.Length - $offset)
            if ($read -le 0) { Stop-ReleaseAudit 'truncated ZIP stream' }
            $offset += $read
        }
        if ($stream.ReadByte() -ne -1) { Stop-ReleaseAudit 'ZIP size mismatch' }
        return ,$bytes
    } finally { $stream.Dispose() }
}

function Test-StaticFont([string] $Path, [byte[]] $Data) {
    # The first four bytes belong to ResourceWriter. TrueType uses big-endian
    # words inside the remaining stream, including the OS/2 weight field.
    if ($Data.Length -lt 32 -or [BitConverter]::ToInt32($Data,0) -ne $Data.Length - 4 -or
        [BitConverter]::ToUInt32($Data,4) -ne 256) { Stop-ReleaseAudit 'invalid TrueType resource' }
    $font = $raw.GetString($Data)
    if (!$font.Contains($raw.GetString([Text.Encoding]::BigEndianUnicode.GetBytes('Google Sans')))) {
        Stop-ReleaseAudit 'unexpected font family'
    }
    if ($SourceRoot -and !$font.Equals($reference[$Path], [StringComparison]::Ordinal)) {
        Stop-ReleaseAudit ('embedded font differs from source: ' + $Path)
    }
    $count = 256 * [int]$Data[8] + $Data[9]
    if ($count -gt 128 -or 16 + $count * 16 -gt $Data.Length) { Stop-ReleaseAudit 'invalid font table count' }
    $weight = 0
    for ($i = 0; $i -lt $count; $i++) {
        $at = 16 + $i * 16
        $tag = [Text.Encoding]::ASCII.GetString($Data,$at,4)
        if ($tag -ceq 'fvar') { Stop-ReleaseAudit 'expected a static font' }
        if ($tag -ceq 'OS/2') {
            $pos = 8L + [BitConverter]::ToUInt32([byte[]]$Data[($at+11)..($at+8)],0)
            if ($pos + 1 -ge $Data.Length) { Stop-ReleaseAudit 'invalid font weight table' }
            $weight = 256 * [int]$Data[$pos] + $Data[$pos+1]
        }
    }
    if ($weight -ne $fontWeights[$Path]) { Stop-ReleaseAudit ('incorrect font weight: ' + $Path) }
}

function Test-ReleaseFonts([string] $Image, [byte[]] $Bytes) {
    if (!$Image.Contains('LumaPane.g.resources' + [char]0)) { Stop-ReleaseAudit 'missing WPF resources' }
    # A WOFF2 payload has its big-endian length at offset eight.
    $pos = -1
    do {
        $pos = $Image.IndexOf('wOF2', $pos+1, [StringComparison]::Ordinal)
        if ($pos -lt 0) { Stop-ReleaseAudit 'missing or malformed WOFF2 font' }
        if ($pos -lt 4 -or $pos+48 -gt $Bytes.Length) { continue }
        $size = [BitConverter]::ToInt32($Bytes, $pos-4)
        if ($size -ge 48 -and $size -le 1MB -and $pos+$size -le $Bytes.Length -and
            $size -eq [BitConverter]::ToUInt32([byte[]]$Bytes[($pos+11)..($pos+8)],0)) { break }
    } while ($true)

    # Read the bounded .resources stream directly. Access only keys and raw
    # bytes, never enumerator.Value, which can deserialize arbitrary objects.
    $magic = $raw.GetString([byte[]]@(0xCE,0xCA,0xEF,0xBE,1,0,0,0))
    $pos = -1
    $found = @{}
    while (($pos = $Image.IndexOf($magic, $pos+1, [StringComparison]::Ordinal)) -ge 0) {
        if ($pos -lt 4 -or $pos+24 -gt $Bytes.Length) { continue }
        $size = [BitConverter]::ToInt32($Bytes, $pos-4)
        $skip = [BitConverter]::ToInt32($Bytes, $pos+8)
        if ($size -lt 64 -or $size -gt 4MB -or $pos+$size -gt $Bytes.Length -or
            $skip -lt 0 -or $skip -gt $size-24) { continue }
        $table = $pos + 12 + $skip
        if ([BitConverter]::ToInt32($Bytes,$table) -ne 2 -or
            [BitConverter]::ToUInt32($Bytes,$table+4) -gt 128 -or
            [BitConverter]::ToInt32($Bytes,$table+8) -ne 0) { continue }
        $stream = [IO.MemoryStream]::new($Bytes, $pos, $size, $false)
        try {
            $reader = [Resources.ResourceReader]::new($stream)
            try {
                $keys = $reader.GetEnumerator()
                while ($keys.MoveNext()) {
                    $key = $keys.Key.Replace('\','/')
                    if ($key -notmatch '\.ttf$') { continue }
                    if (!$fontWeights.ContainsKey($key) -or $found.ContainsKey($key)) {
                        Stop-ReleaseAudit 'unexpected or repeated WPF font'
                    }
                    $kind = ''
                    $data = [byte[]]::new(0)
                    $reader.GetResourceData($keys.Key, [ref]$kind, [ref]$data)
                    if ($kind -notin @('ResourceTypeCode.Stream','ResourceTypeCode.ByteArray')) {
                        Stop-ReleaseAudit 'unexpected WPF font encoding'
                    }
                    Test-StaticFont $key $data
                    $found[$key] = $true
                }
            } finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
    }
    if ($found.Count -ne $fontWeights.Count) { Stop-ReleaseAudit 'missing WPF font' }
}

function Get-ReleaseOffset([byte[]] $Bytes, [int] $Pe, [int] $Directory, [int] $Minimum) {
    $rva = [long][BitConverter]::ToUInt32($Bytes, $Directory)
    $size = [long][BitConverter]::ToUInt32($Bytes, $Directory+4)
    $count = [BitConverter]::ToUInt16($Bytes, $Pe+6)
    if ($size -lt $Minimum -or $count -gt 96) { Stop-ReleaseAudit 'invalid PE directory' }
    $at = $Pe + 24 + [BitConverter]::ToUInt16($Bytes, $Pe+20)
    for ($i = 0; $i -lt $count; $i++) {
        $delta = $rva - [BitConverter]::ToUInt32($Bytes, $at+12)
        $offset = $delta + [BitConverter]::ToUInt32($Bytes, $at+20)
        if ($delta -ge 0 -and $delta+$size -le [BitConverter]::ToUInt32($Bytes, $at+16) -and
            $offset+$size -le $Bytes.Length) { return [int]$offset }
        $at += 40
    }
    Stop-ReleaseAudit 'PE directory outside file'
}

function Read-ReleaseAssets([byte[]] $Bytes, [string] $Image, [int] $Pe) {
    # Read ECMA-335 ManifestResource directly. Independent searches for a name
    # and its bytes would still pass if two resource bindings were swapped.
    $directoriesAt = $Pe + 24 + 96
    if ([BitConverter]::ToUInt16($Bytes,$Pe+24) -eq 0x20B) { $directoriesAt += 16 }
    $clr = Get-ReleaseOffset $Bytes $Pe ($directoriesAt + 14*8) 72
    $meta = Get-ReleaseOffset $Bytes $Pe ($clr+8) 20
    $data = Get-ReleaseOffset $Bytes $Pe ($clr+24) 4
    $dataSize = [BitConverter]::ToUInt32($Bytes,$clr+28)
    $end = $meta + [BitConverter]::ToUInt32($Bytes,$clr+12)
    $at = $meta + 16 + [BitConverter]::ToUInt32($Bytes,$meta+12)
    if ($Image.Substring($meta,4) -cne 'BSJB' -or $at+4 -gt $end) { Stop-ReleaseAudit 'invalid CLR header' }
    $count = [BitConverter]::ToUInt16($Bytes,$at+2)
    if ($count -gt 16) { Stop-ReleaseAudit 'invalid CLR streams' }
    $at += 4
    $streams = @{}
    for ($i = 0; $i -lt $count; $i++) {
        $offset = $meta + [BitConverter]::ToUInt32($Bytes,$at)
        $size = [BitConverter]::ToUInt32($Bytes,$at+4)
        $at += 8
        $nul = $Image.IndexOf([char]0,$at,32)
        if ($nul -lt $at -or $nul -ge $end -or $offset+$size -gt $end) { Stop-ReleaseAudit 'invalid CLR stream' }
        $key = $Image.Substring($at,$nul-$at)
        if ($streams.ContainsKey($key)) { Stop-ReleaseAudit 'duplicate CLR stream' }
        $streams[$key] = @($offset,($offset+$size))
        $at = ($nul+4) -band (-4)
    }
    if (!$streams.ContainsKey('#~') -or !$streams.ContainsKey('#Strings')) { Stop-ReleaseAudit 'missing CLR tables' }
    $table,$tableEnd = $streams['#~']
    $names,$namesEnd = $streams['#Strings']
    $rows = [int[]]::new(45)
    $at = $table + 24
    for ($i = 0; $i -lt 64; $i++) {
        if (!($Bytes[$table+8+($i -shr 3)] -band (1 -shl ($i -band 7)))) { continue }
        # This small csc build uses 2-byte table and coded indices below.
        if ($i -gt 44 -or $at+4 -gt $tableEnd -or [BitConverter]::ToUInt32($Bytes,$at) -ge 16384) {
            Stop-ReleaseAudit 'unsupported CLR table layout'
        }
        $rows[$i] = [BitConverter]::ToUInt32($Bytes,$at)
        $at += 4
    }
    $expected = @($assets.Values) + @('LumaPane.g.resources')
    if ($rows[40] -ne $expected.Count) { Stop-ReleaseAudit 'missing or extra embedded resource' }
    $stringWidth = 2 + 2*($Bytes[$table+6] -band 1)
    $blobWidth = 2 + (($Bytes[$table+6] -band 4) -shr 1)
    $width = 10 + $stringWidth
    # Tables following ManifestResource are NestedClass, GenericParam,
    # MethodSpec and GenericParamConstraint, then up to four padding bytes.
    $tail = 4*$rows[41] + (6+$stringWidth)*$rows[42] + (2+$blobWidth)*$rows[43] + 4*$rows[44]
    $first = $tableEnd - $tail - $rows[40]*$width
    $row = $first
    while ($row -ge $first-4 -and $row -ge $at) {
        if ([BitConverter]::ToUInt32($Bytes,$row) -eq 0 -and [BitConverter]::ToUInt32($Bytes,$row+4) -eq 1) { break }
        $row -= 2
    }
    if ($row -lt $at -or $row -lt $first-4) { Stop-ReleaseAudit 'invalid resource table' }
    $result = @{}
    $next = 0
    for ($i = 0; $i -lt $rows[40]; $i++) {
        $offset = [BitConverter]::ToUInt32($Bytes,$row)
        if ($offset -ne $next -or $offset+4 -gt $dataSize -or [BitConverter]::ToUInt32($Bytes,$row+4) -ne 1 -or
            [BitConverter]::ToUInt16($Bytes,$row+$width-2) -ne 0) { Stop-ReleaseAudit 'invalid or external resource' }
        $index = [BitConverter]::ToUInt16($Bytes,$row+8)
        if ($stringWidth -eq 4) { $index = [BitConverter]::ToUInt32($Bytes,$row+8) }
        $start = $names + $index
        if ($start -ge $namesEnd) { Stop-ReleaseAudit 'invalid resource name index' }
        $nul = $Image.IndexOf([char]0,$start,[Math]::Min(128,[int]($namesEnd-$start)))
        if ($nul -le $start) { Stop-ReleaseAudit 'invalid resource name' }
        $name = $Image.Substring($start,$nul-$start)
        $size = [BitConverter]::ToUInt32($Bytes,$data+$offset)
        if ($name -cnotin $expected -or $result.ContainsKey($name) -or !$size -or $size -gt 4MB -or
            $offset+4+$size -gt $dataSize) { Stop-ReleaseAudit 'unexpected or invalid embedded resource' }
        $result[$name] = $Image.Substring($data+$offset,4+$size)
        $next = ($offset+4+$size+7) -band (-8)
        $row += $width
    }
    if ($offset+4+$size -ne $dataSize) { Stop-ReleaseAudit 'unexpected trailing resource data' }
    return $result
}

function Test-ReleaseExecutable([byte[]] $Bytes) {
    if ($Bytes.Length -lt 128 -or $Bytes[0] -ne 77 -or $Bytes[1] -ne 90) {
        Stop-ReleaseAudit 'missing Windows executable header'
    }
    $offset = [BitConverter]::ToInt32($Bytes, 60)
    if ($offset -lt 64 -or $offset -gt ($Bytes.Length - 26) -or
        [BitConverter]::ToUInt32($Bytes, $offset) -ne 17744 -or
        [BitConverter]::ToUInt16($Bytes, $offset + 24) -notin @(0x10B, 0x20B)) {
        Stop-ReleaseAudit 'invalid PE header'
    }
    $image = $raw.GetString($Bytes)
    if ($image.Contains('LumaPane.skill.')) { Stop-ReleaseAudit 'obsolete skill resources in executable' }
    $version = $raw.GetString([Text.Encoding]::Unicode.GetBytes('0.2.5.0' + [char]0))
    if (!$image.Contains($version)) { Stop-ReleaseAudit 'expected executable version 0.2.5.0' }
    $resources = Read-ReleaseAssets $Bytes $image $offset
    foreach ($asset in $assets.Keys) {
        $embedded = $resources[$assets[$asset]]
        if ($asset -cin $layers) { Test-ReleaseData $asset ($raw.GetBytes($embedded.Substring(4))) }
        if ($SourceRoot -and !$embedded.Equals($reference[$asset], [StringComparison]::Ordinal)) {
            Stop-ReleaseAudit ('embedded asset differs from source: ' + $asset)
        }
    }
    Test-ReleaseFonts $image $Bytes
    $script:embeddedLicense = $resources['LumaPane.GoogleSans.OFL.txt']
    $valid = $false
    try {
        $signature = Get-AuthenticodeSignature -SourcePathOrExtension '.exe' -Content $Bytes -WarningAction SilentlyContinue
        $valid = $signature.Status -eq 'Valid'
    } catch { $valid = $false }
    if (!$valid) { Write-Warning 'LumaPane.exe is unsigned or its signature could not be verified.' }
}

function Test-ReleaseChecksums([string] $List) {
    $checked = @{}
    foreach ($line in ($List -split '\r?\n')) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^([0-9a-f]{64})[ \t]+\*?(?:\.[\\/])?(.+)$') { Stop-ReleaseAudit 'invalid SHA256SUMS syntax' }
        $hash = $Matches[1]
        $name = $Matches[2].Replace('\', '/')
        if ($name -cnotin $payload -or $checked.ContainsKey($name) -or $files[$name] -ne $hash) {
            Stop-ReleaseAudit 'unknown, repeated or mismatched checksum'
        }
        $checked[$name] = $true
    }
    if ($checked.Count -ne $payload.Count) { Stop-ReleaseAudit 'incomplete SHA256SUMS coverage' }
}

try {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PackagePath)
    $sourceCount = 0
    if ($SourceRoot) {
        $stage = 'source directory'
        Read-ReleaseSource ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SourceRoot))
    }
    $stage = 'ZIP directory'
    if ([IO.FileInfo]::new($package).Length -gt 128MB) { Stop-ReleaseAudit 'archive too large' }
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        Test-ReleaseHeaders $package
        $index = 0
        $seen = @{}
        $checksums = $null
        $embeddedLicense = $null
        $license = $null
        foreach ($entry in $archive.Entries) {
            $index++
            $stage = "ZIP entry $index"
            $name = Get-ReleaseName $entry.FullName
            if ($seen.ContainsKey($name)) { Stop-ReleaseAudit 'duplicate or case-colliding path' }
            $seen[$name] = $true
            $directory = $entry.FullName -match '[\\/]$'
            $type = ($entry.ExternalAttributes -shr 16) -band 0xF000
            if (($entry.ExternalAttributes -band 0x400) -or $type -notin @(0,0x4000,0x8000) -or
                ($directory -and ($entry.Length -ne 0 -or $type -eq 0x8000)) -or
                (!$directory -and ($type -eq 0x4000 -or ($entry.ExternalAttributes -band 0x10)))) {
                Stop-ReleaseAudit 'symlink or inconsistent entry type'
            }
            if ($directory) {
                if ($name -cnotin $directories) { Stop-ReleaseAudit 'unexpected directory' }
                continue
            }
            if ($name -cnotin $payload -and $name -cne 'SHA256SUMS') { Stop-ReleaseAudit 'unexpected package file' }
            if ($entry.Length -le 0 -or $entry.Length -gt $maximumFile -or ($name -ne 'LumaPane.exe' -and $entry.Length -gt 1MB)) {
                Stop-ReleaseAudit 'unpacked size outside expected bounds'
            }
            $data = Read-ReleaseBytes $entry
            if ($name -eq 'LumaPane.exe') { Test-ReleaseExecutable $data }
            if ($name -eq 'licenses/GoogleSans/OFL.txt') { $license = Get-ResourceBytes $data }
            Test-ReleaseData $name $data
            if ($name -eq 'SHA256SUMS') {
                $checksums = $utf8.GetString($data).TrimStart([char]0xFEFF)
                continue
            }
            $files[$name] = Get-ReleaseHash $data
            if ($SourceRoot -and $name -ne 'LumaPane.exe' -and
                !$reference[$name].Equals($raw.GetString($data), [StringComparison]::Ordinal)) {
                Stop-ReleaseAudit ('packaged document differs from source: ' + $name)
            }
        }
        $stage = 'checksum list'
        if (!$checksums -or $files.Count -ne $payload.Count) { Stop-ReleaseAudit 'required package file missing' }
        Test-ReleaseChecksums $checksums
        if (!$embeddedLicense.Equals($license, [StringComparison]::Ordinal)) { Stop-ReleaseAudit 'OFL text differs from embedded copy' }
    } finally { $archive.Dispose() }
    Write-Output ("Release audit passed. Verified {0} payload hashes. Source items scanned: {1}." -f $payload.Count, $sourceCount)
    exit 0
} catch {
    [Console]::Error.WriteLine("Release audit failed at $stage ($reason).")
    exit 1
}
