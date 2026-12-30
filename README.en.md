# LumaPane

**0.2.2 preview · Windows 10 / 11 x64**

[![CI](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml/badge.svg)](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/SOUGO235/LumaPane?include_prereleases&label=Release)](https://github.com/SOUGO235/LumaPane/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3159DA.svg)](LICENSE)
![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0f172a)

[简体中文](README.md) · [English guide](docs/Guide.en.md) · [Code Signing Policy](docs/CODE_SIGNING_POLICY.md) · [Security and privacy](SECURITY.md) · [Changelog](CHANGELOG.md)

<p align="center">
  <img src="assets/screenshots/hero.png" width="100%" alt="LumaPane visual showcase: docked quick button and dark smoked-glass wallpaper drawer" />
</p>
<p align="center"><sub>Stylized visual showcase (no private screenshots) · Zero DOM injection · Client binaries and Windows desktop wallpaper stay untouched</sub></p>

Bring your local **Wallpaper Engine** library to **Codex, Antigravity and Claude Desktop** — independent wallpapers per client, live opacity controls, and a one-click icon docked in the top-right corner of every window.

> **Requirements**: Windows 10 / 11 x64 · .NET Framework 4.8 (built into Windows) · Steam edition of [Wallpaper Engine](https://help.wallpaperengine.io/en/functionality/cli.html) (running with your wallpapers playable)

## Quick start (30 seconds)

### Option A: One-line install (recommended)

Open PowerShell and run the command below to download, verify SHA-256, add a Start Menu shortcut, and launch LumaPane:

```powershell
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | iex
```

To also enable **launch at login (tray)**:

```powershell
$s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1; & ([scriptblock]::Create($s)) -AutoStart
```

### Option B: Portable ZIP

1. Download `LumaPane-0.2.2-win-x64.zip` from [Releases](https://github.com/SOUGO235/LumaPane/releases).
2. Extract the full archive to any local folder and double-click **`LumaPane.exe`**.

> **Note**: Free open-source code signing is being set up via [SignPath Foundation](docs/CODE_SIGNING_POLICY.md). Until active, verify the SHA-256 digest and choose **More info → Run anyway** if SmartScreen prompts.

## Daily use (2 steps)

1. **Keep LumaPane running**: Closing the main window minimizes it to the system tray by default. Toggle **开机自动启动** (Start at login) in Settings or from the tray icon menu.
2. **Click the top-right icon**: Open **Codex, Antigravity or Claude Desktop**, click the docked **LumaPane icon** in the top-right corner, pick a wallpaper, and apply (**double-click any card to apply immediately**).

**No client plugins, no client restarts, and no commands required for daily use.**

- **Dark smoked-glass drawer**: Smooth 150ms slide-in with **Auto / Dark / Light** theme switching.
- **Hover-wheel opacity**: Scroll the mouse wheel directly over the top-right icon to tune opacity live with a floating percentage HUD pill.
- **One-click mute**: Mute or unmute live wallpapers from the drawer header, button context menu, or tray menu.
- **Boss key & privacy guard**: Press **`Ctrl + Alt + Shift + L`** anytime to hide/restore all wallpapers. Optional **meeting / screen-recording auto-hide** detects OBS, Tencent Meeting, Zoom, Teams, etc. strictly by process name and restores automatically afterward.
- **Reposition**: Drag the docked icon horizontally to adjust its position (saved per client).
- **Right-click menu**: Pause/resume all, mute, meeting auto-hide, open the full companion window, or hide the docked button.
- **Bind a terminal**: Open the full window, choose **终端窗口 → 绑定窗口**, and switch to your Windows Terminal or console within 10 seconds.

## Display modes

| Mode | Effect | How to enable |
| --- | --- | --- |
| **Standard / Light enhancement** | Ready out of the box, no window capture; defaults to **36%** opacity on Claude and **18%** elsewhere | Pick a wallpaper and click **Apply** |
| **Wallpaper underlay** | Keeps text sharp with independent **main / sidebar / top bar / input** region opacity | Enable **壁纸打底** in the full window and approve per client |
| **Page layers (experimental)** | **Codex & Antigravity** only — places wallpaper below text inside the main page | Fully quit the client, then click **分层启动** in the full window |

---

<details>
<summary><strong>Advanced: Built-in client plugins (Codex / Antigravity / Claude Code) & Soft Glow</strong></summary>

The companion already gives you a docked button on every window. If you also want an embedded picker inside your client's sidebar or terminal, open **客户端插件 → 一键接入三端** in the full window (then restart each client):

| Client | Embedded entry point | Notes |
| --- | --- | --- |
| **Codex** | **+ → LumaPane** beside a new local chat (or `$lumapane`) | Full page: **打开全页** or `.\LumaPane.exe --open-codex-panel` |
| **Antigravity** | **+ → LumaPane** in the side panel / **Plugins → LumaPane** | Or type `/lumapane` in desktop chat (CLI/IDE return text only) |
| **Claude Code** | Click the **`LumaPane 壁纸`** button above the prompt (`AbovePrompt`), or run `/lumapane` | Run `/reload-plugins` in existing sessions; alias `/open_lumapane`; 2.1.335 uses text list, 2.1.337+ shows covers |

**Claude Code Soft Glow**: In the desktop Code tab, open **原生柔光 · 封面配色 → 从封面取色** (mutually exclusive with window backgrounds) to turn a 20 × 12 grid of cover colors into a translucent gradient with separate opacity sliders for user messages, replies, and glass tint. Confirming replaces the current session theme.

</details>

<details>
<summary><strong>Advanced: Page layers, underlay details & privacy</strong></summary>

- **Page layers (experimental)**: Codex and Antigravity desktop only. Save your work, quit the client from the tray, select **分层启动**, and confirm. Connects over an anonymous debugging pipe to add temporary styles and 1280 × 720 JPEG wallpaper frames (default 30 fps, selectable 15–60 fps) without reading chats, capturing screenshots, or opening a debugging port. Defaults: shade `28%`, conversation `18%`, sidebar `56%`, top bar `38%`, composer `54%`, user bubbles `54%` (Codex), tools pane `56%` (Codex), blur `3 px`.
- **Wallpaper underlay**: Off by default, approved separately per client. Uses [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture) on the local GPU without saving or uploading frames. Supports **分区调节** (main `20%`, sidebar `56%`, top bar `38%`, input `54%`) and **流畅打底 · 60 帧**. Turn it off before handling sensitive content or sharing your screen.
- **Web wallpapers**: Web projects and presets may run scripts, access the network, or play audio; each requires manual confirmation. Application wallpapers are never executed.
- See the [English guide](docs/Guide.en.md) and [Security and privacy](SECURITY.md) for full details.

</details>

<details>
<summary><strong>Update, uninstall, SHA-256 check, CLI & build from source</strong></summary>

**Update**: Re-run the one-line installer to stop the old instance, verify the new archive, and update in place:

```powershell
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | iex
```

**Uninstall**: (If you previously installed optional client plugins, remove them inside LumaPane first.)

```powershell
# Remove app, shortcut, and auto-start entry (keep saved settings)
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1 | iex

# Also remove saved settings
$s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1; & ([scriptblock]::Create($s)) -Purge
```

**Manual SHA-256 check**:

```powershell
Get-FileHash .\LumaPane-0.2.2-win-x64.zip -Algorithm SHA256
```

**Command line** (run from the app directory; valid targets: `claude`, `antigravity`, `codex`, `terminal`):

| Command | Effect |
| --- | --- |
| `.\LumaPane.exe` | Open the companion window |
| `.\LumaPane.exe --resident` | Start silently in the system tray |
| `.\LumaPane.exe --open-codex-panel` | Open the full LumaPane page in Codex |
| `.\LumaPane.exe --app codex` | Open with a target selected |
| `.\LumaPane.exe --pause` / `--resume` | Pause or resume all backgrounds |
| `.\LumaPane.exe --clear codex` / `--clear all` | Clear one or all selections |
| `.\LumaPane.exe --exit` | Quit and release all overlays |

**Build and test from source** (Windows PowerShell 5.1):

```powershell
.\build.ps1 -Test
.\build.ps1 -DesktopTests -UiTests
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.2-win-x64.zip -SourceRoot .
```

Optional suites: `-EngineTests`, `-LightTests`, `-ClientTests`, `-TerminalTests`, `-BaseTests` (authorized only), plus offline checks `python -B tools\CheckLayers.py` and `python -B tools\CheckPanelRegions.py`.

</details>

## Acknowledgments and font

- Page layers draw inspiration from [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)); LumaPane implements them independently without reusing its code.
- Embedded font: Google Sans © 2025 The Google Sans Project Authors, licensed under [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt) (available in settings or `licenses/GoogleSans/OFL.txt`).
- LumaPane is an independent, unofficial tool and bundles neither Wallpaper Engine nor Workshop wallpapers.
