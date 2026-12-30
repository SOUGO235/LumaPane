# LumaPane · DeepSeek Harness 0.2.5

[中文](#中文) · [English](#english)

## 中文

适用于 Windows 10/11 x64 的官方 **DeepSeek Harness 桌面版**。已按 0.3.0 桌面包的插件接口适配。仅使用右上角快捷抽屉时，无需安装内嵌面板。

1. 在 Steam 中启动 Wallpaper Engine，运行一次 DeepSeek Harness，然后完全退出 DeepSeek。
2. 打开 **LumaPane → 客户端插件 → DeepSeek Harness → 安装**。安装时使用 DeepSeek 自带的 `dsh plugin --profile desktop` 离线注册本地插件。无需 npm 账号。
3. 重新打开 DeepSeek。在侧栏底部的设置上方点 **LumaPane** 图标，在右侧打开面板。点 **浏览本机壁纸**，选中一张后点 **应用到 DeepSeek Harness**。关闭面板会释放面板连接，已应用的壁纸继续显示。
4. 选中当前壁纸后，打开 **分区调节**，分别调整主区、左侧栏、顶部栏、输入区、底栏和右栏。右栏宽度默认为 0，调大后再设透明度。
5. 在桌面伴侣或快捷抽屉的 **客户端文字颜色** 中点 **允许着色**，返回面板刷新。点预设、确认拾色，或输入 `#RRGGBB` 并点 **应用**。**正在着色** 表示已有画面显示。**恢复默认** 停止处理，**撤销着色授权** 可取消记住的权限。

普通模式和浅色增强的文字着色会在本机 GPU 上处理获准的主窗口。近灰色图标可能变色，小字或彩色文字可能保持原色。窗口不可见或壁纸完全隐藏时会暂停着色。壁纸打底需独立授权。当前不提供调试式页面分层、会话指令或终端内嵌面板。音量、静音、暂停和画质上限仍是全局设置。

**排查与移除**　请确认使用官方安装的客户端及默认 desktop 配置。若面板长时间未操作后连接过期，请关闭面板再点侧栏图标。安装、更新和卸载前完全退出 DeepSeek，在 LumaPane 中执行对应操作。若遇到同名包或文件冲突，安装程序会保留文件。插件包位于 `%USERPROFILE%\.lumapane\deepseek\lumapane`。不要直接把源码目录加入客户端，配套的可执行文件由伴侣部署。可先撤销字色和打底权限，再卸载。

## English

For the official **DeepSeek Harness Desktop** on Windows 10/11 x64. The integration targets the desktop plugin interfaces bundled with 0.3.0. The quick drawer also works without installing the panel.

1. Start Wallpaper Engine in Steam. Launch Harness once and quit it completely.
2. Open **LumaPane → 客户端插件 (Client plugins) → DeepSeek Harness → 安装 (Install)**. The companion uses the bundled `dsh plugin --profile desktop` command to register the local package offline.
3. Restart Harness. Select **LumaPane** above Settings at the bottom of the sidebar. In the panel on the right, choose **浏览本机壁纸** (Browse local wallpapers), select an item and click **应用到 DeepSeek Harness** (Apply). Closing the panel releases its connection and keeps your wallpaper active.
4. Select your current wallpaper, then enable **分区调节** to adjust the main area, left sidebar, top bar, input, footer and right panel. Increase the right panel’s default width of zero before adjusting its opacity.
5. In the companion or drawer choose **客户端文字颜色 → 允许着色** (Client text color → Allow tinting) and refresh the panel. Choose a preset, confirm the color picker or apply a `#RRGGBB` value. **正在着色** confirms a visible result. **恢复默认** stops processing. **撤销着色授权** revokes saved consent.

In standard and enhanced modes the local GPU processes authorized main windows. Neutral icons may change and small or colored text may remain unchanged. Processing pauses when the window or wallpaper is hidden. Underlay needs separate approval. Harness has no debug page layers, chat commands or terminal panel in this integration. Volume, mute, pause and the resolution limit are global.

**Troubleshooting and removal**　Use the official installation and the default desktop profile. Close and reopen an idle panel if its connection expires. Fully exit Harness before installing, updating or uninstalling in LumaPane. The companion preserves conflicting files and registrations. The local package lives at `%USERPROFILE%\.lumapane\deepseek\lumapane`. Install through the companion so the matching helper is included. Revoke tint and underlay permissions before uninstalling if desired.
