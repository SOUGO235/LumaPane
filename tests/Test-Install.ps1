#Requires -Version 5.1
# Offline, disposable harness. No admin rights, live registry, live shortcut,
# process launch, installed application, credentials, or network access.
[CmdletBinding()]
param(
    [string]$Zip = '',
    [string]$PreviousZip = ''
)
& {
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
$here = [IO.Path]::GetDirectoryName($PSScriptRoot)
if (!$Zip) { $Zip = [IO.Path]::Combine($here,'dist\LumaPane-0.2.6-win-x64.zip') }
$zipPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Zip)
$zipName = [IO.Path]::GetFileName($zipPath)
if ($zipName -notmatch '^LumaPane-([0-9]+\.[0-9]+\.[0-9]+)-win-x64\.zip$') { throw 'Expected an offline release archive.' }
$number = $Matches[1]
$payload = [IO.File]::ReadAllBytes($zipPath)
$setup = [IO.File]::ReadAllText([IO.Path]::Combine($here,'install.ps1'))
$remove = [IO.File]::ReadAllText([IO.Path]::Combine($here,'uninstall.ps1'))
$src = $setup + [char]10 + $remove
if ($src -match '(?i)-Recurse|Remove-Item\b|Set-ItemProperty|::CurrentUser|::Start\(|&\s*\$|UseShellExecute') { throw 'Review unexpected side effects before testing.' }
foreach ($script in $setup,$remove) {
    [void][scriptblock]::Create($script)
    $first = $script.IndexOf('# Keep this block identical')
    $last = $script.IndexOf('$backup =')
    if ($first -lt 0 -or $last -lt $first) { throw 'Shared block missing.' }
    $test = $script.Substring($first,$last-$first)
    if ($script -ceq $setup) { $shared = $test }
    elseif ($shared -cne $test) { throw 'Shared checks differ between scripts.' }
}
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ($temp -notmatch '^[a-z]:\\' -or [IO.DriveInfo]::new($temp.Substring(0,3)).DriveType -eq 'Network' -or
    ($temp + '\').StartsWith($here + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Use a local temp directory outside the repository.' }
for ($p = $temp; $p; $p = [IO.Path]::GetDirectoryName($p)) {
    if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked test parent.' }
}
$fixture = [IO.Path]::Combine($temp,'lp-test-' + [Guid]::NewGuid().ToString('N'))
if ($fixture.Length -gt 150) { throw 'Use a shorter local temp directory.' }
if ([IO.Directory]::Exists($fixture) -or [IO.File]::Exists($fixture)) { throw 'Unexpected test collision.' }
[void][IO.Directory]::CreateDirectory($fixture)
$oldLocal = $env:LOCALAPPDATA
$oldRoam = $env:APPDATA
$localRoot = [IO.Path]::Combine($fixture,'L')
$roamRoot = [IO.Path]::Combine($fixture,'R')
$settingsRoot = [IO.Path]::Combine($localRoot,'LumaPane')
$target = [IO.Path]::Combine($settingsRoot,'App')
$menuRoot = [IO.Path]::Combine($roamRoot,'Microsoft\Windows\Start Menu\Programs')
$shortcut = [IO.Path]::Combine($menuRoot,'LumaPane.lnk')
$autorun = '"'+$target+'\LumaPane.exe" --resident'
$sentinel = [IO.Path]::Combine($fixture,'other')
$reg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$mock = [pscustomobject]@{ KeyExists = $false; Value = $null; Launches = 0; Calls = 0; Writes = 0; Checks = 0; Corrupt = $false; Data = $payload }
$mock | Add-Member -MemberType ScriptMethod -Name GetValue -Value { param($Name,$Fallback,$Kind) return $this.Value }
$mock | Add-Member -MemberType ScriptMethod -Name GetValueKind -Value { param($Name) return 'String' }

function Test-LumaAssertion([bool]$Ok,[string]$What) {
    if (!$Ok) { throw "Failed: $What" }
    $mock.Checks++
}
function Test-LumaRefusal([scriptblock]$Action,[string]$Expected='.') {
    try { & $Action } catch {
        if ($_.Exception.Message -notmatch $Expected) { throw }
        $mock.Checks++
        return
    }
    throw 'A negative test unexpectedly succeeded.'
}
function Confirm-LumaTestPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (!$full.StartsWith($fixture + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Outside disposable fixture.' }
}
function Clear-LumaTestFixture {
    # Only the exact mock artifacts left after a successful run. Never recurse.
    $items = @{
        $untouched = 'ordinary content'
        ($sentinel+'\LumaPane.exe') = 'not executable'
        ($fixture+'\kept.txt') = 'keep'
        ($fixture+'\shared.md') = $saved
        ($fixture+'\shared-copy.md') = $saved
        ($config+'.codex.revoked') = 'leave revocation markers alone'
        ($config+'.notes') = 'private user notes'
        $shortcut = $foreign
    }
    $dirs = @($menuRoot,$settingsRoot,$sentinel,$fixture)
    foreach ($start in $dirs) {
        Confirm-LumaTestPath ([IO.Path]::Combine($start,'check'))
        for ($dir=$start; $dir; $dir=[IO.Path]::GetDirectoryName($dir)) {
            if ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint) { throw 'Changed test directory.' }
        }
    }
    $junction = Microsoft.PowerShell.Management\Get-Item -LiteralPath $viaLink -Force
    if ($junction.LinkType -ne 'Junction' -or $sentinel -notin $junction.Target) { throw 'Changed test junction.' }
    [IO.Directory]::Delete($viaLink,$false)
    foreach ($path in $items.Keys) {
        Confirm-LumaTestPath $path
        if ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) { throw 'Changed test file.' }
        $bytes = $items[$path]
        if ($bytes -is [string]) { $bytes = [Text.Encoding]::UTF8.GetBytes($bytes) }
        if ((Get-LumaTestHash ([IO.File]::ReadAllBytes($path))) -ne (Get-LumaTestHash $bytes)) { throw 'Changed test contents.' }
        [IO.File]::Delete($path)
    }
    foreach ($start in $dirs) {
        for ($dir=$start; $dir -ne $fixture; $dir=[IO.Path]::GetDirectoryName($dir)) {
            Confirm-LumaTestPath $dir
            [IO.Directory]::Delete($dir,$false)
        }
    }
    [IO.Directory]::Delete($fixture,$false)
}
function Get-LumaTestHash([byte[]]$Data) {
    $stream = [IO.MemoryStream]::new($Data,$false)
    try { return (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant() }
    finally { $stream.Dispose() }
}
# A refreshed release can carry the same version number. Check each
# installed executable against the exact ZIP the mock served for that step.
function Test-LumaInstalledImage([byte[]]$Data) {
    $memory = [IO.MemoryStream]::new($Data,$false)
    try {
        $archive = [IO.Compression.ZipArchive]::new($memory,'Read')
        try {
            $source = $archive.GetEntry('LumaPane.exe').Open()
            try { $expected = (Get-FileHash -InputStream $source -Algorithm SHA256).Hash }
            finally { $source.Dispose() }
        } finally { $archive.Dispose() }
    } finally { $memory.Dispose() }
    $actual = (Get-FileHash -LiteralPath ($target+'\LumaPane.exe') -Algorithm SHA256).Hash
    Test-LumaAssertion ($expected -eq $actual) 'installed executable matches release bytes'
}
function Invoke-RestMethod($Uri,$Headers,[switch]$UseBasicParsing) {
    $mock.Calls++
    [pscustomobject]@{ draft = $false; tag_name = "v$number"; assets = @(
        [pscustomobject]@{ name = $zipName },[pscustomobject]@{ name = $zipName+'.sha256' }) }
}
function Invoke-WebRequest($Uri,$Headers,[switch]$UseBasicParsing) {
    $bytes = $mock.Data
    if ($Uri.EndsWith('.sha256')) {
        $hex = Get-LumaTestHash $bytes
        if ($mock.Corrupt) { $hex = '0' * 64 }
        $bytes = [Text.Encoding]::ASCII.GetBytes($hex + '  ' + $zipName + [char]10)
    }
    [pscustomobject]@{ RawContentStream = [IO.MemoryStream]::new($bytes,$false) }
}
function Start-Process($FilePath,$WorkingDirectory) {
    Confirm-LumaTestPath $FilePath
    if ($FilePath -ne ($target+'\LumaPane.exe') -or $WorkingDirectory -ne $target) { throw 'Unexpected launch.' }
    $mock.Launches++
}
function Test-Path($LiteralPath) {
    if ($LiteralPath -ne $reg) { throw 'Unexpected registry path.' }
    return $mock.KeyExists
}
function Get-Item($LiteralPath,[switch]$Force) {
    if ($LiteralPath -eq $reg) { return $mock }
    Confirm-LumaTestPath $LiteralPath
    Microsoft.PowerShell.Management\Get-Item -LiteralPath $LiteralPath -Force
}
function New-Item($Path) {
    if ($Path -ne $reg -or $mock.KeyExists) { throw 'Unexpected registry key creation.' }
    $mock.KeyExists = $true
}
function New-ItemProperty($LiteralPath,$Name,$PropertyType,$Value) {
    if (!$mock.KeyExists -or $LiteralPath -ne $reg -or $Name -ne 'LumaPane' -or $PropertyType -ne 'String' -or $null -ne $mock.Value) { throw 'Unexpected registry write.' }
    $mock.Value = $Value
    $mock.Writes++
}
function Remove-ItemProperty($LiteralPath,$Name) {
    if ($LiteralPath -ne $reg -or $Name -ne 'LumaPane') { throw 'Unexpected registry delete.' }
    $mock.Value = $null
    $mock.Writes++
}
function New-Object($ComObject) {
    if ($ComObject -ne 'WScript.Shell') { throw 'Unexpected COM request.' }
    $shell = [pscustomobject]@{}
    $shell | Add-Member -MemberType ScriptMethod -Name CreateShortcut -Value {
        param([string]$Path)
        Confirm-LumaTestPath $Path
        if ([IO.File]::Exists($Path)) { return ([IO.File]::ReadAllText($Path) | ConvertFrom-Json) }
        $link = [pscustomobject]@{ Path=$Path; TargetPath=''; Arguments=''; WorkingDirectory=''; Description=''; IconLocation='' }
        $link | Add-Member -MemberType ScriptMethod -Name Save -Value {
            Confirm-LumaTestPath $this.Path
            [IO.File]::WriteAllText($this.Path,($this | ConvertTo-Json -Compress))
        }
        return $link
    }
    return $shell
}
function Get-LumaModifiedZip([string]$Mode) {
    $memory = [IO.MemoryStream]::new()
    $memory.Write($payload,0,$payload.Length)
    $memory.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($memory,'Update',$true)
    try {
        if ($Mode -eq 'traversal') {
            $archive.GetEntry('README.md').Delete()
            $entry = $archive.CreateEntry('../other/preserve.txt')
            $stream = $entry.Open()
            try { $stream.WriteByte(65) } finally { $stream.Dispose() }
        } else {
            $stream = $archive.GetEntry('README.md').Open()
            try { $stream.WriteByte(65) } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    return ,$memory.ToArray()
}

try {
    $env:LOCALAPPDATA = $localRoot
    $env:APPDATA = $roamRoot
    [void][IO.Directory]::CreateDirectory($menuRoot)
    [void][IO.Directory]::CreateDirectory($sentinel)
    $untouched = $sentinel + '\preserve.txt'
    [IO.File]::WriteAllText($untouched,'ordinary content')
    [IO.File]::WriteAllText($sentinel+'\LumaPane.exe','not executable')
    $i = [scriptblock]::Create($setup)
    $u = [scriptblock]::Create($remove)
    Test-LumaRefusal { & $i -InstallDir $sentinel -NoLaunch } 'intact LumaPane release'
    Test-LumaRefusal { & $u -InstallDir $sentinel } 'intact LumaPane release'
    Test-LumaRefusal { & $i -InstallDir ($sentinel+'\..\other') -NoLaunch } 'unsafe'
    Test-LumaRefusal { & $u -InstallDir ($fixture+'\file:alternate') } 'unsafe'
    Test-LumaRefusal { & $i -InstallDir '.\somewhere' -NoLaunch } 'unsafe'
    Test-LumaAssertion ($mock.Calls -eq 0 -and $mock.Writes -eq 0) 'preflight rejection before network or integration'
    $viaLink = $fixture + '\linked'
    [void](Microsoft.PowerShell.Management\New-Item -ItemType Junction -Path $viaLink -Target $sentinel)
    Test-LumaRefusal { & $i -InstallDir ($viaLink + '\App') -NoLaunch } 'linked'
    Test-LumaRefusal { & $u -InstallDir $viaLink } 'linked'
    Test-LumaAssertion (![IO.Directory]::Exists($sentinel+'\App')) 'linked ancestor untouched'

    # Simulate the documented one-liner on an isolated profile. Launch is intercepted.
    if ($PreviousZip) {
        $zipName = [IO.Path]::GetFileName($PreviousZip)
        if ($zipName -notmatch '^LumaPane-([0-9]+\.[0-9]+\.[0-9]+)-win-x64\.zip$') { throw 'Expected a previous offline release archive.' }
        $number = $Matches[1]
        $mock.Data = [IO.File]::ReadAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PreviousZip))
    }
    & { $setup | Invoke-Expression } 6>$null
    if ($PreviousZip) {
        Test-LumaAssertion ([Diagnostics.FileVersionInfo]::GetVersionInfo($target+'\LumaPane.exe').ProductVersion -eq $number) 'previous version verified'
        Test-LumaInstalledImage $mock.Data
        $zipName = [IO.Path]::GetFileName($zipPath)
        $number = $zipName -replace '^LumaPane-|-win-x64\.zip$',''
        $mock.Data = $payload
    }
    Test-LumaAssertion ($mock.Launches -eq 1 -and $mock.Writes -eq 0) 'one-line installation'
    Test-LumaAssertion ([IO.File]::Exists($shortcut) -and [IO.File]::Exists($target+'\SHA256SUMS')) 'fake shortcut and verified payload'
    & $i -NoLaunch -Version ('v' + $number) -AutoStart 6>$null
    Test-LumaAssertion ($mock.Launches -eq 1 -and $mock.Value -eq $autorun) 'versioned update and login opt-in'
    Test-LumaAssertion ([Diagnostics.FileVersionInfo]::GetVersionInfo($target+'\LumaPane.exe').ProductVersion -eq $number) 'installed version verified'
    Test-LumaInstalledImage $payload
    $baseline = Get-LumaTestHash ([IO.File]::ReadAllBytes($target+'\SHA256SUMS'))
    $mock.Corrupt = $true
    Test-LumaRefusal { & $i -NoLaunch } 'SHA-256 mismatch'
    $mock.Corrupt = $false
    foreach ($mode in 'traversal','bad-inner') {
        $mock.Data = Get-LumaModifiedZip $mode
        Test-LumaRefusal { & $i -NoLaunch } 'intact LumaPane release'
    }
    $mock.Data = $payload
    Test-LumaAssertion ([IO.Directory]::GetDirectories($settingsRoot,'.lp-next-*').Length -eq 0) 'invalid release rejected before staging'
    $mark = '[IO.Directory]::Move($stage,$InstallDir)'
    if (!$setup.Contains($mark)) { throw 'Promotion marker missing.' }
    $fault = [scriptblock]::Create($setup.Replace($mark,"throw 'Simulated promotion fault'"))
    Test-LumaRefusal { & $fault -NoLaunch } 'Simulated promotion fault'
    Test-LumaAssertion (($baseline -eq (Get-LumaTestHash ([IO.File]::ReadAllBytes($target+'\SHA256SUMS')))) -and
        [IO.Directory]::GetDirectories($settingsRoot,'.lp-prior-*').Length -eq 0) 'old tree restored after failed promotion'
    $hold = [IO.File]::Open($target+'\LumaPane.exe','Open','Read','Read')
    try { Test-LumaRefusal { & $i -NoLaunch } 'unlocked' } finally { $hold.Dispose() }
    $hold = [IO.File]::Open($target+'\CHANGELOG.md','Open','Read','Read')
    try { Test-LumaRefusal { & $u } 'unlocked' } finally { $hold.Dispose() }
    Test-LumaAssertion ([IO.File]::Exists($target+'\LumaPane.exe')) 'locked ancillary file prevents partial removal'
    $extra = $target+'\docs\unrelated.txt'
    [IO.File]::WriteAllText($extra,'keep')
    Test-LumaRefusal { & $i -NoLaunch } 'intact LumaPane release'
    Test-LumaRefusal { & $u } 'intact LumaPane release'
    Test-LumaAssertion ([IO.File]::ReadAllText($extra) -eq 'keep') 'unexpected file retained'
    [IO.File]::Move($extra,$fixture+'\kept.txt')
    $readme = $target+'\README.md'
    $saved = [IO.File]::ReadAllBytes($readme)
    [IO.File]::AppendAllText($readme,'local changes')
    Test-LumaRefusal { & $u } 'intact LumaPane release'
    Test-LumaRefusal { & $i -NoLaunch } 'intact LumaPane release'
    [IO.File]::WriteAllBytes($readme,$saved)

    [void](Microsoft.PowerShell.Management\New-Item -ItemType HardLink -Path ($fixture+'\shared.md') -Target $readme)
    Test-LumaRefusal { & $u } 'linked'
    Test-LumaRefusal { & $i -NoLaunch } 'linked'
    [IO.File]::Move($readme,$fixture+'\shared-copy.md')
    [IO.File]::WriteAllBytes($readme,$saved)
    $config = $settingsRoot+'\settings.json'
    [IO.File]::WriteAllText($config,'{}')
    Test-LumaRefusal { & $u -Purge } 'Unrecognized settings'
    Test-LumaAssertion ([IO.File]::Exists($config) -and [IO.File]::Exists($target+'\LumaPane.exe')) 'unknown settings retained'
    & { $remove | Invoke-Expression } 6>$null
    Test-LumaAssertion (![IO.Directory]::Exists($target) -and $null -eq $mock.Value -and ![IO.File]::Exists($shortcut)) 'one-line uninstall removes matching integrations'
    Test-LumaAssertion ([IO.File]::Exists($config)) 'default uninstall preserves settings'
    & $u -Purge 6>$null
    Test-LumaAssertion ([IO.File]::Exists($config) -and $mock.Writes -eq 2) 'no installation means no purge or integration change'

    $mock.Value = '"Other.exe" --resident'
    $foreign = '{"TargetPath":"Other.exe","Arguments":"","WorkingDirectory":"","Description":"","IconLocation":""}'
    [IO.File]::WriteAllText($shortcut,$foreign)
    & $i -AutoStart -NoLaunch 3>$null 6>$null
    Test-LumaAssertion ($mock.Value -eq '"Other.exe" --resident' -and [IO.File]::ReadAllText($shortcut) -eq $foreign) 'existing integrations not overwritten'
    $profile = @{Enabled=$false;BaseAllowed=$false;Project=''}
    $data = @{Profiles=@{codex=$profile;claude=$profile;antigravity=$profile;terminal=$profile}}
    [IO.File]::WriteAllText($config,($data | ConvertTo-Json -Depth 4))
    [IO.File]::WriteAllText($config+'.bak','invalid JSON')
    Test-LumaRefusal { & $u -Purge } 'Unrecognized settings'
    Test-LumaAssertion ([IO.File]::Exists($config) -and [IO.File]::ReadAllText($config+'.bak') -eq 'invalid JSON') 'unknown backup blocks purge before changing the primary'
    [IO.File]::Copy($config,$config+'.bak',$true)
    [IO.File]::WriteAllText($config+'.codex.revoked','leave revocation markers alone')
    [IO.File]::WriteAllText($config+'.notes','private user notes')
    $custom = [IO.Path]::Combine($fixture,'custom')
    [IO.Directory]::Move($target,$custom)
    Test-LumaRefusal { & $u -Purge -InstallDir $custom } 'default installation'
    Test-LumaAssertion ([IO.File]::Exists($config) -and [IO.File]::Exists($custom+'\LumaPane.exe')) 'custom uninstall cannot purge shared settings'
    [IO.Directory]::Move($custom,$target)
    & $u -Purge 6>$null
    Test-LumaAssertion (![IO.File]::Exists($config) -and ![IO.File]::Exists($config+'.bak')) 'purge validated settings only'
    Test-LumaAssertion ([IO.File]::Exists($config+'.codex.revoked') -and [IO.File]::Exists($config+'.notes')) 'purge avoids wildcards and preserves revocations'
    Test-LumaAssertion ($mock.Value -eq '"Other.exe" --resident' -and [IO.File]::ReadAllText($shortcut) -eq $foreign -and $mock.Writes -eq 2) 'uninstall preserves unrelated integrations'
    Test-LumaAssertion ([IO.File]::ReadAllText($untouched) -eq 'ordinary content' -and [IO.File]::ReadAllText($sentinel+'\LumaPane.exe') -eq 'not executable') 'unrelated sentinels remain unchanged'
    Clear-LumaTestFixture
    Test-LumaAssertion (![IO.Directory]::Exists($fixture)) 'temporary fixture removed'
    Write-Host ("PASS: {0} checks in PowerShell {1}. No network, COM, registry or executable calls." -f $mock.Checks,$PSVersionTable.PSVersion)
} finally {
    $env:LOCALAPPDATA = $oldLocal
    $env:APPDATA = $oldRoam
}
}
