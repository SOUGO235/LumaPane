# LumaPane

**Windows 10 / 11 x64 · LumaPane 0.2.3**

[![CI](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml/badge.svg)](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/SOUGO235/LumaPane?include_prereleases&label=Release)](https://github.com/SOUGO235/LumaPane/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3159DA.svg)](LICENSE)
![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0f172a)

[简体中文](README.md) · [English guide](docs/Guide.en.md) · [Code Signing Policy](docs/CODE_SIGNING_POLICY.md) · [Security and privacy](SECURITY.md) · [Changelog](CHANGELOG.md)

<p align="center">
  <img src="assets/screenshots/hero.png" width="100%" alt="LumaPane concept showing top-right shortcuts and the wallpaper drawer on three clients" />
</p>
<p align="center"><sub>Concept illustration · Standard mode leaves the page DOM untouched · Experimental page layers add temporary styles and background elements</sub></p>

Click the top-right shortcut in **Codex, Antigravity or Claude Desktop** to choose a wallpaper from your local **Wallpaper Engine** library. Each client can have its own wallpaper and opacity. LumaPane preserves your desktop wallpaper selection and leaves client binaries unchanged.

> **[Download the 0.2.3 portable ZIP](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.3/LumaPane-0.2.3-win-x64.zip)** · [SHA-256 checksum](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.3/LumaPane-0.2.3-win-x64.zip.sha256) · [Release notes in English and Chinese](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.3)

The download above is the **v0.2.3 release**. [Automatic GPU balancing](#gpu-balance) is currently available only on the unreleased `perf/gpu-budget` development branch.

## Install 0.2.3

You'll need .NET Framework 4.8 and the Steam edition of [Wallpaper Engine](https://help.wallpaperengine.io/en/functionality/cli.html). Start the engine and verify that your downloaded wallpapers play.

### Recommended option · download the ZIP

1. Download `LumaPane-0.2.3-win-x64.zip` and the matching `.sha256` file from [the 0.2.3 release](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.3). Before updating, save your work, right-click the tray icon, choose **退出并释放壁纸** (Quit and release wallpapers) and back up `%LOCALAPPDATA%\LumaPane\settings.json` and any other configuration you need.
2. Compare the checksum using the command below. Once you trust the source, extract the entire ZIP to a new folder for that version and run **LumaPane.exe**. Published releases are currently unsigned (SHA-256 checksums are provided); if SmartScreen prompts for a browser-downloaded ZIP, verify the source and digest, then choose **More info → Run anyway**. If the ZIP lacks the license or signing details, read the [MIT license](https://github.com/SOUGO235/LumaPane/blob/main/LICENSE) and [code signing policy](https://github.com/SOUGO235/LumaPane/blob/main/docs/CODE_SIGNING_POLICY.md) on GitHub.

### One-line PowerShell command for a first installation

> **Skip this command for existing installations.** The [installer](https://github.com/SOUGO235/LumaPane/blob/main/install.ps1) and [uninstaller](https://github.com/SOUGO235/LumaPane/blob/main/uninstall.ps1) on `main` now check the target directory. Avoid the older scripts in the v0.2.2 tag. They can delete an entire directory. Run the command below only if the dedicated default path `%LOCALAPPDATA%\LumaPane\App` **does not exist yet**. Never point `-InstallDir` at a folder that contains files. The older `-Purge` option also deletes files matching `settings.json*`, which may remove capture permission revocation records.

Review the script and confirm its source first. This command checks the default path, then fetches the script from `main`. It downloads the published ZIP, verifies SHA-256, creates a Start menu shortcut and launches LumaPane.

```powershell
if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'LumaPane\App') -ErrorAction Stop) { throw 'Install path already exists.' } else { Invoke-RestMethod https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | Invoke-Expression }
```

To start LumaPane when you sign in to Windows, check **开机自动启动** (Start at login) in the tray menu.

## Optional build from source

Open Windows PowerShell 5.1 in the source root of the `v0.2.3` tag. Quit the installed version from the tray before building and launching LumaPane.

```powershell
.\build.ps1 -Test
.\build\x64\LumaPane.exe
```

## Daily use

1. Keep LumaPane running. Closing the main window leaves the app in the system tray by default. Right-click the tray icon to quit.
2. Open **Codex, Antigravity or Claude Desktop**. Click the **LumaPane icon** at the top right, choose a wallpaper in the drawer and select **应用壁纸** (Apply wallpaper). You can also double-click a card to apply it. The drawer works without installing client plugins.

- Switch between system, dark glass and light themes in the drawer header. Drag the shortcut horizontally to reposition it or scroll over it to change opacity.
- The default **Ctrl + Alt + Shift + L** shortcut pauses or resumes all window wallpapers. Optional **会议/录屏自动隐藏** (Auto-hide during meetings or recording) detects processes such as OBS, Tencent Meeting, Zoom and Teams by name. Check your screen before sharing sensitive content.
- Right-click the icon to pause, mute, open the full companion or hide the shortcut. In the full window, choose **终端窗口 → 绑定窗口** (Terminal → Bind window) and switch to your terminal within 10 seconds to bind it separately.

## Volume, mute and 4K in 0.2.3

| Where | Controls |
| --- | --- |
| Top-right drawer in all three clients | Toggle mute with the speaker in the header. Drag **音量** (Volume) and choose **4K** under **全局分辨率** (Global resolution). |
| Full companion window | Select **客户端插件** (Client plugins) to open settings. Under **播放与窗口** (Playback and windows), adjust **壁纸音量** (Wallpaper volume), **静音** (Mute) and **渲染分辨率** (Render resolution). |
| Codex and Antigravity embedded panels | Expand **Wallpaper Engine 播放** (Wallpaper Engine playback) to adjust **音量**, **静音** and **全局渲染精度** (Global render resolution). |
| Claude Code native panel | Enter a whole number in **音量 (%)** and submit, or use **−5 / +5**. Toggle **静音** and select **4K** under **渲染分辨率**. |

**Volume and mute affect all Wallpaper Engine audio, including your desktop wallpaper.** Volume ranges from 0% to 100%. Setting 0% mutes playback. Raising it unmutes playback. Mute preserves the previous level. Windows master volume and other apps stay unchanged. The Windows volume mixer may retain this setting after LumaPane exits. If no audio session is available, the status indicates that LumaPane is waiting. Play a wallpaper with sound to check the result.

**All LumaPane clients share one resolution setting.** The default is **1080p** (1920 × 1080), with a maximum of **4K** (3840 × 2160). Switching resolution reloads live wallpapers. Live page layers transfer 4K JPEG frames at 4K and 1280 × 720 JPEG frames at 720p, 1080p and 1440p. Higher resolution increases video memory, CPU and GPU load. The source and hardware determine the actual frame rate. 4K at 60 fps is not guaranteed.

<a id="gpu-balance"></a>

## Automatic GPU balancing · Unreleased

To try it, use the [source build steps](#optional-build-from-source) with the `perf/gpu-budget` branch. In the full companion window, open **客户端插件 → 播放与窗口** (Client plugins → Playback and windows). **自动平衡显卡负载** (Automatic GPU balancing) is on by default.

- All three clients share a **resolution ceiling** of up to 4K. When GPU load stays high and wallpapers account for a substantial share, LumaPane temporarily lowers the live rendering resolution. It restores one step at a time once the GPU has sustained capacity to spare. Check the current resolution in the companion or turn off balancing to keep it fixed. Changes to the rendering resolution reload live wallpapers.
- A separate option on the same page releases unused renderers after a window stays minimized or fully covered for six seconds. Wallpapers in use by other windows keep playing. A live preview stops when it stays out of view. Select **动态预览** (Live preview) to restart it.
- **Underlay** follows each window’s frame rate cap and skips redundant draws. **Page layers** stop receiving wallpaper frames when the page is hidden. Live layers transfer 4K frames while rendering at 4K and 720p frames at other resolutions.

## Display modes

| Mode | Effect | How to enable |
| --- | --- | --- |
| **Standard / Light enhancement** | Both avoid client capture. Standard opacity defaults to **36%** on Claude and **18%** elsewhere. Enhancement processes only the wallpaper. | Choose and apply a wallpaper. |
| **Wallpaper underlay** | Tries to preserve text and supports independent opacity for the main area, sidebar, top bar and input area. | Turn on **壁纸打底** in the full window and approve each client separately. |
| **Page layers (experimental)** | Places the wallpaper below text on the main page in **Codex and Antigravity**. | Fully quit the client, then select **分层启动** in the full window. |

---

<details>
<summary><strong>Embedded client panels and Claude Code Soft Glow</strong></summary>

The embedded panels are optional. In the full companion, choose **客户端插件 → 一键接入三端** (Client plugins → Connect all three) or install only the plugins you need. Restart the corresponding clients.

| Client | Embedded entry point | Notes |
| --- | --- | --- |
| **Codex** | Select **+ → LumaPane** on the right of a new local chat, or type `$`, search for `lumapane`, select `$lumapane:lumapane` and send. | For a full page, choose **客户端插件 → Codex → 打开全页** or run `.\LumaPane.exe --open-codex-panel`. |
| **Antigravity** | Select **+ → LumaPane** in the desktop side panel or **Plugins → LumaPane** in the left sidebar. | You can also enter `/lumapane` in a desktop chat. The CLI and IDE return text only. |
| **Claude Code** | Click **LumaPane 壁纸** above the prompt or enter `/lumapane`. | Run `/reload-plugins` in existing sessions. The alias is `/open_lumapane`. Embedded Code 2.1.335 uses text lists. Image-capable builds from 2.1.337 can show covers. |

**Claude Code Soft Glow**　In the desktop Code tab, select **原生柔光 · 封面配色 → 从封面取色**. This mode uses colors from a local cover to create a glass gradient. It cannot run alongside a window background. Adjust user messages, replies and glass tint separately. Confirming replaces the current session theme. Restore your previous theme manually after stopping Soft Glow.

</details>

<details>
<summary><strong>Page layers, wallpaper underlay and privacy</strong></summary>

- **Page layers** require saving your work and fully quitting the target client from the tray. Select **分层启动** in the companion and confirm. The private debugging pipe can access session content. LumaPane adds temporary styling and a background to the newly launched, signed client's main page and sends local wallpaper frames. It does not read chats, take screenshots or open debugging ports. The default is 30 fps, with 15, 24, 30, 45 and 60 available. Defaults are 28% shade, 18% conversation, 56% sidebar, 38% top bar, 54% composer and 3 px blur. Codex also has 54% user bubbles and a 56% tools pane.
- **Wallpaper underlay** is off by default and needs separate approval per app. [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture) processes the entire client window on the local GPU without saving or uploading captured frames. Try **分区调节** (main 20%, sidebar 56%, top bar 38%, input 54%) and **流畅打底 · 60 帧**. Turn it off before handling sensitive content or sharing your screen.
- Web wallpapers and their presets may run scripts, access the network or play audio and require manual confirmation each run. Application wallpapers are never executed.
- See the [English guide](docs/Guide.en.md) and [Security and privacy](SECURITY.md) for details and troubleshooting.

</details>

<details>
<summary><strong>Update, uninstall, SHA-256 check, CLI & build from source</strong></summary>

**Before updating or uninstalling**　Save your work, quit the affected clients and back up any configuration you want to keep. Before uninstalling, remove optional plugins from the companion first and use **撤销授权** (Revoke access) as needed. Right-click the LumaPane tray icon and select **退出并释放壁纸** (Quit and release wallpapers). The scripts in the v0.2.2 tag can remove entire directories. For existing installations, extract the new ZIP separately or review the scripts from `main` below. After starting the new version, select **更新** (Update) for each plugin under **客户端插件**.

**Local scripts on `main`**　From the `main` source root, run `.\install.ps1` to install a published ZIP. The installer downloads release binaries without building from source. Run `.\uninstall.ps1` to remove a verified installation. Both scripts use the dedicated default directory and apply the following checks.

- New installations need a local, dedicated path that does not exist yet. Even an existing empty folder is rejected. Updates and uninstalls require a complete, unmodified release with all files matching `SHA256SUMS`. Missing or extra files, links and locked files can block the operation. Preserve the folder and check the message.
- Uninstalling preserves your settings by default. Only a verified default installation accepts `-Purge`. It removes only recognized `settings.json` and `settings.json.bak` files from the settings directory. It preserves `.revoked` permission markers and other files.

**Verify the published ZIP**　Run this in the download folder and compare the result with the corresponding `.sha256` file.

```powershell
Get-FileHash .\LumaPane-0.2.3-win-x64.zip -Algorithm SHA256
```

**Command line**　Run from the app directory. Valid targets are `claude`, `antigravity`, `codex` and `terminal`.

| Command | Effect |
| --- | --- |
| `.\LumaPane.exe` | Open the companion window |
| `.\LumaPane.exe --resident` | Start silently in the system tray |
| `.\LumaPane.exe --open-codex-panel` | Open the full LumaPane page in Codex |
| `.\LumaPane.exe --app codex` | Open with a target selected |
| `.\LumaPane.exe --pause` / `--resume` | Pause or resume all backgrounds |
| `.\LumaPane.exe --clear codex` / `--clear all` | Clear one or all selections |
| `.\LumaPane.exe --exit` | Quit and release all overlays |

**Build and test 0.2.3 locally**　Run these commands in Windows PowerShell 5.1 from the source root. The ZIP below is a local build artifact.

```powershell
.\build.ps1 -Test
.\build.ps1 -DesktopTests -UiTests
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.3-win-x64.zip -SourceRoot .
.\tests\Test-Install.ps1
```

Optional tests include `-EngineTests`, `-LightTests`, `-ClientTests`, `-TerminalTests`, `-BaseTests` (only with explicit permission) and the offline checks `python -B tools\CheckLayers.py` and `python -B tools\CheckPanelRegions.py`.

</details>

## Acknowledgments and font

- Page layers draw inspiration from [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)). LumaPane implements them independently without reusing its code.
- Google Sans © 2025 The Google Sans Project Authors is embedded under the [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt). See **Google Sans 字体许可** in settings or `licenses/GoogleSans/OFL.txt`.
- LumaPane is an independent, unofficial tool. The package excludes Wallpaper Engine and Workshop wallpapers.
