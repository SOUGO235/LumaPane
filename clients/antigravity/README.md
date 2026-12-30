# Antigravity 本地插件 · Antigravity local plugin

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## 在 Antigravity 中换壁纸

1. 在 Windows 上打开解压目录中的 `LumaPane.exe`，选择 **客户端插件 → Antigravity → 安装**。已有旧版时选择 **更新**。重启 Antigravity 桌面 App，打开新对话。
2. 通过侧面板的 **＋ → LumaPane** 边聊边选，或从 **Plugins → LumaPane** 打开全页，点 **浏览本机壁纸**。也可在新对话中输入 `/lumapane`，让技能请求调用 `open_lumapane`。
3. 选择 **Antigravity**，搜索或收藏项目，应用动态壁纸或静态封面。也可选择已手动绑定的终端。暂停和恢复影响桌面伴侣管理的所有背景。客户端可见搜索词、标题和缩略图。

### 只有文字或连接中断

CLI 和 IDE 提供文字提示。缺少内嵌界面支持时，`open_lumapane` 默认不会自动弹出独立选择器。可在桌面 App 检查 **Plugins → Installed → LumaPane** 是否已启用，或手动运行 `LumaPane.exe`。

内嵌面板中断时点 **重新连接**。重连只检查状态，不会重复提交之前的操作。若仍未连接，请关闭面板再打开。松开滑块时，面板会提交尚未发送的最后一个数值。

### 全局播放设置 · 0.2.6

展开 **Wallpaper Engine 播放**。**音量**（0%–100%）和 **静音** 会影响整个 Wallpaper Engine，包括桌面壁纸。静音保留原音量，调至 0% 静音，调高恢复。系统主音量和其他应用不变，Windows 混音器可能保留修改。快速拖动后以最后一次调整为准，若显示等待音频确认，请先检查引擎是否在播放有声壁纸。

**全局画质上限** 可选 720p、1080p（新配置默认）、1440p 或 4K。自动平衡默认开启，四端共用所选上限。持续高负载时可临时降档，有足够余量后逐档恢复。切档会重新加载动态壁纸。在桌面伴侣的 **客户端插件 → 播放与窗口** 关闭自动平衡后，可用 **全局渲染精度** 固定档位。 动态页面分层仅在实际渲染为 4K 时传送 3840 × 2160 帧，其他档位传送 1280 × 720 帧。

### 分区和客户端文字颜色

点 **浏览本机壁纸**，选中 Antigravity 当前已应用的壁纸。新控件只编辑本客户端，终端目标不可用。若控件缺失，请同步更新桌面伴侣和插件，再刷新面板。

- **普通 / 浅色增强** 仅显示壁纸时无需捕获客户端画面。打开 **分区调节** 后，各区独立调节壁纸不透明度（0%–85%），数值越高壁纸越明显。
- **壁纸打底** 需先在桌面伴侣为 Antigravity 单独授权并启用。此模式在本机 GPU 处理整个客户端窗口，不保存或上传捕获画面。打开 **分区调节** 后，各区调整底色不透明度（0%–100%），数值越低壁纸越明显。处理敏感内容前请关闭打底。

两种方式都可分别调节主区、侧栏、顶部栏、输入框、底栏和右栏。在 **分区边界** 按窗口比例对齐。左右栏占满全高，右栏默认宽 0%，调宽后才可见。输入框居中，宽度和高度可调，两侧归主区。

在 **客户端文字颜色** 里点预设色，或用拾色器选色、输入 `#RRGGBB`（如 `#E6EDF3`）后点 **应用**。**恢复默认** 清除自选色。0.2.6 中，先在桌面伴侣点 **允许着色**，普通和浅色增强即可在本机 GPU 上着色，可随时撤销。已授权的打底可给近中性文字着色，颜色相近的图标也可能变化。打底全部区域设为 100% 时不显示自选色。页面分层可调整支持区域的正文，避开代码、链接和按钮。

