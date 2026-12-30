# LumaPane

**0.2.1 private preview · Windows 10 / 11 x64**

[简体中文](README.md) · [English guide](docs/Guide.en.md) · [中文指南](docs/使用指南.md) · [First-run checklist](docs/Verification.md#english) · [Security and privacy](SECURITY.md) · [Changelog](CHANGELOG.md)

Choose a wallpaper from your local Wallpaper Engine library inside **Claude Code, Antigravity or Codex**. Give each client its own background, sync all three, or bind a separate terminal window.

The Windows companion includes three plugins. [Wallpaper Engine](https://help.wallpaperengine.io/en/functionality/cli.html) plays live projects in separate windows. **Codex and Antigravity** can use experimental **page layers** to place wallpaper below text inside the main page. **Claude Desktop** and both other clients support three compatibility modes. Mouse and keyboard input still goes to the client. Client binaries and your Windows desktop wallpaper stay unchanged.

## Open the panel in your client

| Client | Start here | Other options |
| --- | --- | --- |
| **Codex** | In a new local chat, open the new tab menu on the right and select **+ → LumaPane**. Some versions show **+ → Plugins → LumaPane**. | In a new chat, type `$`, search for `lumapane`, select `$lumapane:lumapane` and send. You can also ask Codex to call `open_lumapane`. For a full page, choose **Open plugin** on the plugin details page. |
| **Antigravity** | In the desktop app, select **+ → LumaPane** in the side panel or **Plugins → LumaPane** in the left sidebar for a full page. | Enter `/lumapane` to invoke the skill in a desktop chat. The CLI and IDE return text and cannot display the [interactive panel](https://antigravity.google/docs/mcp-apps/). |
| **Claude Code** | Enter `/lumapane` in the **Code** tab of Claude Desktop or a local Claude Code terminal, or click the **`LumaPane 壁纸`** button above the prompt (`AbovePrompt`). In an existing session, run `/reload-plugins` first. The alias `/open_lumapane` also works. | Embedded Claude Code 2.1.335 uses a text list. Image-capable builds from 2.1.337 can show covers. Use number keys in the terminal. See [Claude Code Mods](https://code.claude.com/docs/en/plugins/mods/overview). |

**Window quick button (enabled by default).** While the desktop companion is running, a lightweight Win32 icon button docks to the top-right titlebar of **Codex, Antigravity and Claude Desktop** (no DOM injection, no focus stealing, no debugging interface). Click once to open the edge-docked slide-out wallpaper panel for that window. Drag horizontally to reposition (saved per client). Toggle it from the button's context menu, the tray menu, or **播放与窗口** in settings.

**To keep your Codex chat in view, use the + on the right.** A [thread tab](https://github.com/openai/mcp-extensions/blob/main/docs/spec.md#thread-entrypoint) and a full page are separate entry points. If an older chat lacks the tool, LumaPane cannot add it to that chat. Start a new local chat.

For a full page, select **客户端插件 → Codex → 打开全页** in the companion or press **Win + R**, paste `codex://plugins/lumapane@lumapane-local/app/open_lumapane` and press Enter. You can also run `.\LumaPane.exe --open-codex-panel` from the extracted folder.

If Codex or Antigravity returns only text, no separate picker opens automatically. Check that the plugin is enabled. In Antigravity, try restarting the plugin's MCP server. Follow the [client-specific steps](docs/Guide.en.md) or open `LumaPane.exe` manually. The companion also works without plugins.

## Get started

> **This preview is unsigned.** Download the ZIP and its `.sha256` file. In the download folder, run `Get-FileHash .\LumaPane-0.2.1-win-x64.zip -Algorithm SHA256`. Check the hash against the digest and confirm that you trust the source.

1. Install .NET Framework 4.8 and the Steam edition of Wallpaper Engine. Start the engine and make sure your downloaded wallpaper plays.
2. Download `LumaPane-0.2.1-win-x64.zip` from [Releases](https://github.com/SOUGO235/LumaPane/releases). Access to the private repository is required. Extract the entire archive and run `LumaPane.exe`.
3. Open **客户端插件** (Client plugins). Select **一键接入三端** (Connect all three) or **安装** (Install) next to a single client. Confirm and check each result. Codex installation requires the CLI bundled with its desktop app. Restart the client normally for compatibility modes. For page layers, launch it from the companion as described below.
4. Open the panel as shown above. In Codex or Antigravity, choose **浏览本机壁纸** (Browse local wallpapers), pick a wallpaper and apply it. In Claude Code, check the target and select **应用动态壁纸** (Apply live wallpaper). On first use, normal mode defaults to **36%** wallpaper opacity for Claude Desktop and **18%** for Antigravity, Codex and the terminal. Updates preserve your settings.

## Page layers for Codex and Antigravity

1. Save your work and fully quit the target client from the system tray. In the companion, choose **Codex** or **Antigravity**, select **分层启动** (Launch with page layers), review the prompt and confirm. Each launch requires your approval.
2. Once the status reads **已连接 · 本机管道** (Connected via local pipe), enter a workspace and apply a wallpaper. The client's plugin panel shows the layer controls only after you approve the launch in the companion and the connection is active. Refresh an open panel. Its cover preview is a simulation. Check the actual result in the newly launched main window.
3. **断开分层** (Disconnect) removes the temporary page styling and keeps your selections for the next manual launch. **改用兼容模式** (Switch to compatibility mode) returns to window compositing. To start the client normally again, quit it completely and reopen it from its original icon.

| Control | Default | Effect |
| --- | --- | --- |
| 壁纸遮罩 (Wallpaper mask) | 28% | Higher values fade the wallpaper. At 100% it disappears. |
| 会话区底色 (Conversation background) | 18% | Raise it to show less wallpaper behind conversations. |
| 侧栏底色 (Sidebar background) | 56% | Adjust the sidebar independently. |
| 顶部栏底色 (Top bar background) | 38% | Adjust the top toolbar independently. |
| 输入框底色 (Composer background) | 54% | Adjust the message input area. |
| 用户气泡底色 (User bubbles) | 54% | Affects only your own messages in Codex. Antigravity has no bubble control. |
| **工具面板底色** (Tool pane) | 56% | Adjust the right pane in Codex. The conversation keeps its own setting when the pane is closed. |
| 壁纸柔化 (Wallpaper blur) | 3 px | Blurs only the wallpaper, from 0–16 px. |

Each percentage is independent and ranges from 0% to 100%. Set **动态壁纸帧率上限** (Live wallpaper frame rate cap) to 15, 24, 30, 45 or 60 fps. The default is **30 fps**. Even at 60 fps, playback depends on the source frame rate and how quickly your system can capture, encode and decode frames. **恢复分层预设** (Restore layer defaults) resets these controls and the frame rate cap.

During live page playback the companion shows the rate of confirmed canvas draws below the client name, averaged over about two seconds. Display refresh rates, video frame rates and the number of visually distinct frames may differ.

LumaPane sends wallpaper images to the page only after detecting a supported workspace. If you see **等待进入客户端工作区** (Waiting for workspace), complete sign-in or onboarding and enter a workspace in the main window. A connection check on a sign-in or onboarding page verifies the pipe alone. It cannot verify conversations, the composer or bubbles in a signed-in workspace. Coverage varies by version and page structure. Claude Code and terminals do not support page layers.

> **The debugging interface can access session data.** After you approve, LumaPane uses an anonymous debugging pipe to connect to the signed client it launches. This feature adds temporary styles to the matching main page, delivers local wallpaper frames and checks that they display. It does not read chats, capture the client window or open a debugging port. Plugins cannot launch this mode themselves.

For Antigravity, LumaPane verifies the owner of the local loopback port. It must belong to the newly launched main process or its direct child `language_server.exe` from the same installation. If the component's Google signature cannot be verified, the prompt defaults to **否** (No). Continue only if you understand and trust your own modifications. Otherwise cancel and check the installation.

Live page layers send 1280 × 720 JPEG frames to the page, increasing CPU and GPU use. If playback stutters, lower the cap to 24 or 15 fps or select **改用静态封面** (Use static cover). If the connection fails, quit the client completely and retry **分层启动**. If a client update breaks the styling, use a compatibility mode.

## Claude Code soft glow

To display the original image or a live wallpaper in Claude Desktop, use one of the three compatibility modes below. **Soft glow** uses only the cover's colors and is available in local sessions in the **Code** tab. LumaPane uses the [Claude Code Mod theme API](https://code.claude.com/docs/en/plugins/mods/interface) to create a translucent gradient from a 20 × 12 grid of color samples from the local cover.

1. Enter `/lumapane` and select **Claude 桌面** (Claude Desktop). Soft glow and the Claude window background are mutually exclusive. If a background is active, select **清除当前窗口背景** (Clear current window background) first.
2. Choose a wallpaper with a cover. Under **原生柔光 · 封面配色** (Soft glow), click **从封面取色** (Sample cover colors). Preview the result, then choose **取消** (Cancel) or **确认替换主题** (Confirm theme replacement). Confirming replaces the current session theme, including styles and sounds.
3. Under **分区不透明度** (Opacity by area), adjust **用户消息** (Your messages), **Claude 回复** (Claude replies) and **玻璃底色** (Glass tint) independently. They default to 45%, 45% and 42%, respectively. Select **停用柔光** (Turn off soft glow) before returning to a window wallpaper. If the Mod cannot verify theme ownership, end the session. Disabling soft glow does not automatically restore another Mod's theme.

## Three compatibility modes

These modes work with a normal client launch and composite the wallpaper on the Windows desktop.

| Mode | When to use it | How it works |
| --- | --- | --- |
| **普通** (Normal) | Everyday use and sensitive work | Windows Desktop Window Manager (DWM) blends the wallpaper across the window, including text. No client window capture is needed. |
| **浅色增强** (Light theme enhancement) | Wallpaper colors look faint on white | Processes only LumaPane's own wallpaper window or static cover to improve color while keeping dark text legible. Falls back to normal mode if unavailable. |
| **壁纸打底** (Wallpaper underlay) | Show more wallpaper while preserving text | Identifies background colors in authorized client windows and tries to leave text untouched. Hides the wallpaper on failure to keep the window readable. Available for the three desktop clients only. Terminals are unsupported. |

**The underlay is off by default. Authorize each client separately.** In the companion, select a desktop app, click **壁纸打底** on the right, check the app name and confirm. Permission covers current and future matching main windows of that client. Its plugin cannot enable the underlay before approval. After approval, refresh the client's built-in panel to toggle the underlay or adjust **界面底色不透明度** (Interface background opacity). For a dark theme, enable **深色界面** (Dark interface) in the companion.

**Lower background opacity reveals more wallpaper.** One value covers the whole window by default. Presets are **0%**, **20%**, **45%** and **100%**. At 0%, detected background areas show the full wallpaper. At 100%, the original interface returns and LumaPane releases that target's underlay resources. The companion has a separate GPU **壁纸柔化** (Wallpaper blur) control for underlay, from 0–12 px with a default of 3 px. Select **撤销授权** (Revoke access) to prevent the plugin from turning the underlay back on.

Live underlays request about 30 fps by default. In the companion, enable **流畅打底 · 60 帧** (Smooth underlay) to target 60 fps. Underlay windows sharing the same live wallpaper use the higher rate. Actual playback depends on the source and hardware. This option can increase GPU use and power consumption. Static covers do not trigger high-rate refresh.

**分区调节** (Adjust by region) is off by default. Grant underlay access and enable this option in the companion, then refresh the MCP panel in Codex or Antigravity, or the `/lumapane` panel in Claude Desktop's Code tab. Adjust the main area, sidebar, top bar and input area independently from 0% to 100%. Defaults are **20%, 56%, 38% and 54%** in that order. Changes to the playing wallpaper take effect as you adjust the controls. For another wallpaper, set the values before applying it. **At 100% in the main area, wallpaper may still show elsewhere.**

Only the companion can grant access, toggle region controls or smooth underlay, and set **区域边界** (Region boundaries). The full-height left sidebar starts at 24% of the window width. The top and bottom bands on the right use 8% and 18% of the window height. Realign them manually after changing the layout or collapsing the sidebar. If the plugin still shows only the main area after you enable region controls, update both the companion and the plugin. See the [user guide](docs/Guide.en.md) for details.

> The underlay uses [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture) to process LumaPane's own wallpaper output and the entire selected client window on the local GPU. LumaPane does not save or upload captured frames. Windows may show a capture border. Moving or scrolling can cause brief lag, and blocks close to the background color may be misidentified. **Turn the underlay off before handling sensitive content or sharing your screen. It stays active in the system tray.**

Both enhancement and underlay use extra GPU resources. Start at **720p**. Use **三端开启** (Enable for all three) or **三端关闭** (Disable for all three) to switch light theme enhancement across desktop clients while keeping each wallpaper and opacity setting. Even **同步到三端** (Sync all three) leaves each client's underlay mode and permission unchanged.

## Preview and switch

- **Adjust wallpaper opacity.** In normal and light theme enhancement modes, **壁纸不透明度** ranges from **0% to 85%**. Choose **轻柔 10%** (Soft), **标准 18%** (Standard), **醒目 36%** (Vivid) or **浓郁 52%** (Rich). At **0%**, the target hides its background and releases its rendering resources while keeping the selection.
- **If a light wallpaper looks washed out**, select **浓郁 52%** (Rich 52%) in the panel. Above **40%**, a warning explains that small text may look faint. If text becomes hard to read in some areas, lower opacity to **36%** or **18%**.
- **See changes live.** Select the currently enabled wallpaper in the desktop companion or a built-in panel. Opacity changes take effect immediately. During a global pause, changes are saved and take effect when you resume.
- **Preview a project.** In the WPF companion, select **动态预览** (Live preview). Page layers and underlay show the original animation here. The cover preview can simulate layering. Previewing keeps your current selection in place. Choose **应用到…** (Apply to…) for one client or **同步到三端** (Sync all three) to share the selected wallpaper across desktop clients.
- **Find wallpapers.** Search by title or Workshop ID. Press **F5** to rescan. LumaPane supports scenes, videos, web projects and compatible presets with their dependencies installed. Choose **改用静态封面** (Use static cover) when a cover is available. Application wallpapers cannot run.
- **Bind a terminal.** Select **终端窗口 → 绑定窗口** (Terminal → Bind window). Switch to the intended Windows Terminal or console window within **10 seconds**, then return to apply the wallpaper. All tabs in that window share one effect. Bind again after closing the terminal or exiting LumaPane.
- **Pause playback.** **暂停全部** (Pause all) pauses window wallpapers and page layers. Applying from a plugin while paused saves your choice until you select **恢复全部** (Resume all). Disable Claude's soft glow separately in the Mod. Closing the main window leaves the tray app running by default.

> Web projects and web-based presets can run scripts, access the network or play audio during preview and playback. Approve only trusted projects. Client panels can expose your search terms, project titles and thumbnails to the host. See [Security and privacy](SECURITY.md).

## Update or uninstall

Quit the affected client and the LumaPane tray app. Run the companion from a **fresh extraction of the latest ZIP** and select **更新** (Update) or **卸载** (Uninstall) for each client under **客户端插件**. Installation writes per-user plugins and executable copies. Codex also registers a local marketplace. Inspect and back up any conflicting files first.

Removing a plugin preserves background selections and capture permissions. To revoke window access, first choose **撤销授权** (Revoke permission) for each approved client in the companion. To clear the wallpaper selections, right-click the tray icon and select **恢复全部默认背景** (Restore all defaults). After removing the plugins, you can quit and delete the extracted folder. Preferences remain in `%LOCALAPPDATA%\LumaPane\settings.json` and, if present, `settings.json.bak` in the same folder.

## Command line

Run these commands from the extracted folder. Valid targets are `claude`, `antigravity`, `codex` and `terminal`.

| Command | Effect |
| --- | --- |
| `.\LumaPane.exe` | Open the companion. |
| `.\LumaPane.exe --open-codex-panel` | Request the full LumaPane page in Codex. For a tab beside the chat, use the **+** on the right. |
| `.\LumaPane.exe --app codex` | Open the picker with this target selected. Choose and apply a wallpaper in the UI. |
| `.\LumaPane.exe --pause` / `--resume` | Pause or resume all backgrounds. |
| `.\LumaPane.exe --clear codex` / `--clear all` | Clear one or all selections while keeping the wallpaper files. |
| `.\LumaPane.exe --exit` | Quit the running companion and release its overlays. Keep saved selections. |

The command line accepts no wallpaper paths or Workshop IDs. `--clear` preserves underlay permissions. Revoke them in the desktop companion. `open_lumapane` is a plugin tool for Codex and Antigravity.

## Build and test from source

Open Windows PowerShell 5.1 in the source root. The build uses the C# compiler included with .NET Framework 4.8.

```powershell
.\build.ps1 -Test
.\build\x64\LumaPane.exe
```

`-Test` builds the app and runs the offline suite. On an interactive desktop, run `.\build.ps1 -DesktopTests -UiTests` for additional checks. The following optional tests use real windows. Start Wallpaper Engine first.

| Optional test | Requirements |
| --- | --- |
| `.\build.ps1 -EngineTests` | Keep the test window visible. FFmpeg enables an extra silent video test. |
| `.\build.ps1 -LightTests` | Requires a real GPU and the built-in Neon Sunset scene. Checks enhancement and underlay using a generated test window. |
| `.\build.ps1 -BaseTests` | **Run only with explicit authorization.** Install Neon Sunset and open all three desktop clients. This test uses its own configuration, may restore minimized windows and reads window images into GPU memory. Close sensitive content first. |
| `.\build.ps1 -ClientTests` | Install the built-in Neon Sunset scene and open all three desktop clients. |
| `.\build.ps1 -TerminalTests` | Requires Neon Sunset, Windows Terminal and the signed Claude Code CLI in its default location. |

### Browser tests and release checks

With Python 3, the Playwright Python package and Chrome or Edge installed, run the offline tests from the source directory. Both use temporary browsers with synthetic content and require no account.

```powershell
python -B tools\CheckLayers.py
python -B tools\CheckPanelRegions.py
```

After the x64 build, package the companion and verify its file list, checksums and embedded resources. Distribute the audited ZIP with the checksum file and retain both font notices.

```powershell
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.1-win-x64.zip -SourceRoot .
```

## Acknowledgments and font

The idea for page layers draws on [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)). LumaPane implements page styling and wallpaper transport independently, without reusing that project's code.

Google Sans © 2025 The Google Sans Project Authors. The [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt) applies to the font. Read it under **Google Sans 字体许可** in the companion settings or in `licenses/GoogleSans/OFL.txt` inside the portable archive.

LumaPane uses your own library. The archive contains neither Wallpaper Engine nor Workshop wallpapers.
