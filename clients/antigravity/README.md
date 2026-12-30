# Antigravity 本地插件 · Antigravity local plugin

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## 在 Antigravity 中换壁纸

1. 在 Windows 上打开解压目录中的 `LumaPane.exe`，选择 **客户端插件 → Antigravity → 安装**，然后重启 Antigravity 桌面 App。
2. 打开 **Plugins → LumaPane** 或侧面板的 **＋** 菜单，点 **浏览本机壁纸**。若该版本没有内嵌面板，可请求调用 `open_lumapane` 打开 Windows 选择器，或直接使用 LumaPane。CLI 和 IDE 的入口可能不同。
3. 选择 **Antigravity**，搜索或收藏项目，应用动态壁纸或静态封面。也可选择已手动绑定的终端。暂停和恢复影响桌面伴侣管理的所有背景。客户端可见搜索词、标题和缩略图。

### 显示方式与限制

- **兼容模式**支持常规启动。普通和浅色增强无需捕获客户端画面。GPU **壁纸打底**会处理整个客户端窗口，终端不可用。
  - **分区打底**需先在桌面伴侣中为 Antigravity 授权 **壁纸打底** 并勾选 **分区调节**。刷新 MCP 面板，选择壁纸，用四个滑块分别调节主区、侧栏、顶部栏和输入区的底色不透明度（0%–100%）。正在播放的壁纸即时更新，其他壁纸可先预调再应用。只有桌面伴侣能管理授权、开关分区或流畅打底、修改区域边界。若分区后仍只能调主区，请一并更新桌面伴侣和插件。
- **页面分层**需先保存工作并从托盘完全退出 Antigravity，再在 LumaPane 中点 **分层启动**。进入主工作区后刷新面板，分别调整遮罩、会话区、侧栏、顶部栏、输入框和壁纸柔化。引导页不接收壁纸。当前没有独立的消息气泡控件。帧率上限可选 15、24、30、45 或 60 fps，默认 30，实际帧率受壁纸源和设备性能限制。

分层通过匿名调试管道向页面添加临时样式并传送壁纸图像。调试接口有能力访问会话，插件无法自行连接。LumaPane 核对主程序签名和本机页面端口归属。若同一安装目录的 `language_server.exe` 无法验证 Google 签名且你不确定原因，请保留默认的 **否**。选择 **改用兼容模式** 可恢复窗口合成。详见[安全与隐私](../../SECURITY.md#zh-cn)。

### 安装内容与移除

[安装器](../../src/NativePlugins.cs)在 `%USERPROFILE%\.gemini\config\plugins\lumapane` 写入[插件清单](plugin.json)、`mcp_config.json`、`bin\LumaPane.exe` 和校验记录 `.lumapane-native.v1.json`。插件的 `picker` 服务通过绝对路径启动该副本，使用 `--mcp antigravity` 和标准输入输出通信。只复制清单无法启动面板。

更新或卸载时，退出 Antigravity 和托盘里的 LumaPane，再从解压目录打开 **客户端插件**。遇到额外文件或手动修改时，请先检查并备份。卸载插件保留壁纸选择。另行导出的静态主题需单独管理。

<a id="en"></a>

## Change the wallpaper in Antigravity

1. On Windows, open the extracted `LumaPane.exe`, choose **客户端插件 → Antigravity → 安装** (Client plugins → Antigravity → Install), then restart the Antigravity desktop app.
2. Open **Plugins → LumaPane** or use the side panel's **＋** menu. Select **浏览本机壁纸** (Browse local wallpapers). If your version lacks an embedded panel, ask it to call `open_lumapane` for the Windows picker or open LumaPane directly. CLI and IDE entry points may differ.
3. Select **Antigravity**, search or favorite projects, then apply a live wallpaper or static cover. You can also select a manually bound terminal. Pause and resume affect all backgrounds managed by the desktop app. The host can see search terms, titles and thumbnails.

### Display options and limits

- **Compatibility mode** works after a normal launch. Standard mode and light theme enhancement require no client capture. GPU **underlay** processes the entire client window and is unavailable for terminals.
  - **Underlay regions** require granting Antigravity access for **壁纸打底** and enabling **分区调节** in the companion. Refresh the MCP panel and choose a wallpaper. Use the four sliders to adjust the main area, sidebar, top bar and input area independently from 0% to 100%. Adjust the playing wallpaper live or set values for a different wallpaper before applying it. Only the companion can manage access, toggle region controls or smooth underlay, and change region boundaries. If you still see only the main area after enabling regions, update both the companion and the plugin.
- **Page layers** require saving your work, quitting Antigravity completely from the tray and selecting **分层启动** (Launch with page layers) in LumaPane. Enter the main workspace and refresh the panel to adjust the shade, conversation background, sidebar, top bar, composer and wallpaper blur separately. Onboarding pages receive no wallpaper. There is no separate message bubble control. Choose a cap of 15, 24, 30, 45 or 60 fps. The default is 30. The source and device limit the actual frame rate.

Page layers use an anonymous debugging pipe to add temporary styles and send wallpaper images to the page. The debugging interface can access session content. The plugin cannot initiate this connection. LumaPane checks the main executable's signature and ownership of the local page port. If the Google signature on the same installation's `language_server.exe` cannot be verified and you are unsure why, keep the default **No**. Select **改用兼容模式** (Switch to compatibility mode) to restore window compositing. See [Security and privacy](../../SECURITY.md#en).

### Installation and removal

The [installer](../../src/NativePlugins.cs) writes the [plugin manifest](plugin.json), `mcp_config.json`, `bin\LumaPane.exe` and the `.lumapane-native.v1.json` verification record to `%USERPROFILE%\.gemini\config\plugins\lumapane`. The plugin's `picker` service launches that copy by absolute path with `--mcp antigravity` and communicates over standard input and output. The manifest alone cannot start the panel.

To update or uninstall, quit Antigravity and the LumaPane tray app, then open **客户端插件** in the extracted app. Inspect and back up any extra files or edits first. Uninstalling keeps wallpaper choices. Manage any separately exported static themes independently.
