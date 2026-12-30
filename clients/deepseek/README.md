# LumaPane · DeepSeek Harness 0.2.5

[中文](#中文) · [English](#english)

## 中文

适用于 Windows 10/11 x64 的官方 **DeepSeek Harness 桌面版**。已按 0.3.0 桌面包的插件接口适配。仅使用右上角快捷抽屉时，无需安装内嵌面板。

1. 在 Steam 中启动 Wallpaper Engine，运行一次 DeepSeek Harness，然后完全退出 DeepSeek。
2. 打开 **LumaPane → 客户端插件 → DeepSeek Harness → 安装**。安装时使用 DeepSeek 自带的 `dsh plugin --profile desktop` 离线注册本地插件。无需 npm 账号。
3. 重新打开 DeepSeek。在侧栏底部的设置上方点 **LumaPane** 图标，在右侧打开面板。点 **浏览本机壁纸**，选中一张后点 **应用到 DeepSeek Harness**。关闭面板会释放面板连接，已应用的壁纸继续显示。
4. 选中当前壁纸后，打开 **分区调节**，分别调整主区、左侧栏、顶部栏、输入区、底栏和右栏。右栏宽度默认为 0，调大后再设透明度。
5. 在桌面伴侣或快捷抽屉的 **客户端文字颜色** 中点 **允许着色**，返回面板刷新。点预设、确认拾色，或输入 `#RRGGBB` 并点 **应用**。**恢复默认** 停止处理，**撤销着色授权** 可取消记住的权限。

在 DeepSeek Harness 中，内嵌插件优先使用客户端自己的文字样式，文字随内容一起滚动。看到 **已由 DeepSeek 原生文字样式着色** 时，额外的 GPU 文字层已关闭。 此时关闭侧栏面板仍可保持字色。插件断开或版本不兼容时，可使用已授权的本机 GPU 着色。显卡着色在移动区域暂时保留原字色，停稳后自动恢复，减少叠字和跳动。近灰色图标可能变色，小字或彩色文字可能保持原色。窗口不可见或壁纸完全隐藏时会暂停着色。壁纸打底需独立授权。当前不提供调试式页面分层、会话指令或终端内嵌面板。音量、静音、暂停和画质上限仍是全局设置。

**排查与移除**　请确认使用官方安装的客户端及默认 desktop 配置。若面板长时间未操作后连接过期，请关闭面板再点侧栏图标。安装、更新和卸载前完全退出 DeepSeek，在 LumaPane 中执行对应操作。若遇到同名包或文件冲突，安装程序会保留文件。插件包位于 `%USERPROFILE%\.lumapane\deepseek\lumapane`。不要直接把源码目录加入客户端，配套的可执行文件由伴侣部署。可先撤销字色和打底权限，再卸载。

## English

For the official **DeepSeek Harness Desktop** on Windows 10/11 x64. The integration targets the desktop plugin interfaces bundled with 0.3.0. The quick drawer also works without installing the panel.

1. Start Wallpaper Engine in Steam. Launch Harness once and quit it completely.
2. Open **LumaPane → 客户端插件 (Client plugins) → DeepSeek Harness → 安装 (Install)**. The companion uses the bundled `dsh plugin --profile desktop` command to register the local package offline.
3. Restart Harness. Select **LumaPane** above Settings at the bottom of the sidebar. In the panel on the right, choose **浏览本机壁纸** (Browse local wallpapers), select an item and click **应用到 DeepSeek Harness** (Apply). Closing the panel releases its connection and keeps your wallpaper active.
4. Select your current wallpaper, then enable **分区调节** to adjust the main area, left sidebar, top bar, input, footer and right panel. Increase the right panel’s default width of zero before adjusting its opacity.
5. In the companion or drawer choose **客户端文字颜色 → 允许着色** (Client text color → Allow tinting) and refresh the panel. Choose a preset, confirm the color picker or apply a `#RRGGBB` value. **恢复默认** stops processing. **撤销着色授权** revokes saved consent.

In DeepSeek Harness the installed plugin applies the client’s own label colors so text scrolls with the page. **已由 DeepSeek 原生文字样式着色** confirms that the separate GPU tint layer has stopped. The color persists when the picker closes. The approved GPU path can take over when the plugin is unavailable. While an area scrolls, GPU tinting lets the client draw its original text there. Tinting resumes once the area settles to reduce ghosting. Neutral icons may change and small or colored text may remain unchanged. Processing pauses when the window or wallpaper is hidden. Underlay needs separate approval. Harness has no debug page layers, chat commands or terminal panel in this integration. Volume, mute, pause and the resolution limit are global.

**Troubleshooting and removal**　Use the official installation and the default desktop profile. Close and reopen an idle panel if its connection expires. Fully exit Harness before installing, updating or uninstalling in LumaPane. The companion preserves conflicting files and registrations. The local package lives at `%USERPROFILE%\.lumapane\deepseek\lumapane`. Install through the companion so the matching helper is included. Revoke tint and underlay permissions before uninstalling if desired.
