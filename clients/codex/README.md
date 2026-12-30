# Codex 本地插件 · Codex local plugin

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## 在 Codex 中换壁纸

1. 使用带插件命令的 Windows 版 Codex。打开解压目录中的 `LumaPane.exe`，选择 **客户端插件 → Codex → 安装**，然后重启 Codex。
2. 在新会话输入“请调用 `open_lumapane` 打开本机壁纸面板。”支持 MCP Apps 的版本可以显示内嵌面板。若只收到文字回复，请查看 Windows 选择器，或直接打开 LumaPane。
3. 搜索或收藏项目，选择 **Codex** 并应用壁纸。插件也可用于已手动绑定的终端。暂停和恢复会影响桌面伴侣管理的全部背景。客户端可见面板中的搜索词、标题和缩略图。

### 两种显示方式

- **兼容模式**支持常规启动。普通和浅色增强无需捕获客户端画面。GPU **壁纸打底**会处理整个客户端窗口，终端不可用。
  - **分区打底**需先在桌面伴侣中为 Codex 授权 **壁纸打底** 并勾选 **分区调节**。刷新 MCP 面板，选择壁纸，用四个滑块分别调节主区、侧栏、顶部栏和输入区的底色不透明度（0%–100%）。正在播放的壁纸即时更新，其他壁纸可先预调再应用。只有桌面伴侣能管理授权、开关分区或流畅打底、修改区域边界。若分区后仍只能调主区，请一并更新桌面伴侣和插件。
- **页面分层**需先保存工作并从托盘完全退出 Codex，再在 LumaPane 中点 **分层启动**。进入主工作区后刷新面板，可分别调整遮罩、会话区、侧栏、顶部栏、输入框、用户消息气泡、右侧工具面板及壁纸柔化。动态帧率上限为 15、24、30、45 或 60 fps，默认 30，实际帧率受壁纸源和设备性能限制。

页面分层通过匿名调试管道向匹配的主页面添加临时样式并传送壁纸图像。调试接口有能力访问会话。插件无法发起此连接。**断开分层**保留偏好，**改用兼容模式**恢复窗口合成。详见[安全与隐私](../../SECURITY.md#zh-cn)。

### 安装内容与移除

[安装器](../../src/CodexPlugin.cs)验证桌面版自带的 `codex.exe` 签名，通过它注册 `lumapane@lumapane-local`。本机市场位于 `%LOCALAPPDATA%\LumaPane\codex-market`。本目录的[市场清单](.agents/plugins/marketplace.json)、[插件清单](plugins/lumapane/.codex-plugin/plugin.json)和 [MCP 模板](plugins/lumapane/.mcp.json.in)供审阅。安装时另写 `bin\LumaPane.exe` 独立副本、指向该副本的配置和 `managed.v1` 校验记录。插件以 `--mcp codex` 通过标准输入输出通信。请保留本机市场目录。

Codex CLI 管理 `CODEX_HOME` 下的配置和缓存，默认目录为 `%USERPROFILE%\.codex`。安装器会检查 `config.toml` 中的同名记录。更新或卸载时，请沿用相同的 `CODEX_HOME`，退出 Codex 和托盘里的 LumaPane，再从解压目录打开 **客户端插件**。卸载时 CLI 移除插件和本机市场，LumaPane 清理核对过的受管文件，保留壁纸选择。若文件被占用或改动，先关闭相关进程并备份修改。

开发参考 · [插件清单](https://developers.openai.com/plugins/build/plugins) · [界面入口](https://developers.openai.com/plugins/build/extensions) · [MCP Apps 资源](https://developers.openai.com/plugins/build/chatgpt-ui)

<a id="en"></a>

## Change the wallpaper in Codex

1. Use Codex for Windows with a bundled CLI that supports plugin commands. Open the extracted `LumaPane.exe`, select **客户端插件 → Codex → 安装** (Client plugins → Codex → Install), then restart Codex.
2. In a new session, ask “Call `open_lumapane` to open the local wallpaper picker.” Versions with MCP Apps support can display an embedded panel. If you only get a text reply, look for the Windows picker or open LumaPane directly.
3. Search or favorite a project, select **Codex** and apply the wallpaper. The panel also supports a manually bound terminal. Pause and resume affect every background managed by the desktop app. The host can see panel searches, titles and thumbnails.

### Display options

- **Compatibility mode** works after a normal launch. Standard mode and light theme enhancement require no client capture. GPU **underlay** processes the entire client window and is unavailable for terminals.
  - **Underlay regions** require granting Codex access for **壁纸打底** and enabling **分区调节** in the companion. Refresh the MCP panel and choose a wallpaper. Use the four sliders to adjust the main area, sidebar, top bar and input area independently from 0% to 100%. Adjust the playing wallpaper live or set values for a different wallpaper before applying it. Only the companion can manage access, toggle region controls or smooth underlay, and change region boundaries. If you still see only the main area after enabling regions, update both the companion and the plugin.
- **Page layers** require saving your work, quitting Codex completely from the tray and selecting **分层启动** (Launch with page layers) in LumaPane. Enter the main workspace and refresh the panel. Adjust the wallpaper shade, conversation background, sidebar, top bar, composer, user message bubbles, right tool pane and wallpaper blur independently. Live frame rate caps are 15, 24, 30, 45 or 60 fps, with 30 as the default. The source and device limit the actual frame rate.

Page layers use an anonymous debugging pipe to add temporary styles and send wallpaper images to the matching main page. The debugging interface can access session content. The plugin cannot initiate this connection. **断开分层** (Disconnect layers) keeps your preferences. **改用兼容模式** (Switch to compatibility mode) restores window compositing. See [Security and privacy](../../SECURITY.md#en).

### Installation and removal

The [installer](../../src/CodexPlugin.cs) verifies the signature of the bundled `codex.exe` and uses it to register `lumapane@lumapane-local`. The local marketplace lives in `%LOCALAPPDATA%\LumaPane\codex-market`. This source folder contains a [marketplace manifest](.agents/plugins/marketplace.json), [plugin manifest](plugins/lumapane/.codex-plugin/plugin.json) and [MCP template](plugins/lumapane/.mcp.json.in) for review. Installation adds a separate `bin\LumaPane.exe`, configuration pointing to that copy and a `managed.v1` verification record. The plugin runs with `--mcp codex` over standard input and output. Keep the local marketplace directory in place.

The Codex CLI manages settings and cache in `CODEX_HOME`, which defaults to `%USERPROFILE%\.codex`. The installer checks `config.toml` for conflicting registrations. To update or remove the plugin, keep the same `CODEX_HOME`, quit Codex and the LumaPane tray app, then open **客户端插件** in the extracted app. On removal the CLI unregisters the plugin and marketplace. LumaPane removes verified managed files and keeps wallpaper choices. If files are busy or modified, close the relevant processes and back up your edits.

Developer references · [Plugin manifest](https://developers.openai.com/plugins/build/plugins) · [UI entry points](https://developers.openai.com/plugins/build/extensions) · [MCP Apps resources](https://developers.openai.com/plugins/build/chatgpt-ui)
