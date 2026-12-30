# Codex 本地插件 · Codex local plugin

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## 在 Codex 中换壁纸

1. 使用带插件命令的 Windows 版 Codex。打开解压目录中的 `LumaPane.exe`，选择 **客户端插件 → Codex → 安装**。已有旧版时选择 **更新**。重启 Codex 后新建本地对话，安装前的对话可能没有新工具。
2. 想边聊边选壁纸，先找右侧面板的 **＋ → LumaPane**。部分版本在 **＋ → Plugins** 下列出插件。也可在新对话输入 `$`，搜索 `lumapane` 并选择 `$lumapane:lumapane` 技能，或直接说“请调用 `open_lumapane` 打开壁纸面板”。具体显示位置由 Codex 决定。
3. 点 **浏览本机壁纸**，搜索或收藏项目，选择 **Codex** 并应用壁纸。插件也可用于已手动绑定的终端。暂停和恢复会影响桌面伴侣管理的全部背景。客户端可见面板中的搜索词、标题和缩略图。

### 打开全页或恢复连接

要在 Codex 全页浏览，安装并启用插件后，在桌面伴侣的 **客户端插件 → Codex** 一栏点 **打开全页**。也可在解压目录中运行 `.\LumaPane.exe --open-codex-panel`，或按 **Win + R**，粘贴 `codex://plugins/lumapane@lumapane-local/app/open_lumapane` 并回车。这些入口都会请求 Codex 打开插件全页。显示壁纸库无需开启页面分层。

如果只收到文字，请先检查插件是否已启用，再试全页入口。缺少内嵌界面支持时，`open_lumapane` 默认不会自动弹出 Windows 选择器，可手动运行 `LumaPane.exe`。面板中断时点 **重新连接**，它只检查状态，不会重做上一项操作。仍未连接时关闭面板再打开。松开滑块时，面板会提交尚未发送的最后一个数值。

### 全局播放设置 · 0.2.6

展开 **Wallpaper Engine 播放**。**音量**（0%–100%）和 **静音** 会影响整个 Wallpaper Engine，包括桌面壁纸。静音保留原音量，调至 0% 静音，调高恢复。系统主音量和其他应用不变，Windows 混音器可能保留修改。快速拖动后以最后一次调整为准，若显示等待音频确认，请先检查引擎是否在播放有声壁纸。

**全局画质上限** 可选 720p、1080p（新配置默认）、1440p 或 4K。自动平衡默认开启，四端共用所选上限。持续高负载时可临时降档，有足够余量后逐档恢复。切档会重新加载动态壁纸。在桌面伴侣的 **客户端插件 → 播放与窗口** 关闭自动平衡后，可用 **全局渲染精度** 固定档位。 动态页面分层仅在实际渲染为 4K 时传送 3840 × 2160 帧，其他档位传送 1280 × 720 帧。

从 0.2.0、0.2.1、0.2.2 或 0.2.3 升级时，安装器会核验旧版受管文件和安装记录。核验通过后点 **更新**。如提示冲突，请先检查并备份手动改动。

### 分区和客户端文字颜色

点 **浏览本机壁纸**，选中 Codex 当前已应用的壁纸。新控件只编辑本客户端，终端目标不可用。若控件缺失，请同步更新桌面伴侣和插件，再刷新面板。

- **普通 / 浅色增强** 仅显示壁纸时无需捕获客户端画面。打开 **分区调节** 后，各区独立调节壁纸不透明度（0%–85%），数值越高壁纸越明显。
- **壁纸打底** 需先在桌面伴侣为 Codex 单独授权并启用。此模式在本机 GPU 处理整个客户端窗口，不保存或上传捕获画面。打开 **分区调节** 后，各区调整底色不透明度（0%–100%），数值越低壁纸越明显。处理敏感内容前请关闭打底。

两种方式都可分别调节主区、侧栏、顶部栏、输入框、底栏和右栏。在 **分区边界** 按窗口比例对齐。左右栏占满全高，右栏默认宽 0%，调宽后才可见。输入框居中，宽度和高度可调，两侧归主区。

在 **客户端文字颜色** 里点预设色，或用拾色器选色、输入 `#RRGGBB`（如 `#E6EDF3`）后点 **应用**。**恢复默认** 清除自选色。0.2.6 中，先在桌面伴侣点 **允许着色**，普通和浅色增强即可在本机 GPU 上着色，可随时撤销。已授权的打底可给近中性文字着色，颜色相近的图标也可能变化。打底全部区域设为 100% 时不显示自选色。页面分层可调整支持区域的正文，避开代码、链接和按钮。

**阅读渐变**　点 **套用阅读布局** 按当前主区强度设置六区。点示意图中的区域定位滑块。分别调节 **向左加深** 和 **向下加深**，给侧栏和输入框加深背景。普通模式下先允许着色，留空颜色并开启 **自动增强文字对比度** 可跟随界面深浅，指定颜色后保留所选色。点 **恢复默认** 关闭增强。隐藏 Windows 捕获黄框的开关仅在桌面伴侣和快捷抽屉中提供，需系统允许。

