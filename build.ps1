#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet("x64","x86")][string]$Platform = "x64",
    [switch]$Test,
    [switch]$DesktopTests,
    [switch]$EngineTests,
    [switch]$GpuTests,
    [switch]$LightTests,
    [switch]$BaseTests,
    [switch]$ClientTests,
    [switch]$TerminalTests,
    [switch]$UiTests
)
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
    $net = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319"
    if (!(Test-Path -LiteralPath "$net\csc.exe")) { $net = Join-Path $env:SystemRoot "Microsoft.NET\Framework\v4.0.30319" }
    $compiler = Join-Path $net 'csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires .NET Framework 4.8 with the Windows C# compiler.' }
    $out = Join-Path $PSScriptRoot "build\$Platform"
    [void][IO.Directory]::CreateDirectory($out)
    $refs = @('/nologo','/langversion:5',"/platform:$Platform",'/codepage:65001','/optimize+','/warn:4','/warnaserror+',
              "/lib:$net\WPF",'/r:PresentationFramework.dll','/r:PresentationCore.dll','/r:WindowsBase.dll',
              '/r:System.Xaml.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',
              '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Runtime.Serialization.dll')
    & $compiler @refs "/out:$out\MakeIcon.exe" tools\MakeIcon.cs
    if ($LASTEXITCODE) { throw 'Icon compiler failed.' }
    & "$out\MakeIcon.exe" "$out\LumaPane.ico" "$out\LumaPane.g.resources"
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $res = @('/win32manifest:app.manifest',"/win32icon:$out\LumaPane.ico",
        '/resource:src\Window.xaml,LumaPane.Window.xaml',
        '/resource:assets\fonts\GoogleSans-Latin.woff2,LumaPane.GoogleSans.woff2',
        '/resource:assets\fonts\OFL.txt,LumaPane.GoogleSans.OFL.txt',
        '/resource:src\Picker.html,LumaPane.Picker.html',
        '/resource:src\CodexLayer.css,LumaPane.CodexLayer.css',
        '/resource:src\AntigravityLayer.css,LumaPane.AntigravityLayer.css',
        '/resource:src\CodexLayer.js,LumaPane.CodexLayer.js',
        '/resource:clients\claude\.claude-plugin\plugin.json,LumaPane.claude..claude-plugin.plugin.json',
        '/resource:clients\claude\hooks\hooks.json,LumaPane.claude.hooks.hooks.json',
        '/resource:clients\claude\hooks\register.js,LumaPane.claude.hooks.register.js',
        '/resource:clients\deepseek\package.json,LumaPane.deepseek.package.json',
        '/resource:clients\deepseek\cordis.patch.yml,LumaPane.deepseek.cordis.patch.yml',
        '/resource:clients\deepseek\index.js,LumaPane.deepseek.index.js',
        '/resource:clients\deepseek\client.js,LumaPane.deepseek.client.js',
        '/resource:clients\antigravity\plugin.json,LumaPane.antigravity.plugin.json',
        '/resource:clients\antigravity\skills\lumapane\SKILL.md,LumaPane.antigravity.skills.lumapane.SKILL.md',
        '/resource:clients\codex\plugins\lumapane\.codex-plugin\plugin.json,LumaPane.codex.plugin.json',
        '/resource:clients\codex\plugins\lumapane\skills\lumapane\SKILL.md,LumaPane.codex.SKILL.md')
    & $compiler @refs @res "/resource:$out\LumaPane.g.resources,LumaPane.g.resources" /target:winexe /main:LumaPane.Program "/out:$out\LumaPane.exe" 'src\*.cs'
    if ($LASTEXITCODE) { throw 'Application build failed.' }
    Write-Host "Built build\$Platform\LumaPane.exe"
    if ($Test -or $DesktopTests -or $EngineTests -or $GpuTests -or $LightTests -or $BaseTests -or $ClientTests -or $TerminalTests -or $UiTests) {
        $runner = Join-Path $out 'LumaPane.Tests.exe'
        & $compiler @refs @res "/resource:$out\LumaPane.g.resources,LumaPane.Tests.g.resources" /define:LUMAPANE_TESTS /target:exe /main:LumaPane.Tests.Runner "/out:$runner" 'src\*.cs' 'tests\*.cs'
        if ($LASTEXITCODE) { throw 'Test build failed.' }
        function Invoke-LumaSuite([string]$Suite,[string]$Clip='') {
            if ($Clip) { & $runner $Suite $Clip } else { & $runner $Suite }
            if ($LASTEXITCODE) { throw "Test failure in $Suite." }
        }
        Invoke-LumaSuite '--offline'
        if ($GpuTests) { Invoke-LumaSuite '--gpu-tests' }
        if ($DesktopTests) { Invoke-LumaSuite '--desktop-tests' }
        if ($EngineTests) {
            $clip = ''
            if (Get-Command ffmpeg.exe -ErrorAction SilentlyContinue) {
                $clip = Join-Path $out 'silent-fixture.mp4'
                & ffmpeg.exe -nostdin -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=640x360:rate=25' -an -c:v libx264 -pix_fmt yuv420p -t 4 $clip
                if ($LASTEXITCODE) { throw 'Unable to generate a silent test pattern.' }
            }
            Invoke-LumaSuite '--engine-tests' $clip
        }
        if ($ClientTests) { Invoke-LumaSuite '--client-tests' }
        if ($LightTests) { Invoke-LumaSuite '--light-tests' }
        if ($BaseTests) { Invoke-LumaSuite '--base-tests' }
        if ($TerminalTests) { Invoke-LumaSuite '--terminal-tests' }
        if ($UiTests) { Invoke-LumaSuite '--ui-tests' }
    }
}
finally { Pop-Location }
