# LumaPane · 首次验收 / First-run checklist

[中文](#中文) · [English](#english) · [安全与隐私 / Security and privacy](../SECURITY.md)

## 中文

用一张已下载、能正常播放的内置动态壁纸和一个空白工作区测试。看实际客户端窗口，封面预览只能模拟效果。**想避开已登录会话的调试权限，三端都用原图标正常启动，跳过「分层启动」。** 普通模式无需捕获客户端画面。

- [ ] **接入。** 启动 Wallpaper Engine 和 `LumaPane.exe`，在 **客户端插件** 中安装需要的插件，重启对应客户端。Claude 桌面版的 Code 新会话输入 `/lumapane`，Antigravity 打开 **Plugins → LumaPane**，Codex 新会话请求调用 `open_lumapane`。若弹出本机选择器，说明可在桌面选壁纸，内嵌面板仍待验证。
- [ ] **实际播放。** 在桌面伴侣选一个客户端，取消 **改用静态封面**，选壁纸并点 **应用到…**。普通模式下把 **壁纸不透明度** 从 18% 调到 52%，壁纸应更明显，0% 时隐藏。调回 18%，检查滚动、输入和点击，确认其他客户端与桌面背景未变。
- [ ] **打底授权（选测，三端）。** 在桌面伴侣点 **壁纸打底**，首次选 **否** 应保持关闭。如同意再开启。授权覆盖该客户端当前及未来的匹配主窗口，整个窗口画面在本机显卡处理，可能出现系统捕获边框。深色主题勾选 **深色界面**。
- [ ] **分区打底（选测）。** 勾选 **分区调节**，点 **恢复分区预设**。主区、侧栏、顶部栏、输入区应依次为 **20%、56%、38%、54%**。只把主区调到 100%，主区应恢复原底色，侧栏仍可透出壁纸。降至 0% 检查空白处。若边缘错位，展开 **区域边界** 手动对齐。默认左栏宽 24%，右侧顶部高 8%、底部高 18%。
- [ ] **插件分区（选测）。** 刷新对应客户端的内置面板，选中正在播放的壁纸。分别调整四区底色，每次应只改变所选区域。再选另一张壁纸，先预调侧栏，应用前不应改变当前壁纸。最后点 **撤销授权**，再次开启应重新询问，选 **否**。
- [ ] **页面分层（选测，仅 Codex、Antigravity）。** 新进程仍可能使用已登录的资料，调试接口能访问会话。只在接受此权限时保存工作、从托盘彻底退出客户端，再点 **分层启动**。遇到签名警告请选 **否** 并检查安装。进入受支持的工作区后应用壁纸，分别试调会话区、侧栏、顶部栏和输入框。Codex 还可检查用户气泡和展开的工具面板。仅看到 **已连接 · 本机管道** 不能确认效果。
- [ ] **帧率（选测）。** 动态分层时把 **动态壁纸帧率上限** 从 30 调到 60，每档等待几秒，看客户端名称下的读数。它统计约两秒内页面确认绘制的平均帧率，重复画面也可能计入。打底另有 **流畅打底 · 60 帧**。两种模式都可能受壁纸源和硬件限制。
- [ ] **恢复。** 试点 **暂停全部 → 恢复全部**。分层用户先点 **断开分层**，需要窗口效果时选 **改用兼容模式**，完全退出客户端后从原图标重开。若用过 Claude 的原生柔光，在 `/lumapane` 中单独点 **停用柔光**，原主题不会自动还原。点 **恢复默认** 清除当前目标的壁纸选择，打底权限需另行撤销。右键托盘图标选 **退出并释放壁纸**，仅关闭主窗口默认仍会在托盘运行。

详见[使用指南](使用指南.md)。

## English

Test with a downloaded, working animated Wallpaper Engine scene in an empty workspace. Check the actual client window. Cover previews are simulations. **To avoid debugger access to signed-in sessions, launch all three clients from their usual shortcuts and skip 分层启动.** Normal mode requires no client capture.

- [ ] **Connect.** Start Wallpaper Engine and `LumaPane.exe`. Install the plugins you need under **客户端插件** and restart those clients. Enter `/lumapane` in a new Claude Desktop Code session, open **Plugins → LumaPane** in Antigravity, or ask Codex to call `open_lumapane` in a new session. If the desktop picker opens, desktop selection is available. The embedded panel remains unverified.
- [ ] **Play.** In the companion, choose one client, clear **改用静态封面**, choose a wallpaper and click **应用到…**. In normal mode, raise **壁纸不透明度** from 18% to 52%. The wallpaper should become stronger and disappear at 0%. Return to 18%. Check scrolling, typing and clicking. Other clients and the desktop should be unchanged.
- [ ] **Grant capture access (optional, all three).** Select **壁纸打底** in the companion. Decline with **否** first and confirm the option stays off. Enable it again only if you consent. Permission covers current and future matching main windows of that app. The local GPU processes the entire window. Windows may show a capture border. For a dark theme, check **深色界面**.
- [ ] **Test regions (optional).** Check **分区调节**, then click **恢复分区预设**. Expect **20%, 56%, 38% and 54%** for the main area, sidebar, top bar and input area respectively. Set only the main area to 100%. Its original background should return while the sidebar can still show the wallpaper. Try 0% over empty space. Adjust **区域边界** if edges are misaligned. Defaults are a 24% wide left column and top and bottom bands of 8% and 18% on the right.
- [ ] **Check plugin regions (optional).** Refresh the client’s embedded panel and select the playing wallpaper. Change each of the four opacities independently. Only the selected area should change each time. Select a different wallpaper and adjust its sidebar. The active wallpaper should remain unchanged until you apply the new one. Click **撤销授权**, retry and decline the new prompt.
- [ ] **Test page layers (optional, Codex and Antigravity only).** A fresh process can still use your signed-in profile. The debugging interface can access conversations. If you accept this, save work, fully quit the client from the tray and select **分层启动**. Decline signature warnings with **否** and check the installation. Apply a wallpaper in a supported workspace. Test conversation, sidebar, top bar and input backgrounds separately. Codex also has controls for user bubbles and the expanded tools pane. **已连接 · 本机管道** alone confirms only a connection.
- [ ] **Check speed (optional).** In live page mode, change **动态壁纸帧率上限** from 30 to 60. Allow several seconds at each setting. The readout under the client name averages acknowledged page draws over about two seconds and may count repeats. GPU background mode has its own **流畅打底 · 60 帧** switch. The source and hardware can limit both modes.
- [ ] **Restore.** Try **暂停全部 → 恢复全部**. For page layers, click **断开分层** and select **改用兼容模式** if you want window effects. Fully quit the client and reopen it from its usual shortcut. If using Claude's color theme, select **停用柔光** in `/lumapane` separately. Previous themes require manual restoration. **恢复默认** clears the selected client's wallpaper. Revoke capture permission separately. Right-click the tray icon and select **退出并释放壁纸** to exit. Closing the main window normally leaves the companion running.

See the [English guide](Guide.en.md).
