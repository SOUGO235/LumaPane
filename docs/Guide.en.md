# LumaPane user guide

[中文指南](使用指南.md) · [English README](../README.en.md) · [中文主页](../README.md) · [Security and privacy](../SECURITY.md)

> **[Download LumaPane 0.2.6](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6)** · [DeepSeek Harness setup](#deepseek-harness) · [Reading layout and text color](#client-regions-and-text-color)

## Install, switch versions or update

1. Prepare Windows 10 or 11 x64, .NET Framework 4.8 and the Steam edition of Wallpaper Engine. Start the engine and make sure your downloaded wallpaper plays.
2. **Before updating or switching versions**, save your work. Quit any clients whose plugins you plan to update. Right-click the LumaPane tray icon and choose **退出并释放壁纸** (Quit and release wallpapers). Closing the main window usually leaves LumaPane running. Back up `%LOCALAPPDATA%\LumaPane\settings.json` and any other configuration you want to keep.
3. **For the published version**, download and verify `LumaPane-0.2.6-win-x64.zip`. Extract it in full to a new folder for this version and run **LumaPane.exe**. If the ZIP lacks licensing or signing details, see the [MIT license](https://github.com/SOUGO235/LumaPane/blob/main/LICENSE) and [code signing policy](https://github.com/SOUGO235/LumaPane/blob/main/docs/CODE_SIGNING_POLICY.md) on GitHub.
4. **Update embedded panels.** Start 0.2.6, open **客户端插件** (Client plugins), choose **更新** (Update) for each installed plugin and reopen the corresponding clients. Skip this step if you only use the quick drawer in the top right.

### Windows installer and uninstaller differences

> **The older scripts in the v0.2.2 tag can delete an entire directory.** The one-line command in the [README](../README.en.md) fetches the updated installer from `main`, which validates the destination. Avoid the older installer and uninstaller. Use the one-line command for a first installation only when the dedicated default path `%LOCALAPPDATA%\LumaPane\App` does not exist yet. Skip it for existing installations. Never point `-InstallDir` at a folder containing files. The old `-Purge` option deletes files matching `settings.json*`, which may also remove permission revocation records.

Review the scripts on `main`, save your work and quit LumaPane from the tray before using them.

- **Install or update.** Run `.\install.ps1` in the source root to fetch a published package. A fresh installation needs a dedicated local path that does not exist yet. Even an empty pre-existing directory is rejected. Updating requires a complete, unmodified release with all files matching `SHA256SUMS`. Keep the default path.
- **Uninstall.** Remove unwanted client plugins from the companion, revoke underlay permissions as needed, then quit from the tray. Run `.\uninstall.ps1` in the source root. It verifies the installation before removal. If any files are missing, extra, linked or locked, preserve the original directory and check the message.
- **Remove settings.** Uninstalling keeps your settings by default. Only a verified default installation accepts the uninstaller's `-Purge` option. It removes only recognized `settings.json` and `settings.json.bak` files. It preserves `.revoked` permission markers and other files.

## Use the top-right shortcut

Open Codex, Antigravity, Claude Desktop or DeepSeek Harness. Click the **LumaPane icon** at the top right, choose a wallpaper and click **应用壁纸** (Apply wallpaper), or double-click a card to apply it. This drawer works without client plugins. If the icon is missing, double-click the LumaPane tray icon, open settings under **客户端插件** (Client plugins), then check **在客户端窗口右上角显示快捷按钮** (Show top-right shortcut) under **播放与窗口** (Playback and windows).

LumaPane keeps wallpaper selections and appearance settings separate for each client. Windows composes standard wallpapers. The DeepSeek plugin can also set label colors. Experimental page layers temporarily modify the main page in Codex or Antigravity. The desktop wallpaper selection stays the same, while audio controls affect all of Wallpaper Engine.

## Volume and resolution

### Find the playback controls

| Where | Volume and mute | Resolution |
| --- | --- | --- |
| Top-right drawer in any client | Drag **音量** (Volume) or use the speaker in the header. You can also mute from the shortcut or tray icon's context menu. | Select a preset under **画质上限** (Quality limit), or **全局分辨率** when balancing is off. |
| Full companion window | Open settings under **客户端插件**. In **播放与窗口**, drag **壁纸音量** (Wallpaper volume) or click **静音** (Mute). | Select **渲染分辨率** (Render resolution) on the same page. |
| Codex, Antigravity and DeepSeek embedded panels | Expand **Wallpaper Engine 播放** (Wallpaper Engine playback) and adjust **音量** or click **静音**. Release the slider to submit the value. | Use **全局画质上限** (Global quality limit), or **全局渲染精度** when balancing is off. |
| Claude Code native panel | Submit a whole number from 0 to 100 in **音量 (%)** or select **−5 / +5**. Use **静音** or **解除静音** (Unmute) to toggle sound. | Choose a preset under **画质上限** (Quality limit), or **渲染分辨率** when balancing is off. |

### Restore audio after muting

**These controls affect all Wallpaper Engine audio, including the desktop wallpaper.** All clients share the same volume and mute controls. The Windows master volume and other applications stay unchanged. The Windows app volume mixer may keep this setting after you quit or uninstall LumaPane. To restore the original level, set it before quitting or adjust Wallpaper Engine in the Windows volume mixer.

- Setting **0%** mutes audio. Mute preserves the previous volume so you can unmute at that level. Raising the slider above 0% unmutes at the new level.
- **等待壁纸音频会话** (Waiting for a wallpaper audio session) and **已发送指令，等待音频确认** (Command sent, waiting for audio confirmation) mean there is no audio session available to verify yet. Play a wallpaper with sound and check again. Raising the volume cannot add audio to a silent wallpaper.
- If you see **应用音量为 0%，请调高滑块** (App volume is 0%), select a nonzero level. For **音频未完全同步，请重试** (Audio sync incomplete), verify that Wallpaper Engine is running, check the app in the Windows volume mixer and retry.

### Select 4K or reduce load

**All LumaPane clients share one resolution setting.** With balancing on, the selected preset sets the upper limit. The table shows the sizes at each active resolution. Changing the active resolution reloads live wallpapers. It controls LumaPane's rendering dimensions and leaves monitor resolution unchanged. Enlarging a low-resolution source cannot recover missing detail.

| Preset | Live wallpaper render size | JPEG frames for live page layers |
| --- | --- | --- |
| 720p | 1280 × 720 | 1280 × 720 |
| **1080p (default)** | 1920 × 1080 | 1280 × 720 |
| 1440p | 2560 × 1440 | 1280 × 720 |
| **4K (maximum)** | 3840 × 2160 | 3840 × 2160 |

4K uses more video memory and encoding and decoding resources. The frame rate setting is a cap. 4K at 60 fps is not guaranteed. If playback stutters, try 1080p or 720p and then decrease the page frame rate.

## GPU balancing and sleep

[中文说明](使用指南.md#gpu-自动平衡与休眠)

Open **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) in the companion. Both options are on by default and can be turned off independently.

- **自动平衡显卡负载** (Balance GPU load automatically) sets one resolution ceiling for all clients. If you select 4K, LumaPane keeps that ceiling even when it temporarily lowers the live wallpaper resolution. It steps down as far as 720p only when GPU load stays high and Wallpaper Engine accounts for a substantial share. It steps back up one preset at a time once load stays low and there is enough headroom. Check the current resolution under **渲染分辨率** or hover over **画质上限** (Quality ceiling) in the drawer. Turn off balancing to lock the selected resolution.
- **最小化或完全遮挡 6 秒后释放闲置渲染窗口** (Release idle render windows after six seconds) suspends wallpaper display for minimized, hidden or fully covered windows. After about six seconds, LumaPane releases the renderer if no other window or preview needs it. Playback resumes automatically when the window becomes visible. Partially covered and side-by-side windows keep playing unless **仅在应用处于前台时显示** (Show only in foreground) is on. If LumaPane cannot confirm full coverage, it treats the window as visible.

**Reloading a live wallpaper after a resolution change or wake from sleep loses its playback position.** These options manage only LumaPane's render windows. They leave the desktop wallpaper and Wallpaper Engine's global settings unchanged.

Live page layers use the **current render resolution** to select the JPEG frame size. Only an active 4K renderer sends 3840 × 2160 frames. At 1440p, 1080p or 720p, pages receive 1280 × 720 frames. Transmission pauses while a page is hidden and resumes when it becomes visible.

## Open the panel from a chat

| Client | Open beside your chat | Chat commands |
| --- | --- | --- |
| **Codex** | In a new local chat, use the new tab menu on the right. Select **+ → LumaPane** or **+ → Plugins → LumaPane**. | Type `$`, search for `lumapane`, select `$lumapane:lumapane` and send. |
| **Antigravity** | In the desktop app, select **+ → LumaPane** in the side panel. For a full page, use **Plugins → LumaPane** in the left sidebar. | Enter `/lumapane` to invoke the skill in a desktop chat. |
| **Claude Code** | Click **LumaPane 壁纸** above the prompt in the desktop **Code** tab or a local terminal. | Run `/reload-plugins` in an existing session, then enter `/lumapane`. The alias is `/open_lumapane`. |
| **DeepSeek Harness** | Select **LumaPane** above Settings in the sidebar. | [Install the local bundle](#deepseek-harness) or use the top-right quick drawer. |

### Codex tabs and full pages

1. In a local desktop chat, choose **LumaPane** from the **+** menu on the right. This [thread tab](https://github.com/openai/mcp-extensions/blob/main/docs/spec.md#thread-entrypoint) opens without sending a message. It gives you controls beside your chat. The wallpaper applies to the client across chats.
2. If the entry is missing, check **Plugins → Installed** and make sure LumaPane is enabled. Fully quit the app, restart and open a new local chat. Type `$`, search for `lumapane`, select `$lumapane:lumapane` and send. Use [`/mcp`](https://learn.chatgpt.com/docs/app/slash-commands) to check connections. LumaPane cannot add a missing tool to an older chat.
3. For a full page, select **Open plugin** on the LumaPane details page or **客户端插件 → Codex → 打开全页** (Open full page) in the companion. Alternatively, press **Win + R**, paste the [Codex app link](https://github.com/openai/mcp-extensions/blob/main/docs/spec.md#deep-links) `codex://plugins/lumapane@lumapane-local/app/open_lumapane` and press Enter, or run `.\LumaPane.exe --open-codex-panel` from the extracted folder. For a tab beside the chat, return to the chat and use **+** on the right.

### Antigravity desktop panel

Use **+** in the side panel or **Plugins** in the left sidebar to open the app directly. You can also enter `/lumapane` to have the skill request the panel. The CLI and IDE can run text tools but cannot display the [interactive panel](https://antigravity.google/docs/mcp-apps/).

If you only see text, check **Plugins → Installed → LumaPane**. If the LumaPane server appears under **MCP Servers**, select **⋮ → Restart** beside it. Some layouts hide the [server list](https://antigravity.google/docs/mcp/). In that case, fully quit the desktop app, reopen it and start a new chat.

### Claude Code's native panel

Click **LumaPane 壁纸** above the prompt or enter `/lumapane`. Depending on state, the button can also read **LumaPane · 已开启** (Enabled) or **LumaPane · 已暂停** (Paused). After installing or updating, run [`/reload-plugins`](https://code.claude.com/docs/en/plugins/mods/overview) first. Start a new local session if needed. Embedded Claude Code 2.1.335 displays a text list. Select a title to choose it. Image-capable builds from 2.1.337 can show local covers. These versions refer to the Code engine inside Claude Desktop. Updating the standalone CLI leaves it unchanged. Use number keys in the terminal.

### DeepSeek Harness

Open the official Windows desktop app once and quit it completely. In LumaPane select **客户端插件 → DeepSeek Harness → 安装**. The bundled `dsh` command adds a local package to the desktop profile offline. Reopen the app and click **LumaPane** above Settings to open the right-hand panel. Select **浏览本机壁纸**, pick an item and click **应用到 DeepSeek Harness**. The standalone `dsh` terminal has no embedded panel. To remove, quit Harness and use **卸载** in the companion. See [installation and troubleshooting](../clients/deepseek/README.md#english).

### Install or update embedded panels

1. In the running companion, select **客户端插件 → 接入可用客户端** (Client plugins → Connect available clients) or **安装** (Install) or **更新** (Update) on the corresponding row. Check the status for each client. Codex installation requires the CLI bundled with its desktop app.
2. For compatibility modes, restart the client normally. For page layers, follow the [launch steps in the companion](#approve-each-launch-in-the-companion). Open the panel as shown above. In Codex, Antigravity or DeepSeek, click **浏览本机壁纸** (Browse local wallpapers), choose a downloaded scene and apply it. In Claude Code, check **窗口** (Window), then select **应用动态壁纸** (Apply live wallpaper).

Panel availability depends on the client version and permissions. Codex and Antigravity return text when a panel is unavailable. No separate picker opens automatically. The host can see search terms, wallpaper titles and thumbnails in the plugin. Keep this in mind when sharing your screen.

After applying your first wallpaper, move the window and check that the background follows it. Try selecting text and scrolling. Minimize the client and check that the background disappears from other apps.

## Client regions and text color

[中文说明](使用指南.md#客户端分区与文字颜色)

For a stronger wallpaper on a white background in **Claude Desktop**, approve and enable **壁纸打底** (Wallpaper underlay) in the companion. Turn on **分区调节** (Adjust by region). Try 20% background opacity in the main area and 54% in the composer to keep typed text easy to read. The **bottom bar** is the strip below the composer inside the client. These controls affect the selected app and leave the Windows taskbar unchanged.

| Mode | To reveal more wallpaper | When your text color appears |
| --- | --- | --- |
| Normal or light theme enhancement | **Raise** wallpaper opacity within 0%–85%. At 0%, the region shows no wallpaper. | Choose **允许着色** (Allow tinting), then pick a color. **恢复默认** stops capture. **撤销着色授权** also revokes permission. |
| Wallpaper underlay | **Lower** interface background opacity within 0%–100%. At 0%, detected background areas show the wallpaper in full. | [Approve and enable underlay](#approve-the-wallpaper-underlay) for this client in the companion. The local GPU tries to tint near-neutral text, including black, white and gray. Similar icons may also change color. |
| Page layers | **Lower** the region's background opacity or the overall wallpaper mask within 0%–100%. | Codex and Antigravity only. [Approve each launch](#approve-each-launch-in-the-companion) and enter a workspace. Temporary page styles adjust supported text. |

### Find the controls

Apply a wallpaper to the target client. In the drawer or an embedded panel, select **the wallpaper currently enabled for that client**. If you select another card, apply it first to access the new region and text color controls. LumaPane saves changes automatically. Changes made while paused appear when you resume playback.

- **Companion**　Select a client and enable **分区调节** (Adjust by region) on the right. Use the main slider and the other regions' sliders for opacity. Expand **区域边界** (Region boundaries) to change dimensions. Page layers use the [page controls](#tune-individual-areas) instead of manually sized regions.
- **Top-right drawer**　Enable **分区调节** and select a region to use its slider or presets. For page layers, select **展开更多分层调节** (Show more layer controls). Adjust boundaries in the companion or the embedded panel.
- **Codex, Antigravity and DeepSeek panels**　Select **浏览本机壁纸** (Browse local wallpapers) and the active project. In normal, enhanced or underlay mode, enable **分区调节** and expand **分区边界** (Region boundaries).
- **Claude Desktop**　In the **Code** tab, enter `/lumapane`, select **Claude 桌面** and click **刷新** (Refresh). Select **分区调节 · 关** to turn regions on. Under **分区参数** (Region settings), choose a region or boundary, enter a percentage and select **更新** (Update). For underlay, use **调节区域** (Select region) for the main area, sidebar, top bar and **输入区** (Composer).

These controls are unavailable for terminal windows and in terminal plugins. Claude Code in a terminal can still select a wallpaper for Claude Desktop. Use the desktop interface for regions, underlay or text color.

### Reading gradients and regions

1. Select the active wallpaper and choose **套用阅读布局** (Reading layout). This keeps the main level and sets up independent left, right, top, composer and footer levels. It replaces region boundaries, the five outer levels and both gradients. To keep a custom layout, change the sliders individually.
2. In **阅读渐变** (Reading gradients), raise **向左加深** or **向下加深** to darken the task list towards the left or the composer towards the bottom. Set either to 0% to turn that direction off. Gradients alone in standard mode need no client capture.
3. In standard mode, choose **客户端文字颜色 → 允许着色** (Allow tinting). Leave the color empty and enable **自动增强文字对比度** (Adaptive contrast) to follow light and dark client surfaces. Pick a fixed color to keep that color and adjust only the backing. **恢复默认** (Restore default) clears the color and turns enhancement off.

In Antigravity, open the top-right drawer, select the active wallpaper, then enable the switch under **阅读渐变**. When **自动增强已生效** appears, switch themes to check the result. A checked default in an older profile without a color does not start window processing on upgrade. Enable the switch once to opt in.

The preset uses 20% of the window width for the left sidebar and 18% for the right pane. The top bar, composer and footer use 7%, 14% and 3% of the height. The composer spans 74% of the available middle width. If the client has no right pane, set **右栏宽度** to 0%. The gradient controls start at 62% left and 72% bottom when you apply the preset. The ordinary and underlay layouts share boundaries but have separate level settings. Page layers use their own region settings and support the two gradient directions. In the web panel or drawer, select a region on the diagram to find its control. In Claude Code, enter percentages and select **更新**.

In the desktop companion or top-right drawer, enable **阅读渐变 → 隐藏捕获黄框** to request a borderless capture session for this client. It defaults to off. During capture the switch shows whether Windows accepted the request. It grants no access and leaves system privacy settings unchanged. [Windows may still show the border](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100) if permission is unavailable or another app requires it.

### Size the six regions

Normal and enhanced modes share wallpaper opacities. Underlay stores separate background opacities. Both region switches are off by default and share the same boundaries for that client. With regions on, the overall opacity slider controls the main area. The first time you enable regions in normal or enhanced mode, all regions start at your current wallpaper opacity. Switching regions off and on again preserves your adjustments.

| Region | Default size | Range |
| --- | --- | --- |
| Main area | Space left after sizing the other regions | Adjusts automatically |
| Left sidebar | 24% wide | 0%–70% |
| Right panel | 0% wide, hidden by default | 0%–45%. LumaPane narrows the right panel if the two sides would exceed 90% combined. |
| Top bar | 8% high | 0%–25% |
| Composer | 18% high, 100% wide | Height 0%–45%, width 20%–100% |
| Bottom bar | 4% high | 0%–15% |

LumaPane estimates boundaries from the client window's inner dimensions. Both side panels run the full height. The middle column contains the top bar, main area, composer and bottom bar, in that order. Heights use the full client area. Composer height excludes the bottom bar. **Composer width is relative to the space between the two side panels.** A narrower composer stays centered, with its margins assigned to the main area.

For example, when you open a tools pane on the right, try **右栏宽度** (Right panel width) at 25% and adjust it to line up with the pane. Set the corresponding width to 0% when you collapse a side panel. Set the height of the top bar, composer or bottom bar to 0% to disable that region.

In the companion, **恢复分区预设** (Restore region defaults) resets the current mode's opacities and the shared boundaries. It keeps your text color. In normal or enhanced mode, all six regions reset to **18%**, including in Claude Desktop, which starts at 36% on first use. Underlay uses [separate background presets](#adjust-underlay-regions-and-restore-the-interface).

### Choose a client text color

Each client keeps one text color across modes. Standard and light-enhanced modes require their own approval. Under **客户端文字颜色** in the companion or drawer, choose **允许着色** (Allow tinting). An embedded panel can select a color or request adaptive contrast but cannot grant access. Refresh an already open panel after approval.

DeepSeek Harness prefers the embedded plugin’s native label styles by default. **已由 DeepSeek 原生文字样式着色** means the client draws the labels as you scroll. Enabling **自动增强文字对比度** (Adaptive contrast) uses the authorized GPU path. It follows the client theme unless you choose a fixed color. Turn it off to prefer native styles again.

For GPU tinting, Windows provides the authorized main window to the local GPU while the wallpaper is visible and a custom color or adaptive contrast is active. The foreground GPU compositor updates text and background together on client frame arrivals. The wallpaper keeps its own cadence. Capture and composition can still add a short delay. High-contrast neutral strokes are tinted. Fine text may be missed and some icons may change. Windows may display a capture border. LumaPane does not read conversation text or store or upload frames. **恢复默认** stops processing, and **撤销着色授权** also revokes that client’s standard-mode consent. Underlay permission remains separate.

1. Choose a preset or confirm the color picker. In an authorized standard-mode panel that immediately submits the color. For a typed `#RRGGBB` value, click **应用** (Apply) or press Enter. Try `#24324A` on light backgrounds and `#E8EEF8` on dark backgrounds.
2. In Claude Desktop, choose **文字预设** (Text preset) or enter a value in **文字色 #RRGGBB** and select **应用**.
3. Select **恢复默认** (Restore default) beside the text color to clear it. If icons change unexpectedly or the text becomes hard to read, restore the default and adjust the background.

## Page layers in Codex and Antigravity

This experimental feature adds a temporary wallpaper layer to the main page of the client you launch. The client still draws its own text, icons and buttons. **Claude Code, DeepSeek Harness and terminals do not support page layers.** For live wallpaper with clearer text in Claude Desktop, try the wallpaper underlay described below.

### Approve each launch in the companion

1. Save your work and quit the target client, including any instance in the system tray. Keep LumaPane and Wallpaper Engine running.
2. In the companion, select **Codex** or **Antigravity**, then **页面分层 → 分层启动** (Page layers → Launch with page layers) on the right. Check the client name and review the permission prompt before approving this launch.
3. Wait for **已连接 · 本机管道** (Connected via local pipe). In the new main window, enter a supported workspace. LumaPane sends wallpaper images only after it detects one. If you see **等待进入客户端工作区** (Waiting for workspace), complete sign-in or onboarding first. Only the connected main page is targeted. Other windows, pop-up menus and embedded pages may look different.
4. Select a wallpaper and apply it. The plugin shows the layer controls only after you approve the launch in the companion and the connection is active. Refresh or reopen an existing panel. Adjustments are live when you select the active wallpaper. To switch to another wallpaper, apply it first.

**Check the result in a workspace.** A sign-in or onboarding screen can confirm the connection alone. It cannot verify how conversations, the composer or message bubbles look after sign-in. Try changing one background control in the main window and check the corresponding area. A client update can change which areas LumaPane recognizes.

> **Before approving**　LumaPane checks the client signature, launches the client and connects to that process through an anonymous debugging pipe. The debugging interface can access session content. Page layers add styles to the matching main page, deliver wallpaper images and check that they display. LumaPane does not read chats, capture the client window or open a debugging port in this mode. A plugin cannot approve this launch. Choose a compatibility mode if you prefer to avoid the debugging interface.

**Antigravity has two additional checks.** LumaPane verifies the Google signature of the local page service, `language_server.exe`. The **页面服务签名未通过** (Page service signature check failed) prompt defaults to **否** (No). Continue only if you understand and trust your own changes to the installation. Otherwise cancel and check or reinstall the official version.

LumaPane also checks who owns the local loopback port. The page service must run in the newly launched Antigravity main process or its direct child `language_server.exe` from the same installation. This check still applies if you accept the signature warning.

### Tune individual areas

| Control | Default | How to adjust it |
| --- | --- | --- |
| **壁纸遮罩** (Wallpaper mask) | 28% | Increase to fade the whole wallpaper. At 100% it disappears. Lower the mask to bring it back. |
| **会话区底色** (Conversation background) | 18% | Increase to quiet a busy wallpaper behind conversations. The text keeps its own opacity. |
| **侧栏底色** (Sidebar background) | 56% | Increase to make the conversation list easier to scan. |
| **顶部栏底色** (Top bar background) | 38% | Adjust the top toolbar separately from the sidebar. |
| **输入框底色** (Composer background) | 54% | Increase if typed text is hard to read. |
| **底栏底色** (Bottom bar background) | 0% | Adjust separately from the composer. At 0%, the original page layers remain unchanged. At 100%, the bar uses an opaque client theme background. |
| **用户气泡底色** (User bubbles) | 54% | Affects only your own messages in Codex. The plugin calls this **用户气泡**. Antigravity has no bubble control. |
| **工具面板底色** (Tool pane) | 56% | Adjust the right pane in Codex. The conversation keeps its own setting when the pane is closed. |
| **壁纸柔化** (Wallpaper blur) | 3 px | Adjust from 0–16 px. Set 0 px to keep wallpaper details sharp. |

Each percentage is independent and ranges from 0% to 100%. If you upgrade from a version with one control for bubbles and the composer, the composer starts with the old shared value. You can now change it independently. Only Codex has separate controls for the tool pane and user bubbles.

Page layers detect elements using the client's page structure. Manual boundaries do not apply. Raising **底栏底色** tints the full height of a distinct bottom bar. In supported layouts without one, it tints the bottom 4% of the main workspace background, up to 32 CSS pixels. The cover preview is a simulation.

Custom text color mainly affects body text, navigation and the composer. Page layers try to preserve the original colors of links, buttons, syntax highlighting, warnings and dialogs.

Set **动态壁纸帧率上限** in the companion or **帧率上限** in the plugin to **15, 24, 30, 45 or 60 fps**. The default cap is **30 fps**. A 24 fps source still provides only 24 unique frames per second at a cap of 60 fps. Capture, encoding and page decoding speeds also affect playback.

In the companion, **恢复分层预设** (Restore layer defaults) restores all the table values and the 30 fps cap. The plugin's **重置** (Reset) leaves the bottom bar unchanged. Set **底栏底色** back to 0% manually. Both resets keep your custom text color. To clear it, select **恢复默认** beside the color control.

During live page playback the companion shows the rate of confirmed canvas draws below the client name, averaged over about two seconds. Display refresh rates, video frame rates and the number of visually distinct frames may differ.

### Disconnect or retry

| Goal or symptom | What to do |
| --- | --- |
| Temporarily hide the wallpaper | Select **暂停全部** (Pause all). The connection stays open until you disconnect. Resume playback when ready. |
| End the layer session | Select **断开分层** (Disconnect) to remove the temporary styles. LumaPane keeps your wallpaper and adjustments. The next launch needs fresh approval. |
| Return to window compositing | Select **改用兼容模式** (Switch to compatibility mode). To resume normal launches, quit the client completely, then open it from its original icon. |
| Connection failed or dropped | Save your work, fully quit the client and retry **分层启动**. Check the version and signature if the failure persists. If a client update changes the page structure, try a compatibility mode. |
| Connected but no wallpaper | Apply a wallpaper, resume playback, set the mask below 100% and bring the main window into view. Try **改用静态封面** (Use static cover) if live playback fails. |

Live page layers transfer 1280 × 720 JPEG frames by default. The stream uses 3840 × 2160 only while the renderer is running at **4K**. Clients that share one wallpaper window can share the encoder. Each connected page still receives and decodes frames separately. If playback stutters, lower the resolution, reduce the cap to 24 or 15 fps or use a static cover. Quitting LumaPane disconnects page layers. Closing the main window leaves the tray app running by default.

## Claude Code soft glow

For the original image or live animation in Claude Desktop, choose one of the three compatibility modes below. If you want a theme based on the cover's colors, open a local session in the **Code** tab. Using the [Claude Code Mod theme API](https://code.claude.com/docs/en/plugins/mods/interface), LumaPane samples a **20 × 12** grid from the local cover and combines those colors into 15 points for a translucent gradient. **Soft glow uses the palette only in the current session. It does not display the original image or play animation.** This option is unavailable in terminals.

1. Enter `/lumapane` and choose **Claude 桌面** (Claude Desktop). If a window wallpaper is enabled, select **清除当前窗口背景** (Clear current window background) first. Pausing or setting opacity to 0% keeps the window wallpaper enabled.
2. Pick a wallpaper with a cover. Under **原生柔光 · 封面配色** (Soft glow from cover colors), select **从封面取色** (Sample cover colors) and preview the result. If another Mod controls the theme, disable it in that Mod first.
3. Choose **取消** (Cancel) to discard the preview. **确认替换主题** (Confirm theme replacement) replaces the existing session theme, including its styles and sounds. **Disabling soft glow will not automatically restore a previous Mod theme.** Re-enable it in the original Mod if needed.
4. Under **分区不透明度** (Opacity by area), adjust **用户消息** (Your messages) and **Claude 回复** (Claude replies) separately. Both default to 45% and offer 0%, 20%, 45%, 70% and 100%. **玻璃底色** (Glass tint) defaults to 42% and offers 0%, 20%, 42%, 70% and 100%.
5. Before switching back to a window wallpaper, select **停用柔光** (Turn off soft glow) in the same panel. If the Mod cannot confirm which theme is active, it leaves the theme in place. End the session to stop it.

## Three compatibility modes

Launch the client normally. If you previously disconnected page layers, select **改用兼容模式** (Switch to compatibility mode) first.

| What you want | Mode | How to adjust it |
| --- | --- | --- |
| Everyday use or sensitive work | **普通** (Normal) | Raise **壁纸不透明度** (Wallpaper opacity) to see more of the wallpaper. Text in that region also blends with the wallpaper. |
| Stronger colors on a white interface | **浅色增强** (Light theme enhancement) | Enable enhancement and fine-tune wallpaper opacity. It processes the wallpaper alone to preserve the contrast of dark text. |
| More wallpaper in the background while keeping text visible | **壁纸打底** (Wallpaper underlay) | After approval, lower **界面底色不透明度** (Interface background opacity). The renderer identifies backgrounds by pixel color and can also tint text if you choose a color. |

### Approve the wallpaper underlay

1. In the companion, select **Claude Code**, **Antigravity** or **Codex** and apply a wallpaper. **Terminals do not support the underlay.**
2. The underlay is off by default. Select **壁纸打底** on the right, check the app name and decide whether to allow capture. Each client needs separate approval covering its current and future matching main windows. The plugin cannot enable underlay before approval. For a dark theme, enable **深色界面** (Dark interface) in the companion.
3. Refresh the plugin panel, then select the active wallpaper. Toggle the underlay or change **界面底色不透明度**. In Claude Code you can also enter a whole number and press Enter.
4. Switch off **壁纸打底** to stop the underlay temporarily. To prevent the plugin from enabling it again, select that client in the companion and click **撤销授权** (Revoke access). This revokes capture permission for that client alone. If revocation cannot be saved, check write access to the settings folder and wait for a successful save before quitting.

**分区调节** (Adjust by region) is off by default. With it off, **界面底色不透明度** controls how much of the original background remains across the entire window. The range is **0%–100%**. Try the **20%** default first.

| Preset | Effect |
| --- | --- |
| **0%** | Show the full wallpaper wherever a background color is detected. |
| **20%** | Keep a little of the original background. |
| **45%** | Show more of the interface background to make a busy wallpaper less distracting. |
| **100%** | Restore the original interface and release the target's underlay resources. Keep the wallpaper selection and permission. |

The companion's **壁纸柔化** (Wallpaper blur) control uses the GPU to soften wallpaper details. Underlay blur ranges from 0–12 px and defaults to 3 px. Page layers have a separate blur setting.

> **Window capture and privacy**　The underlay uses [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/screen-capture) to process LumaPane's Wallpaper Engine output and the entire selected client window on the local GPU. This can include chats, code and embedded terminals. LumaPane does not save or upload captured frames. Windows may show a capture border. **Turn off the underlay before handling sensitive content or sharing your screen. Revoke access when needed. The tray app keeps running.** See [Security and privacy](../SECURITY.md).

The renderer uses pixel colors to identify the interface. Moving or scrolling may introduce brief lag. Blocks with colors close to the background can be misidentified. If text or images look wrong, raise the background opacity or turn off the underlay. If processing fails, the wallpaper disappears to preserve readability.

### Increase the live underlay frame rate

Select the client in the companion, turn on **壁纸打底** and check **流畅打底 · 60 帧** (Smooth underlay). With this option off by default, the underlay requests about 30 fps. Turning it on targets 60 fps. This setting is independent of the page layer frame rate cap. Static covers do not trigger high-rate refresh.

When multiple underlay windows share a live wallpaper, LumaPane captures the shared wallpaper at the higher rate if any visible underlay window requests it. LumaPane processes each client's window at its own target rate. For example, enabling 60 fps for Codex leaves Claude at 30 fps if smooth underlay is off there. The source, Wallpaper Engine and your hardware limit actual playback. To reduce GPU use or power consumption, turn off this option for every client sharing that wallpaper.

### Adjust underlay regions and restore the interface

In the companion or the active client's panel, turn on **分区调节** (Adjust by region), [size the six regions](#size-the-six-regions), then adjust background opacity for each. New profiles start at 20% for the main area, 56% for each side panel, 38% for the top bar and 54% each for the composer and bottom bar. Manage window capture permission and **流畅打底 · 60 帧** in the companion.

**Upgrading with underlay regions already enabled**　LumaPane takes a strip from the bottom of the old input area, up to 4% of the client height, and keeps its background opacity. For example, an 18% input area becomes a 14% composer and a 4% bottom bar. Their total height stays at 18%.

**Setting a single region to 100% does not protect its contents.** As long as any other region shows the underlay, LumaPane still processes the entire client window locally. All regions share one text color.

To restore the original interface, set all regions that have a nonzero size to 100%, or switch off **分区调节** and set **界面底色不透明度** to 100%. This releases the target's underlay resources and stops tinting text. To revoke capture permission, use **撤销授权**.

### Use light theme enhancement

In normal mode, enable **浅色增强**. If the switch is missing, turn off **壁纸打底** first. Enhancement processes only the wallpaper window created by LumaPane or its static cover. It requires no client window capture and falls back to normal mode when unavailable.

In the companion, **四端开启** (Enable on all four) and **四端关闭** (Disable on all four) change only the enhancement setting on the four desktop clients. Each keeps its own wallpaper and opacity. Use **同步到四端** (Sync all four) to share the wallpaper as well.

Enhancement and underlay both increase GPU use. Start with **客户端插件 → 播放与窗口 → 渲染分辨率** (Client plugins → Playback and windows → Render resolution) set to **720p**. Adjust for the balance of image quality and smoothness you prefer.

## Wallpaper opacity in normal and enhanced modes

**壁纸不透明度** (Wallpaper opacity) ranges from **0% to 85%**. Higher values reveal more wallpaper. Claude Desktop starts at **36%**. Antigravity, Codex and terminals start at **18%**. Claude Code in a terminal uses the terminal setting. Updates preserve the opacity you set.

| Preset | When to try it |
| --- | --- |
| **轻柔 10%** (Soft) | Light interfaces or long stretches of reading small text. |
| **标准 18%** (Standard) | Everyday editing and chat. |
| **醒目 36%** (Vivid) | More visible wallpaper details. |
| **浓郁 52%** (Rich) | A light wallpaper looks washed out against the window. |

In the companion or a built-in panel, select the **currently enabled wallpaper**. Opacity changes take effect immediately. During a global pause, adjustments are saved until you select **恢复全部** (Resume all). If you apply or sync another wallpaper from the companion while paused, it asks whether to resume playback first.

Drag the slider in the companion, Antigravity or Codex. In Claude Code, enter a whole number and press Enter or use **− 2** and **+ 2**. If you select a different wallpaper, apply it to make the switch.

Try **浓郁 52%** for a washed-out wallpaper. Above **40%**, a warning explains that small text may fade. If some text is hard to read, try **醒目 36%** or **标准 18%**.

With regions off, set **壁纸不透明度** to **0%** to hide the wallpaper for this target. With regions on, other areas may still show the wallpaper when the main area is at 0%. Set every region with a nonzero size to 0% to hide the entire wallpaper and release this target's rendering resources. LumaPane keeps the selection. Rendering shared with other windows continues.

## Manage all windows in the companion

- The top-left icons show **Claude Code, Antigravity and Codex** in that order, using icons from your local installations. Choose a target and wallpaper, adjust the mode and **画面布局** (Layout), then click **应用到…** (Apply to…). **打开应用** (Open app) brings a client forward or launches it normally. Use **分层启动** for page layers.
- In compatibility modes, matching main windows of the same client share one profile. The effect in Claude Desktop also appears when you leave the Code tab. Each plugin controls its own client or the bound terminal. Pause and resume affect all targets.
- **动态预览** (Live preview) plays a project in the companion. Changing projects or opening settings ends the preview. The preview stops after about 1–2 seconds when minimized, fully covered or scrolled out of view. Restart it manually. Clients sharing the wallpaper keep playing. In normal mode, compare the blend against light and dark backgrounds. For page layers and underlay, live preview shows the original animation. The cover can simulate the layer effect. Previewing leaves your applied wallpaper unchanged. Live projects may have sound.
- **同步到四端** shares the wallpaper, overall or main-area opacity in normal mode, light theme enhancement, layout and foreground preference across the four desktop clients. Other regions' opacities, boundaries, text color, underlay settings and permissions remain independent. Page layers still need separate launches. The terminal keeps its own settings.
- Search by title, source or Workshop ID. **桌面同款** (Match desktop) finds the project saved in Wallpaper Engine's desktop settings. Apply it after selecting it. Click the heart on a cover to add it to favorites.
- LumaPane scans downloaded Workshop projects and built-in, personal and backup projects. Press **F5** to rescan. For other local wallpapers, choose **添加目录** (Add folder) and select a folder containing `project.json` or its parent.

### Bind a terminal separately

When using Claude Code, Antigravity CLI or Codex CLI, you can bind a Windows Terminal window or a standalone Windows console.

1. Choose the terminal in a plugin and apply a wallpaper, or select **终端窗口 → 绑定窗口** (Terminal → Bind window) in the companion.
2. When prompted, **switch to the target terminal within 10 seconds**. If you started in the companion, return to it, pick a wallpaper and choose **应用到终端** (Apply to terminal). If the prompt expires, click **绑定窗口** again.

LumaPane binds one window at a time. **All tabs in that window share the effect.** Applying again uses the same bound window. To switch windows, choose **解除绑定** (Unbind) first. Bind again after closing the terminal or quitting LumaPane.

### Choose live playback or a static cover

Scenes, videos, web projects and compatible presets with all dependencies installed can play live. **Web projects and web-based presets can run scripts, access the network or play audio.** Check the project name in the local prompt and approve only content you trust. Refresh the plugin panel after confirming to see its status. LumaPane asks again after a restart.

If a project has a readable local cover, check **改用静态封面** (Use static cover) in the companion and apply it. The cover works without starting Wallpaper Engine. LumaPane never launches application wallpaper executables.

## Pause, restore and uninstall

| Goal | What to do |
| --- | --- |
| Hide window wallpapers and page layers temporarily | **暂停全部** (Pause all) affects the four clients and the bound terminal. Applying a wallpaper from a plugin during a pause saves the selection until you click **恢复全部** (Resume all). Disable Claude soft glow separately with **停用柔光**. |
| Remove a background | Select a target and click **恢复默认** (Restore default). To clear all targets, right-click the tray icon and select **恢复全部默认背景** (Restore all default backgrounds). |
| Keep wallpapers playing | By default, **×** leaves LumaPane in the system tray. Double-click the tray icon to reopen the companion. |
| Stop playback and keep settings | Choose **退出程序** (Quit) or **退出并释放壁纸** (Quit and release wallpapers) from the tray. LumaPane loads saved selections on the next run. Page layers still require manual approval. |
| Update or remove plugins | Quit the affected client and the LumaPane tray app. Open the version you need. Under **客户端插件**, select **更新** (Update) or **卸载** (Uninstall). To clear the background too, select **恢复默认**. |

## Troubleshooting

- **The panel is missing.** Check that the plugin is enabled, then retry the [steps for your client](#open-the-panel-from-a-chat). If the panel loses its connection in Codex or Antigravity, click **重新连接** (Reconnect). This refreshes status without repeating the previous action. If that fails, close and reopen the panel. In Claude Code, use `/plugin` to check whether the Mod loaded. For remote SSH, WSL or cloud sessions, use the local Windows companion.
- **Volume or 4K controls are missing.** Quit the old version from the system tray and start 0.2.6. If the drawer has the new controls but the embedded panel does not, update the plugin under **客户端插件** (Client plugins), restart the client and reopen the panel.
- **Waiting for the engine or seeing a frozen wallpaper.** In settings, choose **自动检测** (Detect automatically) or **选择程序** (Select executable) and point to the active `wallpaper64.exe` or `wallpaper32.exe`. Confirm that the original project and all preset dependencies play in Wallpaper Engine. Press **F5** and apply again.
- **No wallpaper after applying.** In normal or enhanced mode, raise wallpaper opacity above 0% for the affected region. For underlay, lower that region's background opacity below 100%. Check the boundaries and give the right panel a nonzero width. For page layers, enter a workspace, verify the connection and set the mask below 100%. Check global pause and **仅在应用处于前台时显示** (Show only in foreground). Restore the target window, bring it to the front and disable Always on Top. For a terminal, check which window is bound.
- **The plugin cannot enable underlay.** Choose a desktop client. Exit page layers using **改用兼容模式**, or turn off Claude soft glow first. Approve the client in the companion and refresh or reopen the panel. Reapprove capture if LumaPane recovered the settings from a backup.
- **Region or text color controls are missing.** In the desktop client's panel, select the wallpaper currently enabled for that client. For manually sized regions, turn on **分区调节**. If controls are still missing, quit the client and exit LumaPane from the tray. Start the companion from the extracted 0.2.6 folder, update the matching plugin under **客户端插件** and reopen the client.
- **The selected text color has no effect.** Use 0.2.6 or later, choose **允许着色** in the companion and check that the wallpaper is visible. Check [the current mode and permission](#client-regions-and-text-color). Underlay may leave colored text unchanged. Page layers depend on the client's page structure.
- **Dim status lines or dark patches near an attachment** · R4 distinguishes the input field and profile cards from the graphics inside them. It applies to all four clients. If an edge still looks wrong, select **恢复默认** beside the text color, then turn off **自动增强文字对比度** to compare with the regular wallpaper. No change to Windows screenshot settings is needed.
- **Dark spots between letters or broken controls** · Check for **0.2.6 高刷修订版 R4** at the bottom of Settings. Download and verify the current ZIP, restart the companion and update the client plugins. R3 reduces false button detection in sidebars, paragraphs and code. Existing colors and opacity settings still apply.
- **Double wallpaper in an image preview** · Select **暂停全部** (Pause all) to check the source image and **恢复全部** (Resume all) afterwards. With authorized GPU text tinting, LumaPane tries to preserve pictures, avatars, thumbnails and buttons. Wallpaper and gradients alone do not analyze the client window. Tiny previews, edges and areas close to the panel color may still show wallpaper. The source file stays unchanged.
- **Slow scrolling or trails** · Check for **0.2.6 高刷修订版 R4** at the bottom of Settings. Update the client plugins and reopen the panel. Turning off adaptive contrast still leaves any fixed color in effect. To compare with native scrolling, select **恢复默认** beside the color in standard mode. The wallpaper and gradients stay on.
- **There is a yellow outline.** In the desktop companion or top-right drawer, enable **阅读渐变 → 隐藏捕获黄框** to request a borderless capture session for this client. It defaults to off and grants no access or system-wide privacy changes. [Windows may still show the border](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100) if permission is unavailable or another app requires it. Another recording or sharing session can keep the outline visible even after LumaPane stops.
- **High GPU usage.** Check [GPU balancing and sleep](#gpu-balancing-and-sleep) under **客户端插件 → 播放与窗口** (Client plugins → Playback and windows). You can lower the resolution limit, share one live wallpaper across apps or disable enhancement and underlay. For page layers, try a 24 or 15 fps cap.
- **Installation reports a file conflict.** Inspect and back up the existing folder. Preserve any custom files. Keep the Codex local marketplace in place at `%LOCALAPPDATA%\LumaPane\codex-market`. Remove personal paths from settings before sharing diagnostic information.

## Optional static theme for Antigravity

Antigravity Desktop 2.42.0 and later can use a standalone static theme for Home and Chat. The theme stays active after you quit LumaPane. See [Antigravity themes](https://antigravity.google/docs/themes/).

1. In the companion, select **Antigravity**, pick a wallpaper with a cover and choose **导出 Antigravity 静态主题** (Export Antigravity static theme). The export uses one wallpaper strength and omits region settings and custom text color. It uses overall or main-area wallpaper opacity in normal mode, the amount visible through the interface or main background in underlay mode, and the amount visible through the mask in page mode. If export is blocked, raise the wallpaper opacity or lower the relevant background opacity or mask. The ZIP contains a copy of the cover. Keep it for personal use.
2. Extract the ZIP to `%USERPROFILE%\.gemini\config\plugins\lumapane-local\`. Make sure the folder directly contains `plugin.json`. Back up any existing folder of the same name first.
3. Open **Plugins → Installed → LumaPane Local** and select **Apply**. To revert, open **Settings → Appearance → Preset** and choose **Default**.

## Acknowledgments

The idea for page layers draws on [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)). LumaPane implements page styling and wallpaper transport independently, without reusing that project's code.
