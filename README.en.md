# LumaPane

**Windows 10 / 11 x64 · v0.2.6**

[![CI](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml/badge.svg)](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/SOUGO235/LumaPane?label=Release)](https://github.com/SOUGO235/LumaPane/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3159DA.svg)](LICENSE)
![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0f172a)

[简体中文](README.md) · [English guide](docs/Guide.en.md) · [Code Signing Policy](docs/CODE_SIGNING_POLICY.md) · [Security and privacy](SECURITY.md) · [Changelog](CHANGELOG.md)

<p align="center">
  <img src="assets/screenshots/reading-layout.svg" width="100%" alt="LumaPane reading layout for Codex, Claude Code, Antigravity and DeepSeek Harness with separate sidebars, conversation and input" />
</p>
<p align="center"><sub>Reading layout diagram · Adjust the six regions in each client independently</sub></p>

Click the top-right shortcut in **Codex, Antigravity, Claude Desktop or DeepSeek Harness** to choose a wallpaper from your local **Wallpaper Engine** library. Each client can have its own wallpaper and opacity. LumaPane preserves your desktop wallpaper selection and leaves client binaries unchanged.

**0.2.6 high-refresh revision R4** · [Smoother scrolling and clearer labels](#standard-text), [independent left and bottom gradients](#reading-layout) and adaptive contrast with or without a custom color. The companion can request a borderless Windows capture session per client.

R4 improves the legibility of tool status lines, metric labels and bold text across all four clients. It reduces dark patches on profile cards and narrow composers with attachments. Hidden and minimized panels suspend layout and keep their state when reopened.

If you already have 0.2.6, download the ZIP and checksum again, then update the companion and client plugins. Look for **0.2.6 高刷修订版 R4** at the bottom of Settings.

**[DeepSeek Harness for Windows](clients/deepseek/README.md#english)** · After the first run, fully quit Harness. In LumaPane choose **客户端插件 → DeepSeek Harness → 安装** or **更新**. Reopen Harness and click **LumaPane** above Settings in its sidebar. The top-right drawer works on its own.

> **[Download the 0.2.6 portable ZIP](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.6/LumaPane-0.2.6-win-x64.zip)** · [SHA-256 checksum](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.6/LumaPane-0.2.6-win-x64.zip.sha256) · [Release notes in English and Chinese](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6)

[Automatic GPU balancing](#gpu-balance) keeps your 4K preference while temporarily lowering wallpaper resolution under sustained load. Quality returns in steps when capacity is available. Fully covered windows can sleep, too.

## Install 0.2.6

You'll need .NET Framework 4.8 and the Steam edition of [Wallpaper Engine](https://help.wallpaperengine.io/en/functionality/cli.html). Start the engine and verify that your downloaded wallpapers play.

### Recommended option · download the ZIP

1. Download `LumaPane-0.2.6-win-x64.zip` and the matching `.sha256` file from [the 0.2.6 release](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6). Before updating, save your work, right-click the tray icon, choose **退出并释放壁纸** (Quit and release wallpapers) and back up `%LOCALAPPDATA%\LumaPane\settings.json` and any other configuration you need.
2. Compare the checksum using the command below. Once you trust the source, extract the entire ZIP to a new folder for that version and run **LumaPane.exe**. Published releases are currently unsigned (SHA-256 checksums are provided); if SmartScreen prompts for a browser-downloaded ZIP, verify the source and digest, then choose **More info → Run anyway**. If the ZIP lacks the license or signing details, read the [MIT license](https://github.com/SOUGO235/LumaPane/blob/main/LICENSE) and [code signing policy](https://github.com/SOUGO235/LumaPane/blob/main/docs/CODE_SIGNING_POLICY.md) on GitHub.

### One-line PowerShell command for a first installation

> **Skip this command for existing installations.** The [installer](https://github.com/SOUGO235/LumaPane/blob/main/install.ps1) and [uninstaller](https://github.com/SOUGO235/LumaPane/blob/main/uninstall.ps1) on `main` now check the target directory. Avoid the older scripts in the v0.2.2 tag. They can delete an entire directory. Run the command below only if the dedicated default path `%LOCALAPPDATA%\LumaPane\App` **does not exist yet**. Never point `-InstallDir` at a folder that contains files. The older `-Purge` option also deletes files matching `settings.json*`, which may remove capture permission revocation records.

Review the script and confirm its source first. This command checks the default path, then fetches the script from `main`. It downloads the published ZIP, verifies SHA-256, creates a Start menu shortcut and launches LumaPane.

```powershell
if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'LumaPane\App') -ErrorAction Stop) { throw 'Install path already exists.' } else { Invoke-RestMethod https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | Invoke-Expression }
```

To start LumaPane when you sign in to Windows, check **开机自动启动** (Start at login) in the tray menu.

## Optional build from source

Open Windows PowerShell 5.1 in the source root of the `v0.2.6` tag. Quit the installed version from the tray before building and launching LumaPane.

```powershell
.\build.ps1 -Test
.\build\x64\LumaPane.exe
```

## Daily use

1. Keep LumaPane running. Closing the main window leaves the app in the system tray by default. Right-click the tray icon to quit.
2. Open **Codex, Antigravity, Claude Desktop or DeepSeek Harness**. Click the **LumaPane icon** at the top right, choose a wallpaper in the drawer and select **应用壁纸** (Apply wallpaper). You can also double-click a card to apply it. The drawer works without installing client plugins.

- Switch between system, dark glass and light themes in the drawer header. Drag the shortcut horizontally to reposition it or scroll over it to change opacity.
- The default **Ctrl + Alt + Shift + L** shortcut pauses or resumes all window wallpapers. Optional **会议/录屏自动隐藏** (Auto-hide during meetings or recording) detects processes such as OBS, Tencent Meeting, Zoom and Teams by name. Check your screen before sharing sensitive content.
- Right-click the icon to pause, mute, open the full companion or hide the shortcut. In the full window, choose **终端窗口 → 绑定窗口** (Terminal → Bind window) and switch to your terminal within 10 seconds to bind it separately.

## Volume, mute and 4K

| Where | Controls |
| --- | --- |
| Top-right drawer in all four clients | Toggle mute with the speaker in the header. Drag **音量** (Volume) and choose **4K** under **画质上限** (Quality limit). Hover over the label to see the current resolution. |
| Full companion window | Select **客户端插件** (Client plugins) to open settings. Under **播放与窗口** (Playback and windows), adjust **壁纸音量** (Wallpaper volume), **静音** (Mute) and **渲染分辨率** (Render resolution). |
| Codex, Antigravity and DeepSeek embedded panels | Expand **Wallpaper Engine 播放** (Wallpaper Engine playback) to adjust **音量**, **静音** and **全局画质上限** (Global quality limit). |
| Claude Code native panel | Enter a whole number in **音量 (%)** and submit, or use **−5 / +5**. Toggle **静音** and select **4K** under **画质上限**. |

**Volume and mute affect all Wallpaper Engine audio, including your desktop wallpaper.** Volume ranges from 0% to 100%. Setting 0% mutes playback. Raising it unmutes playback. Mute preserves the previous level. Windows master volume and other apps stay unchanged. The Windows volume mixer may retain this setting after LumaPane exits. If no audio session is available, the status indicates that LumaPane is waiting. Play a wallpaper with sound to check the result.

**All clients share one resolution limit.** New configurations default to **1080p** (1920 × 1080) and support up to **4K** (3840 × 2160). Changing the active resolution reloads live wallpapers and may reset playback. Higher resolution increases video memory, CPU and GPU load. The source and hardware determine the actual frame rate.

<a id="gpu-balance"></a>

## Automatic GPU balancing · 0.2.4

Open **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) in the full companion. **自动平衡显卡负载** (Automatic GPU balancing) is on by default.

- When GPU load stays high and Wallpaper Engine accounts for a substantial share, LumaPane temporarily lowers live wallpaper resolution. It restores quality one step at a time once the GPU has sustained capacity to spare. Check the current setting under **渲染分辨率** (Render resolution). Turning off balancing locks the selected resolution and changes the drawer label to **全局分辨率** (Global resolution).
- A separate option on the same page releases unused renderers after a window stays minimized or fully covered for six seconds. Wallpapers in use by other windows keep playing. A live preview stops when it stays out of view. Select **动态预览** (Live preview) to restart it.
- **Underlay** follows each window’s frame rate cap and skips redundant draws. **Page layers** stop receiving wallpaper frames when the page is hidden. Live layers transfer 4K frames while rendering at 4K and 720p frames at other resolutions.

<a id="client-colors"></a>

## Regions and client text color

Choose a client in the full companion or select the currently applied wallpaper in its embedded panel. Each desktop client saves its own settings and keeps its original text color by default. Region controls and text color leave the Windows taskbar and terminals unchanged.

| Display mode | How to enable | To show more wallpaper |
| --- | --- | --- |
| **Standard / Light enhancement** | Apply a wallpaper and enable **分区调节** (Regions). Displaying wallpaper alone requires no client capture. Text tinting requires separate approval. | Raise **wallpaper opacity** per region (0–85%). Standard mode defaults to 36% on Claude and 18% elsewhere. |
| **Wallpaper underlay** | In the full companion, grant the client separate access, enable **壁纸打底** (Underlay) and turn on **分区调节**. | Lower **background opacity** per region (0–100%). Try 20% in the main area and 56% in the sidebar. |
| **Page layers (experimental)** | Codex and Antigravity only. Fully quit the client, then select **分层启动** (Launch with page layers) in the companion and approve the debugging connection. | Reduce the shade or lower background opacity for the conversation, sidebar, top bar, composer or bottom bar. Codex also supports user bubbles and the right tools pane. |

Standard mode, light enhancement and underlay divide the window by proportion into a main area, sidebar, top bar, composer, bottom bar and right panel. Expand **区域边界** (Region boundaries) in the companion. Both side panels run full height. Increase the right panel’s width from its 0% default to show it. Narrowing the centered composer leaves its margins in the main area. The bottom bar has its own height. Light and dark previews are simulations.

<a id="reading-layout"></a>

### Reading gradients and regions

1. Select the active wallpaper and choose **套用阅读布局** (Reading layout). This keeps the main level and sets up independent left, right, top, composer and footer levels. It replaces region boundaries, the five outer levels and both gradients. To keep a custom layout, change the sliders individually.
2. In **阅读渐变** (Reading gradients), raise **向左加深** or **向下加深** to darken the task list towards the left or the composer towards the bottom. Set either to 0% to turn that direction off. Gradients alone in standard mode need no client capture.
3. In standard mode, choose **客户端文字颜色 → 允许着色** (Allow tinting). Leave the color empty and enable **自动增强文字对比度** (Adaptive contrast) to follow light and dark client surfaces. Pick a fixed color to keep that color and adjust only the backing. **恢复默认** (Restore default) clears the color and turns enhancement off.

In Antigravity, open the top-right drawer, select the active wallpaper, then enable the switch under **阅读渐变**. When **自动增强已生效** appears, switch themes to check the result. A checked default in an older profile without a color does not start window processing on upgrade. Enable the switch once to opt in.

In the desktop companion or top-right drawer, enable **阅读渐变 → 隐藏捕获黄框** to request a borderless capture session for this client. It defaults to off. It grants no access and leaves system privacy settings unchanged. [Windows may still show the border](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100) if permission is unavailable or another app requires it.

Under **客户端文字颜色** (Client text color) in the companion, select a preset, click **选色** (Pick color), or enter a `#RRGGBB` value such as `#E6EDF3` and click **应用** (Apply). Select **恢复默认** (Restore default) to clear it and turn off adaptive contrast. Page layers style body text in supported areas and skip code, links and buttons. An authorized underlay uses the local GPU to tint near-neutral text and may also affect similar icons. Setting all underlay backgrounds to 100% hides the tint.

<a id="standard-text"></a>
### Text tinting in standard mode

In the companion or quick drawer, select the active wallpaper and open **客户端文字颜色** (Client text color). Choose **允许着色** (Allow tinting) once per client. Select a preset, confirm a picker color or apply a `#RRGGBB` value. **正在着色** means the window is displaying the tint. This also works with light enhancement and requires no underlay or debug launch.

DeepSeek Harness prefers the embedded plugin’s native label styles by default. **已由 DeepSeek 原生文字样式着色** means the client draws the labels as you scroll. Enabling **自动增强文字对比度** (Adaptive contrast) uses the authorized GPU path. It follows the client theme unless you choose a fixed color. Turn it off to prefer native styles again.

For GPU tinting, Windows supplies each authorized visible main window to the local GPU. The foreground GPU compositor updates text and background together on client frame arrivals. The wallpaper keeps its own cadence. Capture and composition can still add a short delay. Contrast detection can miss fine text and tint neutral icons. LumaPane does not read chat text or save or upload images. **恢复默认** stops tinting and retains consent. **撤销着色授权** immediately stops tinting and revokes standard-mode access for this client.

**Viewing images** · GPU tinting tries to keep previews, avatars, thumbnails and filled buttons in their original colors. Wallpaper and gradients alone do not analyze the client window. Small edges and areas close to the panel color can still show some wallpaper. For a color check, select **暂停全部** (Pause all), then **恢复全部** (Resume all). This changes only the display and leaves the image file intact.

Panel instructions for [Codex](clients/codex/README.md), [Antigravity](clients/antigravity/README.md), [Claude Code](clients/claude/README.md) and [DeepSeek Harness](clients/deepseek/README.md#english).

---

<details>
<summary><strong>Embedded client panels and Claude Code Soft Glow</strong></summary>

The embedded panels are optional. In the full companion, choose **客户端插件 → 接入可用客户端** (Client plugins → Connect available clients) or install only the plugins you need. Restart the corresponding clients.

| Client | Embedded entry point | Notes |
| --- | --- | --- |
| **Codex** | Select **+ → LumaPane** on the right of a new local chat, or type `$`, search for `lumapane`, select `$lumapane:lumapane` and send. | For a full page, choose **客户端插件 → Codex → 打开全页** or run `.\LumaPane.exe --open-codex-panel`. |
| **Antigravity** | Select **+ → LumaPane** in the desktop side panel or **Plugins → LumaPane** in the left sidebar. | You can also enter `/lumapane` in a desktop chat. The CLI and IDE return text only. |
| **Claude Code** | Click **LumaPane 壁纸** above the prompt or enter `/lumapane`. | Run `/reload-plugins` in existing sessions. The alias is `/open_lumapane`. Embedded Code 2.1.335 uses text lists. Image-capable builds from 2.1.337 can show covers. |
| **DeepSeek Harness** | Click **LumaPane** above Settings in the sidebar. | Launch the signed Windows desktop app once, quit it completely, then install from the companion. The bundled `dsh` command links the plugin offline. |

**Claude Code Soft Glow**　In the desktop Code tab, select **原生柔光 · 封面配色 → 从封面取色**. This mode uses colors from a local cover to create a glass gradient. It cannot run alongside a window background. Adjust user messages, replies and glass tint separately. Confirming replaces the current session theme. Restore your previous theme manually after stopping Soft Glow.

</details>

<details>
<summary><strong>Page layers, wallpaper underlay and privacy</strong></summary>

- **Page layers** require saving your work and fully quitting the target client from the tray. Select **分层启动** in the companion and confirm. The private debugging pipe can access session content. LumaPane adds temporary styling and a background to the newly launched, signed client's main page and sends local wallpaper frames. It does not read chats, take screenshots or open debugging ports. The default is 30 fps, with 15, 24, 30, 45 and 60 available. Defaults are 28% shade, 18% conversation, 56% sidebar, 38% top bar, 54% composer, 0% bottom bar and 3 px blur. Codex also has 54% user bubbles and a 56% tools pane.
- **Wallpaper underlay** is off by default and needs separate approval per app. [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture) processes the entire client window on the local GPU without saving or uploading captured frames. **分区调节** (Regions) and **流畅打底 · 60 帧** (Smooth underlay) are independent switches. Turn it off before handling sensitive content or sharing your screen.
- Web wallpapers and their presets may run scripts, access the network or play audio and require manual confirmation each run. Application wallpapers are never executed.
- See the [English guide](docs/Guide.en.md) and [Security and privacy](SECURITY.md) for details and troubleshooting.

</details>

<details>
<summary><strong>Update, uninstall, SHA-256 check, CLI & build from source</strong></summary>

**Before updating or uninstalling**　Save your work, quit the affected clients and back up any configuration you want to keep. Before uninstalling, use the companion to revoke any underlay and standard-mode tint permissions separately, then remove optional plugins. Right-click the LumaPane tray icon and select **退出并释放壁纸** (Quit and release wallpapers). The scripts in the v0.2.2 tag can remove entire directories. For existing installations, extract the new ZIP separately or review the scripts from `main` below. After starting the new version, select **更新** (Update) for each plugin under **客户端插件**.

**Local scripts on `main`**　From the `main` source root, run `.\install.ps1` to install a published ZIP. The installer downloads release binaries without building from source. Run `.\uninstall.ps1` to remove a verified installation. Both scripts use the dedicated default directory and apply the following checks.

- New installations need a local, dedicated path that does not exist yet. Even an existing empty folder is rejected. Updates and uninstalls require a complete, unmodified release with all files matching `SHA256SUMS`. Missing or extra files, links and locked files can block the operation. Preserve the folder and check the message.
- Uninstalling preserves your settings by default. Only a verified default installation accepts `-Purge`. It removes only recognized `settings.json` and `settings.json.bak` files from the settings directory. It preserves `.revoked` permission markers and other files.

**Verify the published ZIP**　Run this in the download folder and compare the result with the corresponding `.sha256` file.

```powershell
Get-FileHash .\LumaPane-0.2.6-win-x64.zip -Algorithm SHA256
```

**Command line**　Run from the app directory. Valid targets are `claude`, `antigravity`, `codex`, `deepseek` and `terminal`.

| Command | Effect |
| --- | --- |
| `.\LumaPane.exe` | Open the companion window |
| `.\LumaPane.exe --resident` | Start silently in the system tray |
| `.\LumaPane.exe --open-codex-panel` | Open the full LumaPane page in Codex |
| `.\LumaPane.exe --app codex` | Open with a target selected |
| `.\LumaPane.exe --pause` / `--resume` | Pause or resume all backgrounds |
| `.\LumaPane.exe --clear codex` / `--clear all` | Clear one or all selections |
| `.\LumaPane.exe --exit` | Quit and release all overlays |

**Build and test 0.2.6 locally**　Run these commands in Windows PowerShell 5.1 from the source root of the `v0.2.6` tag. The ZIP below is a local build artifact.

```powershell
.\build.ps1 -Test
.\build.ps1 -DesktopTests -UiTests
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.6-win-x64.zip -SourceRoot .
.\tests\Test-Install.ps1
```

Optional tests include `-EngineTests`, `-LightTests`, `-ClientTests`, `-TerminalTests`, `-BaseTests` (only with explicit permission) and the offline checks `python -B tools\CheckLayers.py` and `python -B tools\CheckPanelRegions.py`.

</details>

## Acknowledgments and font

- Page layers draw inspiration from [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)). LumaPane implements them independently without reusing its code.
- Google Sans © 2025 The Google Sans Project Authors is embedded under the [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt). See **Google Sans 字体许可** in settings or `licenses/GoogleSans/OFL.txt`.
- LumaPane is an independent, unofficial tool. The package excludes Wallpaper Engine and Workshop wallpapers.