### 页面分层（实验）

保存工作并从托盘彻底退出 Codex。在桌面伴侣点 **分层启动** 并确认，进入主工作区后刷新面板。可分别调整遮罩、会话区、侧栏、顶部栏、输入框、**底栏底色** 和壁纸柔化。Codex 还支持用户消息气泡和右侧工具面板。帧率上限可选 15、24、30、45 或 60 fps，默认 30，实际帧率取决于壁纸源和设备。

页面分层通过匿名调试管道向匹配的主页面添加临时样式并传送壁纸图像。调试接口有能力访问会话。插件无法发起此连接。**断开分层**保留偏好，**改用兼容模式**恢复窗口合成。详见[安全与隐私](../../SECURITY.md#zh-cn)。

### 安装内容与移除

[安装器](../../src/CodexPlugin.cs)验证桌面版自带的 `codex.exe` 签名，通过它注册 `lumapane@lumapane-local`。本机市场位于 `%LOCALAPPDATA%\LumaPane\codex-market`。本目录提供[市场清单](.agents/plugins/marketplace.json)、[插件清单](plugins/lumapane/.codex-plugin/plugin.json)、[`$lumapane:lumapane` 技能](plugins/lumapane/skills/lumapane/SKILL.md)和 [MCP 模板](plugins/lumapane/.mcp.json.in)。安装时另写 `bin\LumaPane.exe` 独立副本、指向该副本的配置和 `managed.v1` 校验记录。插件以 `--mcp codex` 通过标准输入输出通信。请保留本机市场目录。

Codex CLI 管理 `CODEX_HOME` 下的配置和缓存，默认目录为 `%USERPROFILE%\.codex`。安装器会检查 `config.toml` 中的同名记录。更新或卸载时，请沿用相同的 `CODEX_HOME`，退出 Codex 和托盘里的 LumaPane，再从解压目录打开 **客户端插件**。卸载时 CLI 移除插件和本机市场，LumaPane 清理核对过的受管文件，保留壁纸选择。若文件被占用或改动，先关闭相关进程并备份修改。

开发参考 · [插件清单](https://developers.openai.com/plugins/build/plugins) · [界面入口](https://developers.openai.com/plugins/build/extensions) · [MCP Apps 资源](https://developers.openai.com/plugins/build/chatgpt-ui)

<a id="en"></a>

## Change the wallpaper in Codex

1. Use Codex for Windows with a bundled CLI that supports plugin commands. Open the extracted `LumaPane.exe` and select **客户端插件 → Codex → 安装** (Client plugins → Codex → Install) or **更新** (Update). Restart Codex and start a new local conversation. Earlier conversations may lack newly installed tools.
2. To browse beside a chat, look for **＋ → LumaPane** in the right panel. Some versions list plugins under **＋ → Plugins**. You can also type `$` in the new conversation, search for `lumapane` and select the `$lumapane:lumapane` skill. Alternatively, ask “Call `open_lumapane` to open the wallpaper panel.” Codex controls where the panel appears.
3. Select **浏览本机壁纸** (Browse local wallpapers), search or favorite a project, select **Codex** and apply the wallpaper. The panel also supports a manually bound terminal. Pause and resume affect every background managed by the desktop app. The host can see panel searches, titles and thumbnails.

### Open the full page or reconnect

With the plugin installed and enabled, choose **客户端插件 → Codex → 打开全页** (Client plugins → Codex → Open full page) in the companion. You can also run `.\LumaPane.exe --open-codex-panel` from the extracted folder. Alternatively, press **Win + R**, paste `codex://plugins/lumapane@lumapane-local/app/open_lumapane` and press Enter. All three methods ask Codex to open the plugin’s full page. Browsing the library works independently of page layers.

If you only get a text reply, check that the plugin is enabled and try the full page. Without embedded UI support, `open_lumapane` leaves the Windows picker closed by default. You can open `LumaPane.exe` manually. If the panel disconnects, select **重新连接** (Reconnect). This checks the current state without repeating the previous action. If needed, close and reopen the panel. When you release a slider, the panel submits the final value if it is still pending.

### Global playback · 0.2.6

Expand **Wallpaper Engine 播放** (Playback). **音量** (Volume, 0–100%) and **静音** (Mute) affect all of Wallpaper Engine, including desktop wallpaper. Mute preserves the previous level. Setting 0% mutes, and raising the level restores sound. System master volume and other apps stay unchanged. Windows may retain mixer changes. After a rapid drag, the last adjustment takes priority. If audio confirmation is pending, check that a wallpaper with sound is playing.

**全局画质上限** (Quality limit) offers 720p, 1080p (default for new configurations), 1440p and 4K. Automatic balancing is on by default. All clients share the selected limit. Sustained GPU load can temporarily reduce quality. Resolution returns in steps once capacity is available. Tier changes reload live wallpapers. Turn off balancing under **客户端插件 → 播放与窗口** in the companion to lock the resolution with **全局渲染精度**. Live page layers send 3840 × 2160 frames only when rendering at 4K and 1280 × 720 at other resolutions.

To migrate from 0.2.0, 0.2.1, 0.2.2 or 0.2.3, let the installer verify the managed files and installation record, then select **更新** (Update). If it reports a conflict, inspect and back up any manual edits first.

### Regions and client text color

Select **浏览本机壁纸** (Browse local wallpapers) and choose the wallpaper currently applied to Codex. The new controls edit this client directly and are unavailable for terminal targets. If missing, update the companion and plugin, then refresh the panel.

- **Standard mode and light enhancement** require no client capture for wallpaper alone. Enable **分区调节** (Regions) to adjust wallpaper opacity independently from 0% to 85%. Higher values show more wallpaper.
- **Underlay** requires separate approval for Codex in the companion. Enable **壁纸打底** (Underlay) there. The local GPU processes the entire client window without saving or uploading captured frames. Enable **分区调节** to adjust each region’s background opacity from 0% to 100%. Lower values show more wallpaper. Disable underlay before handling sensitive content.

Both modes support the main area, sidebar, top bar, composer, bottom bar and right panel. Under **分区边界** (Region boundaries), align them by window proportions. Both side panels run full height. Increase the right panel’s width from its 0% default to show it. The centered composer has adjustable width and height. Its margins belong to the main area.

For **客户端文字颜色** (Client text color), select a preset. To use a custom color, choose one with the picker or enter a `#RRGGBB` value such as `#E6EDF3`, then click **应用** (Apply). Select **恢复默认** (Restore default) to clear the color. In 0.2.6, choose **允许着色** in the desktop companion to tint neutral text in standard mode and light enhancement on the local GPU. Revoke access there at any time. An authorized underlay tints near-neutral text and may affect similar icons. Setting all background opacities to 100% also hides the tint. Page layers style body text in supported areas and skip code, links and buttons.

**Reading gradients**　Choose **套用阅读布局** to set up six regions around the existing main level. Click the region diagram to locate a slider. Adjust **向左加深** and **向下加深** to darken the sidebar and composer. After allowing tinting in standard mode, turn on **自动增强文字对比度** with no color to follow the client theme. A selected color stays fixed. **恢复默认** turns off adaptive contrast. Request a borderless Windows session from the desktop companion or drawer, subject to system permission.

### Experimental page layers

Save your work and quit Codex completely from the tray. In the companion, select **分层启动** (Launch with page layers) and confirm. Enter the main workspace and refresh the panel. Adjust the shade, conversation area, sidebar, top bar, composer, **底栏底色** (Bottom bar background) and wallpaper blur independently. Codex also supports user message bubbles and the right tools pane. Choose a cap of 15, 24, 30, 45 or 60 fps. The default is 30. The source and device limit the actual frame rate.

Page layers use an anonymous debugging pipe to add temporary styles and send wallpaper images to the matching main page. The debugging interface can access session content. The plugin cannot initiate this connection. **断开分层** (Disconnect layers) keeps your preferences. **改用兼容模式** (Switch to compatibility mode) restores window compositing. See [Security and privacy](../../SECURITY.md#en).

### Installation and removal

The [installer](../../src/CodexPlugin.cs) verifies the signature of the bundled `codex.exe` and uses it to register `lumapane@lumapane-local`. The local marketplace lives in `%LOCALAPPDATA%\LumaPane\codex-market`. This source folder contains a [marketplace manifest](.agents/plugins/marketplace.json), [plugin manifest](plugins/lumapane/.codex-plugin/plugin.json), [`$lumapane:lumapane` skill](plugins/lumapane/skills/lumapane/SKILL.md) and [MCP template](plugins/lumapane/.mcp.json.in). Installation adds a separate `bin\LumaPane.exe`, configuration pointing to that copy and a `managed.v1` verification record. The plugin runs with `--mcp codex` over standard input and output. Keep the local marketplace directory in place.

The Codex CLI manages settings and cache in `CODEX_HOME`, which defaults to `%USERPROFILE%\.codex`. The installer checks `config.toml` for conflicting registrations. To update or remove the plugin, keep the same `CODEX_HOME`, quit Codex and the LumaPane tray app, then open **客户端插件** in the extracted app. On removal the CLI unregisters the plugin and marketplace. LumaPane removes verified managed files and keeps wallpaper choices. If files are busy or modified, close the relevant processes and back up your edits.

Developer references · [Plugin manifest](https://developers.openai.com/plugins/build/plugins) · [UI entry points](https://developers.openai.com/plugins/build/extensions) · [MCP Apps resources](https://developers.openai.com/plugins/build/chatgpt-ui)
