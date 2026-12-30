# LumaPane for Claude Code

[中文](#中文) · [English](#english)

## 中文

在 Windows 上打开解压目录中的 `LumaPane.exe`，选择 **客户端插件 → Claude Code → 安装** 或 **更新**。回到 Claude 桌面端的 **Code** 标签页或本机 Claude Code 终端，先执行 `/reload-plugins`，再输入 `/lumapane`。当其他插件未占用命令名时，也可使用兼容别名 `/open_lumapane`。如果还看不到命令，请新建本地会话。远程 SSH、WSL 和无界面会话不在支持范围内。

**没有封面时，点标题就能选图。** Claude 桌面端内置的部分旧版 Code 引擎（包括 2.1.335）无法显示图片卡片。从 0.2.1 起，LumaPane 会改用可点击的文字列表，支持图片的新版仍显示封面。桌面面板的显示能力取决于应用内置的引擎，单独升级终端 CLI 无法改变它。如果面板因空间不足而未显示，请加宽窗口，打开 **LumaPane** 标签并点 **刷新**。

| 模式 | 支持范围 | 可调内容 |
| --- | --- | --- |
| 动态壁纸 | 本机 Claude 桌面或手动绑定的终端 | 壁纸不透明度、浅色增强、布局、聚焦显示 |
| 壁纸打底 | 仅 Claude 桌面，需在 LumaPane 中授权 | 全窗口或分区底色、客户端文字颜色 |
| 原生柔光 · 封面配色 | 仅本机 Code 桌面会话 | 用户消息、Claude 回复、玻璃底色的不透明度 |

### 全局播放设置 · 0.2.6

支持 `AbovePrompt` 的客户端可点输入框上方的 **LumaPane**。快捷按钮会等待其他扩展的异步内容，若未显示可用 `/lumapane`。

在 **音量 (%)** 中输入 0 至 100 的整数并提交，或按 **−5**、**+5** 微调。**静音** 保留原音量，输入 0 静音，调高或点 **解除静音** 恢复。操作会影响整个 Wallpaper Engine，包括桌面壁纸。系统主音量和其他应用不变，Windows 混音器可能保留修改。

**画质上限** 可选 720p、1080p（新配置默认）、1440p 或 4K。自动平衡默认开启，四端共用所选上限。持续高负载时可临时降档，有足够余量后逐档恢复。切档会重新加载动态壁纸。在桌面伴侣的 **客户端插件 → 播放与窗口** 关闭自动平衡后，可用 **渲染分辨率** 固定档位。 面板显示上次刷新时的档位。Claude 使用窗口合成，原生柔光仍只使用封面配色。

### 选择和播放壁纸

1. 启动 Wallpaper Engine。在面板顶部选择“Claude 桌面”或“终端窗口”。默认目标与当前客户端一致。输入关键词并回车，可按类型、收藏或桌面在用状态筛选。每页最多六项。桌面端点标题或封面，终端用数字键选择。终端浏览会跳过图标和封面传输。
2. 用加减按钮微调“壁纸不透明度”，或输入 0 至 85 的整数并回车。快捷档为轻柔 10%、标准 18%、醒目 36%、浓郁 52%。Claude 桌面首次默认 36%，终端首次默认 18%。0% 会隐藏壁纸并释放渲染资源，超过 40% 可能让小字变淡。
3. 白色界面可以开启“浅色增强”以保持深色文字清晰。此项默认关闭，可独立调节。开启后可能增加 GPU 占用，设备不支持时会回到普通叠加。调整当前已启用项目的不透明度或浅色增强会立即更新该目标，并保留全局暂停状态。其他项目先在面板预调。
4. 选择填满、完整或拉伸布局，按需切换仅聚焦时显示，然后点“应用动态壁纸”。不支持动态播放的项目会显示原因。“已选择”表示已保存选择，实际播放还取决于 Wallpaper Engine 和窗口状态。
5. 网页壁纸可能运行脚本并访问网络。请核对项目后决定是否允许。首次绑定终端时按提示在 10 秒内手动切到目标窗口，已绑定时沿用原窗口。完成后点“刷新”。
6. “暂停全部”和“恢复全部”影响所有 LumaPane 目标。暂停期间点“保存选择”不会恢复播放，需手动点“恢复全部”。“清除当前窗口背景”仅清除所选目标的背景。按 Esc 或点“关闭”收起面板。

### 分区和客户端文字颜色

在 Claude 桌面版的本地 **Code** 标签页打开 `/lumapane`，选择 **Claude 桌面** 和当前已应用的壁纸。新控件直接修改该客户端，终端里不显示。若缺少控件，请先更新桌面伴侣和插件，再点 **刷新**。

1. 点 **分区调节 · 关** 开启分区。普通和浅色增强模式仅显示壁纸时无需捕获客户端画面。**主区壁纸不透明度** 和 **分区参数** 里的其他区域可设 0%–85%，越高壁纸越明显。
2. 想透出壁纸并保留文字，点 **打开桌面版**，在完整窗口单独授权并启用 **壁纸打底**。回到面板点 **刷新**。深色主题可开 **深色客户端**。打底调的是底色不透明度（0%–100%），越低壁纸越明显。用 **调节区域** 选主区、侧栏、顶部栏或输入区，用 **分区参数** 选底栏和右栏。填百分比后点 **更新**。
3. 在 **分区参数** 对齐边界。左右栏占满全高，右栏默认宽 0%，调宽后才可见。输入框居中，宽度和高度可调，两侧归主区，底栏独立。分区按窗口比例估算，布局变化后可手动调整。
4. 用 **文字预设** 选色，或在 **文字色 #RRGGBB** 输入如 `#E6EDF3` 并点 **应用**。点 **恢复默认** 清除自选色。0.2.6 中，先在桌面伴侣点 **允许着色**，普通和浅色增强即可在本机 GPU 上着色，可随时撤销。Claude 不支持页面分层。普通着色和已授权打底都能调整近灰色笔画，相似颜色的图标也可能变化。若所有区域底色都为 100%，字色也不显示。

**阅读渐变**　点 **套用阅读布局** 按当前主区强度设置六区。在 **向左加深** 和 **向下加深** 输入 0–100 后点 **更新**。普通模式下先允许着色，留空颜色并开启 **自动对比度** 可跟随界面深浅，指定颜色后保留所选色。点 **恢复默认** 关闭增强。隐藏 Windows 捕获黄框的开关仅在桌面伴侣和快捷抽屉中提供，需系统允许。

打底默认关闭。启用后，本机 GPU 处理整个 Claude 窗口，LumaPane 不保存或上传捕获画面。Windows 可能显示捕获边框。处理敏感内容前请关闭打底。

在桌面伴侣的 **壁纸打底** 下勾选 **流畅打底 · 60 帧**，可将动态壁纸的取帧目标从默认约 30 帧/秒提高到 60 帧/秒。共用同一张动态壁纸的打底窗口按较高档位取帧，可能增加 GPU 占用和耗电。实际帧率取决于壁纸和设备。静态封面不会触发高速刷新。

关闭分区后，**界面底色不透明度** 统一调整全窗口，默认 20%。可点 0%、20%、45%、100% 快捷档。关闭打底后可继续使用普通叠加。

### 原生柔光与分区不透明度

1. 在桌面端 Code 标签页选“Claude 桌面”。先清除该目标的窗口背景，选择有封面的壁纸，在“原生柔光 · 封面配色”下点“从封面取色”。本机会将封面配色简化成矢量渐变。效果仅使用颜色，不显示原图或动态画面。
2. 查看预览后点“确认替换主题”或“取消”。**Code 会话只有一个共享主题。确认会替换原主题的背景、消息样式和声音等设置，停用后无法自动还原。** Claude 没有提供完整的当前主题查询或历史记录。插件检测到其他主题时会停止接管。
3. Claude 确认本插件的背景后，可在“分区不透明度”下分别调整三项。用户消息和 Claude 回复各自可选 0%、20%、45%、70%、100%，默认各 45%。玻璃底色可选 0%、20%、42%、70%、100%，默认 42%。玻璃底色控制整个会话面板的底色，无法单独指定原生侧栏。客户端可能为保证可读性而保留自己的颜色。
4. 点“停用柔光”后再应用动态壁纸。只有当前会话确认背景属于本插件时才提供停用按钮。若无法确认归属，结束该会话即可。柔光不修改系统主题、客户端文件或终端外观。

### 安装内容与隐私

LumaPane 将 `.claude-plugin/plugin.json`、`hooks/hooks.json`、`hooks/register.js` 和配套的 `bin/LumaPane.exe` 安装到 `%CLAUDE_CONFIG_DIR%\skills\lumapane`。默认位置为 `%USERPROFILE%\.claude\skills\lumapane`。请通过 LumaPane 管理和移除插件。单独复制脚本无法读取壁纸库。

会话启动时仅注册命令。面板调用固定的本地宿主 `bin/LumaPane.exe --native claude`，通过 UTF-8 JSON 标准输入输出交换搜索词、项目标识、显示参数、标题、缩略图、颜色值和状态。插件不读取聊天内容，不请求模型，也不联网。面板内容可能被同一会话的其他客户端或已授权的第三方 Mod 观察。Wallpaper Engine 和网页项目的联网行为独立于插件。

面板字体由 Claude 或终端决定，[原生文本接口](https://github.com/anthropics/claude-code/blob/main/mods/types/claude-code.d.ts#L19934-L19972) 无法为面板单独指定 Google Sans。请使用支持 [Mods](https://code.claude.com/docs/en/plugins/mods/overview) 的本地版本。原生柔光需要支持[对话样式和背景](https://code.claude.com/docs/en/plugins/mods/interface#combine-a-style-with-colors-or-a-backdrop)的 Code 引擎，建议 2.1.329 或更新版本。下方开发测试使用模拟宿主，无需接触真实窗口。

## English

On Windows, open the extracted `LumaPane.exe` and choose **客户端插件 → Claude Code → 安装** (Client plugins → Claude Code → Install) or **更新** (Update). In the **Code** tab in Claude Desktop or a local Claude Code terminal, run `/reload-plugins`, then `/lumapane`. The compatibility alias `/open_lumapane` is available when no other plugin has claimed it. If the command is still missing, start a new local session. SSH, WSL and headless sessions are unsupported.

**No covers? Select a title.** Some older Code engines bundled with Claude Desktop, including 2.1.335, cannot display image cards. Since 0.2.1, LumaPane has used a clickable text list on those engines. Supported versions retain cover previews. The bundled engine determines what the desktop panel can display. Updating the standalone CLI alone leaves it unchanged. If there is too little room for the panel, widen the window, open the **LumaPane** tab and select **刷新** (Refresh).

| Mode | Where it works | Controls |
| --- | --- | --- |
| Live wallpaper | Claude Desktop or a manually bound terminal | Wallpaper opacity, light boost, fit and focus |
| Wallpaper underlay | Claude Desktop with explicit permission in LumaPane | Whole-window or per-region background opacity and client text color |
| Native glow | A local desktop Code session | Separate opacity for user messages, Claude replies and panel glass |

### Global playback · 0.2.6

On clients supporting `AbovePrompt`, select **LumaPane** above the prompt. The shortcut waits for other extensions to render asynchronous content. Use `/lumapane` if the button is missing.

Enter a whole number from 0 to 100 under **音量 (%)** (Volume) and submit, or adjust in steps of five with **−5** and **+5**. **静音** (Mute) preserves the previous level. Enter 0 to mute, then raise the level or select **解除静音** (Unmute) to restore sound. This affects all of Wallpaper Engine, including desktop wallpaper. System master volume and other apps stay unchanged. Windows may retain mixer changes.

**画质上限** (Quality limit) offers 720p, 1080p (default for new configurations), 1440p and 4K. Automatic balancing is on by default. All clients share the selected limit. Sustained GPU load can temporarily reduce quality. Resolution returns in steps once capacity is available. Tier changes reload live wallpapers. Turn off balancing under **客户端插件 → 播放与窗口** in the companion to lock the resolution with **渲染分辨率**. The panel shows the last reported resolution. Claude uses window compositing. Native glow still uses only the cover colors.

### Choose and play a wallpaper

1. Start Wallpaper Engine. The target initially matches your client. Select Claude Desktop or a terminal, enter search terms and press Enter. Filter by type, favorites or the current desktop selection. Each page contains up to six items. Click a title or cover on desktop or use a number key in the terminal. Terminal browsing skips icons and thumbnails.
2. Use the step buttons or enter an integer from 0 to 85 for wallpaper opacity. Presets are 10%, 18%, 36% and 52%. New Claude Desktop profiles start at 36% and terminal profiles at 18%. Zero hides the wallpaper and releases rendering resources. Values over 40% can make small text harder to read.
3. Light boost is off by default. It helps dark text remain readable on white interfaces. It can increase GPU use and falls back to ordinary compositing on unsupported systems. Changes to opacity and light boost take effect immediately on the enabled wallpaper without changing the global pause state. Edits to other projects are staged until you apply them.
4. Choose cover, contain or stretch, adjust the focus-only option and select **应用动态壁纸** to apply. The panel explains why an unsupported project cannot play. A saved selection still needs Wallpaper Engine and a matching window for playback.
5. Web wallpapers can run scripts and access the network. Review the project before confirming. For the first terminal binding, switch to the intended window within ten seconds of the prompt. Subsequent changes reuse the bound terminal. Refresh the panel after confirmation.
6. Pause and resume affect all LumaPane targets. Saving a choice while paused leaves playback paused until you resume. Clearing a background affects only the selected target. Close the panel with Esc or the close button.

### Regions and client text color

Open `/lumapane` in a local Claude Desktop **Code** tab. Select **Claude 桌面** (Claude Desktop) and the currently applied wallpaper. The new controls edit that client directly and are hidden in terminals. If missing, update the companion and plugin, then select **刷新** (Refresh).

1. Select **分区调节 · 关** (Regions off) to enable regions. Standard mode and light enhancement require no client capture for wallpaper alone. Adjust **主区壁纸不透明度** (Main wallpaper opacity) and the other regions under **分区参数** (Region settings) from 0% to 85%. Higher values show more wallpaper.
2. For underlay, select **打开桌面版** (Open companion), grant Claude access and enable **壁纸打底** (Underlay). Refresh the panel. Enable **深色客户端** for a dark theme. Underlay adjusts background opacity from 0% to 100%. Lower values show more wallpaper. Select the main area, sidebar, top bar or input area under **调节区域** (Choose region). Use **分区参数** for the bottom bar and right panel. Enter a percentage and select **更新** (Update).
3. Align boundaries under **分区参数**. The side panels run full height. Increase the right panel’s width from its 0% default to show it. The centered input area has adjustable width and height. Its margins belong to the main area. The bottom bar is separate. Adjust these proportions manually after layout changes.
4. Pick a **文字预设** (Text preset) or enter a color such as `#E6EDF3` under **文字色 #RRGGBB**, then select **应用** (Apply). Select **恢复默认** (Restore default) to clear it. In 0.2.6, choose **允许着色** in the desktop companion to tint neutral text in standard mode and light enhancement on the local GPU. Revoke access there at any time. Claude supports tinting in authorized underlay too. Page layers are unavailable. Similar icons may also change. Setting every background to 100% hides the tint as well.

**Reading gradients**　Choose **套用阅读布局** to set up six regions around the existing main level. Enter 0–100 in **向左加深** and **向下加深**, then click **更新**. After allowing tinting in standard mode, turn on **自动对比度** with no color to follow the client theme. A selected color stays fixed. **恢复默认** turns off adaptive contrast. Request a borderless Windows session from the desktop companion or drawer, subject to system permission.

Underlay starts off. Once enabled, it processes the entire Claude window on the local GPU. LumaPane does not save or upload captured frames. Windows may show a capture border. Disable underlay before handling sensitive content.

In the companion, enable **流畅打底 · 60 帧** (Smooth underlay) under **壁纸打底** to raise the live wallpaper target from about 30 fps to 60 fps. Underlay windows sharing the same live wallpaper use the higher rate, which can increase GPU use and power consumption. Actual playback depends on the source and hardware. Static covers do not trigger high-rate refresh.

With regions off, **界面底色不透明度** (Interface background opacity) covers the whole window and defaults to 20%. Presets are 0%, 20%, 45% and 100%. Turn off underlay to return to ordinary compositing.

### Native glow and opacity controls

1. Choose Claude Desktop in a local Code session. Clear the window background for that target. Select a project with a cover, then choose **从封面取色** under **原生柔光 · 封面配色**. LumaPane creates a vector gradient from the cover’s colors. It shows neither the original image nor live playback.
2. Review the preview. Choose **确认替换主题** to confirm, or **取消** to cancel. **A Code session has one shared theme. Confirming replaces the previous backdrop, message styles and sounds. Turning glow off cannot restore the previous theme.** Claude provides no complete theme ownership query or history. LumaPane steps aside when it detects another theme.
3. After Claude confirms the scene, adjust **用户消息** for user messages and **Claude 回复** for replies independently. Each offers 0%, 20%, 45%, 70% and 100%, with 45% as the default. **玻璃底色** sets panel glass opacity to 0%, 20%, 42%, 70% or 100%, initially 42%. It affects the session panels together. Independent sidebar opacity is unavailable. Claude can retain its own colors for readability.
4. Use **停用柔光** before switching to a live wallpaper. The button appears only after Claude identifies the current scene as LumaPane’s. If the scene cannot be verified, end the session. Glow leaves the system theme, client files and terminal appearance unchanged.

### Installation and privacy

LumaPane installs `.claude-plugin/plugin.json`, `hooks/hooks.json`, `hooks/register.js` and the matching `bin/LumaPane.exe` in `%CLAUDE_CONFIG_DIR%\skills\lumapane`, normally `%USERPROFILE%\.claude\skills\lumapane`. Manage or remove the client through LumaPane. The scripts need the matching local companion to read the wallpaper library.

At session startup the mod only registers its commands. The panel calls the fixed local executable `bin/LumaPane.exe --native claude` and exchanges UTF-8 JSON over standard input and output. This includes search terms, project IDs, display settings, titles, thumbnails, color values and status. The mod does not read chats, request a model or use the network. Other clients in the same session and authorized third-party mods may observe the panel. Wallpaper Engine and web projects have their own network behavior.

Claude or the terminal controls the panel font. The [native text API](https://github.com/anthropics/claude-code/blob/main/mods/types/claude-code.d.ts#L19934-L19972) cannot select Google Sans for this panel. Use a current local version supporting [Mods](https://code.claude.com/docs/en/plugins/mods/overview). Native glow requires [message styles and backdrops](https://code.claude.com/docs/en/plugins/mods/interface#combine-a-style-with-colors-or-a-backdrop) in the embedded Code engine, preferably 2.1.329 or newer.

## 开发验证 / Development checks

在本目录运行以下命令。测试使用合成数据和模拟宿主，验证插件交互和主题参数。桌面实际绘制效果需单独核对。测试覆盖 Claude Code 2.1.335 和 2.1.356。

Run these commands in this directory. The [official test kit](https://code.claude.com/docs/en/plugins/mods/test) uses synthetic fixtures and stubbed host calls to check the controls and theme arguments. Actual desktop rendering requires a separate visual check. Tested with Claude Code 2.1.335 and 2.1.356.

```powershell
claude plugin validate --strict .
claude plugin test .
```