**阅读渐变**　点 **套用阅读布局** 按当前主区强度设置六区。点示意图中的区域定位滑块。分别调节 **向左加深** 和 **向下加深**，给侧栏和输入框加深背景。普通模式下先允许着色，留空颜色并开启 **自动增强文字对比度** 可跟随界面深浅，指定颜色后保留所选色。点 **恢复默认** 关闭增强。隐藏 Windows 捕获黄框的开关仅在桌面伴侣和快捷抽屉中提供，需系统允许。

### 页面分层（实验）

保存工作并从托盘彻底退出 Antigravity。在桌面伴侣点 **分层启动** 并确认，进入主工作区后刷新面板。可分别调整遮罩、会话区、侧栏、顶部栏、输入框、**底栏底色** 和壁纸柔化。引导页不接收壁纸。Antigravity 分层没有独立的消息气泡和右栏控件。帧率上限可选 15、24、30、45 或 60 fps，默认 30，实际帧率取决于壁纸源和设备。

分层通过匿名调试管道向页面添加临时样式并传送壁纸图像。调试接口有能力访问会话，插件无法自行连接。LumaPane 核对主程序签名和本机页面端口归属。若同一安装目录的 `language_server.exe` 无法验证 Google 签名且你不确定原因，请保留默认的 **否**。选择 **改用兼容模式** 可恢复窗口合成。详见[安全与隐私](../../SECURITY.md#zh-cn)。

### 安装内容与移除

[安装器](../../src/NativePlugins.cs)在 `%USERPROFILE%\.gemini\config\plugins\lumapane` 写入[插件清单](plugin.json)、[`/lumapane` 技能](skills/lumapane/SKILL.md)、`mcp_config.json`、`bin\LumaPane.exe` 和校验记录 `.lumapane-native.v1.json`。配置请求预先加载 `open_lumapane` 工具（`eager`）。插件的 `picker` 服务通过绝对路径启动该副本，使用 `--mcp antigravity` 和标准输入输出通信。只复制清单无法启动面板。

更新或卸载时，退出 Antigravity 和托盘里的 LumaPane，再从解压目录打开 **客户端插件**。遇到额外文件或手动修改时，请先检查并备份。卸载插件保留壁纸选择。另行导出的静态主题需单独管理。

<a id="en"></a>

## Change the wallpaper in Antigravity

1. On Windows, open the extracted `LumaPane.exe`, choose **客户端插件 → Antigravity → 安装** (Client plugins → Antigravity → Install) or **更新** (Update), then restart the Antigravity desktop app and open a new conversation.
2. Use **＋ → LumaPane** in the side panel to browse beside a chat, or open **Plugins → LumaPane** for a full page. Select **浏览本机壁纸** (Browse local wallpapers). You can also enter `/lumapane` in the new conversation to request `open_lumapane` through the skill.
3. Select **Antigravity**, search or favorite projects, then apply a live wallpaper or static cover. You can also select a manually bound terminal. Pause and resume affect all backgrounds managed by the desktop app. The host can see search terms, titles and thumbnails.

### Text replies and connection issues

The CLI and IDE provide text instructions. Without embedded UI support, `open_lumapane` leaves the separate picker closed by default. In the desktop app, check that **Plugins → Installed → LumaPane** is enabled. You can also run `LumaPane.exe` manually.

If the panel disconnects, select **重新连接** (Reconnect). This checks the current state without resubmitting the previous action. If needed, close and reopen the panel. When you release a slider, the panel submits the final value if it is still pending.

### Global playback · 0.2.6

Expand **Wallpaper Engine 播放** (Playback). **音量** (Volume, 0–100%) and **静音** (Mute) affect all of Wallpaper Engine, including desktop wallpaper. Mute preserves the previous level. Setting 0% mutes, and raising the level restores sound. System master volume and other apps stay unchanged. Windows may retain mixer changes. After a rapid drag, the last adjustment takes priority. If audio confirmation is pending, check that a wallpaper with sound is playing.

**全局画质上限** (Quality limit) offers 720p, 1080p (default for new configurations), 1440p and 4K. Automatic balancing is on by default. All clients share the selected limit. Sustained GPU load can temporarily reduce quality. Resolution returns in steps once capacity is available. Tier changes reload live wallpapers. Turn off balancing under **客户端插件 → 播放与窗口** in the companion to lock the resolution with **全局渲染精度**. Live page layers send 3840 × 2160 frames only when rendering at 4K and 1280 × 720 at other resolutions.

### Regions and client text color

Select **浏览本机壁纸** (Browse local wallpapers) and choose the wallpaper currently applied to Antigravity. The new controls edit this client directly and are unavailable for terminal targets. If missing, update the companion and plugin, then refresh the panel.

- **Standard mode and light enhancement** require no client capture for wallpaper alone. Enable **分区调节** (Regions) to adjust wallpaper opacity independently from 0% to 85%. Higher values show more wallpaper.
- **Underlay** requires separate approval for Antigravity in the companion. Enable **壁纸打底** (Underlay) there. The local GPU processes the entire client window without saving or uploading captured frames. Enable **分区调节** to adjust each region’s background opacity from 0% to 100%. Lower values show more wallpaper. Disable underlay before handling sensitive content.

Both modes support the main area, sidebar, top bar, composer, bottom bar and right panel. Under **分区边界** (Region boundaries), align them by window proportions. Both side panels run full height. Increase the right panel’s width from its 0% default to show it. The centered composer has adjustable width and height. Its margins belong to the main area.

For **客户端文字颜色** (Client text color), select a preset. To use a custom color, choose one with the picker or enter a `#RRGGBB` value such as `#E6EDF3`, then click **应用** (Apply). Select **恢复默认** (Restore default) to clear the color. In 0.2.6, choose **允许着色** in the desktop companion to tint neutral text in standard mode and light enhancement on the local GPU. Revoke access there at any time. An authorized underlay tints near-neutral text and may affect similar icons. Setting all background opacities to 100% also hides the tint. Page layers style body text in supported areas and skip code, links and buttons.

**Reading gradients**　Choose **套用阅读布局** to set up six regions around the existing main level. Click the region diagram to locate a slider. Adjust **向左加深** and **向下加深** to darken the sidebar and composer. After allowing tinting in standard mode, turn on **自动增强文字对比度** with no color to follow the client theme. A selected color stays fixed. **恢复默认** turns off adaptive contrast. Request a borderless Windows session from the desktop companion or drawer, subject to system permission.

### Experimental page layers

Save your work and quit Antigravity completely from the tray. In the companion, select **分层启动** (Launch with page layers) and confirm. Enter the main workspace and refresh the panel. Adjust the shade, conversation area, sidebar, top bar, composer, **底栏底色** (Bottom bar background) and wallpaper blur independently. Onboarding pages receive no wallpaper. Antigravity page layers have no separate bubble or right panel controls. Choose a cap of 15, 24, 30, 45 or 60 fps. The default is 30. The source and device limit the actual frame rate.

Page layers use an anonymous debugging pipe to add temporary styles and send wallpaper images to the page. The debugging interface can access session content. The plugin cannot initiate this connection. LumaPane checks the main executable's signature and ownership of the local page port. If the Google signature on the same installation's `language_server.exe` cannot be verified and you are unsure why, keep the default **No**. Select **改用兼容模式** (Switch to compatibility mode) to restore window compositing. See [Security and privacy](../../SECURITY.md#en).

### Installation and removal

The [installer](../../src/NativePlugins.cs) writes the [plugin manifest](plugin.json), [`/lumapane` skill](skills/lumapane/SKILL.md), `mcp_config.json`, `bin\LumaPane.exe` and the `.lumapane-native.v1.json` verification record to `%USERPROFILE%\.gemini\config\plugins\lumapane`. The configuration requests eager loading for `open_lumapane`. The plugin's `picker` service launches that copy by absolute path with `--mcp antigravity` and communicates over standard input and output. The manifest alone cannot start the panel.

To update or uninstall, quit Antigravity and the LumaPane tray app, then open **客户端插件** in the extracted app. Inspect and back up any extra files or edits first. Uninstalling keeps wallpaper choices. Manage any separately exported static themes independently.
