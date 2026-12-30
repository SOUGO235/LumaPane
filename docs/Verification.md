# LumaPane · 首次验收 / First-run checklist

[中文](#中文) · [English](#english) · [安全与隐私 / Security and privacy](../SECURITY.md)

## 中文

用一张已下载、能正常播放的内置动态壁纸和一个空白工作区测试。看实际客户端窗口，封面预览只能模拟效果。**想避开已登录会话的调试权限，三端都用原图标正常启动，跳过「分层启动」。** 普通模式无需捕获客户端画面。

- [ ] **接入。** 启动 Wallpaper Engine 和 `LumaPane.exe`，在 **客户端插件** 中安装或更新插件。保存工作，重启对应客户端。升级后核对之前选择的壁纸和不透明度。
- [ ] **Codex 右栏。** 在本地新会话中从对话右侧的 **＋** 找到 **LumaPane**，确认对话仍然可见。点 **浏览本机壁纸**，翻页、收起，再打开。在新会话里选中 `$lumapane:lumapane` 也能请求打开。另测 **打开全页**，将两种入口分开验收。
- [ ] **Claude Code。** 在桌面版的本地 **Code** 标签页输入 `/reload-plugins`，再试 `/lumapane` 和 `/open_lumapane`。选择一个标题，确认显示应用按钮。内置引擎 2.1.335 显示文字列表。
- [ ] **Antigravity。** 在桌面 App 的侧面板点 **＋ → LumaPane**，确认能打开图库。另在新对话试 `/lumapane`。CLI 和 IDE 只显示文字指引。仅有文字回复、桌面伴侣窗口或“已安装”标记均不足以确认内嵌面板可用。
- [ ] **实际播放。** 在桌面伴侣选一个客户端，取消 **改用静态封面**，选壁纸并点 **应用到…**。普通模式下把 **壁纸不透明度** 从 18% 调到 52%，壁纸应更明显，0% 时隐藏。调回 18%，检查滚动、输入和点击，确认其他客户端与桌面背景未变。
- [ ] **打底授权（选测，三端）。** 在桌面伴侣点 **壁纸打底**，首次选 **否** 应保持关闭。如同意再开启。授权覆盖该客户端当前及未来的匹配主窗口，整个窗口画面在本机显卡处理，可能出现系统捕获边框。深色主题勾选 **深色界面**。
- [ ] **分区打底（选测）。** 勾选 **分区调节**，点 **恢复分区预设**。主区、侧栏、顶部栏、输入区应依次为 **20%、56%、38%、54%**。只把主区调到 100%，主区应恢复原底色，侧栏仍可透出壁纸。降至 0% 检查空白处。若边缘错位，展开 **区域边界** 手动对齐。默认左栏宽 24%，右侧顶部高 8%、底部高 18%。
- [ ] **插件分区（选测）。** 刷新对应客户端的内置面板，选中正在播放的壁纸。分别调整四区底色，每次应只改变所选区域。再选另一张壁纸，先预调侧栏，应用前不应改变当前壁纸。最后点 **撤销授权**，再次开启应重新询问，选 **否**。
- [ ] **页面分层（选测，仅 Codex、Antigravity）。** 新进程仍可能使用已登录的资料，调试接口能访问会话。只在接受此权限时保存工作、从托盘彻底退出客户端，再点 **分层启动**。遇到签名警告请选 **否** 并检查安装。进入受支持的工作区后应用壁纸，分别试调会话区、侧栏、顶部栏和输入框。Codex 还可检查用户气泡和展开的工具面板。仅看到 **已连接 · 本机管道** 不能确认效果。
- [ ] **帧率（选测）。** 动态分层时把 **动态壁纸帧率上限** 从 30 调到 60，每档等待几秒，看客户端名称下的读数。它统计约两秒内页面确认绘制的平均帧率，重复画面也可能计入。打底另有 **流畅打底 · 60 帧**。两种模式都可能受壁纸源和硬件限制。
- [ ] **恢复。** 试点 **暂停全部 → 恢复全部**。分层用户先点 **断开分层**，需要窗口效果时选 **改用兼容模式**，完全退出客户端后从原图标重开。若用过 Claude 的原生柔光，在 `/lumapane` 中单独点 **停用柔光**，原主题不会自动还原。点 **恢复默认** 清除当前目标的壁纸选择，打底权限需另行撤销。右键托盘图标选 **退出并释放壁纸**，仅关闭主窗口默认仍会在托盘运行。

### 0.2.3 选测

这些是待核验步骤。建议用独立测试配置。声音操作会影响桌面壁纸，Windows 混音器可能保留修改。开始前记下原设置，测试后手动恢复。

- [ ] 在 **客户端插件 → 播放与窗口** 或内置面板，将有声壁纸音量设为 20%。在 Windows 混音器核对 Wallpaper Engine 的音量，系统主音量和其他应用应保持原样。试 **静音 → 取消静音**，应恢复 20%。再调到 0%，确认静音，调高后应恢复声音。如果只提示等待音频确认，暂不判定成功。
- [ ] 在 Codex 或 Antigravity 面板快速拖动音量滑块，停在 15%。等同步结束，检查旧回复没有让控件跳回，刷新后再核对混音器。
- [ ] 新配置应默认 1080p。依次试 720p、1080p、1440p、4K，再调回原档。检查动态壁纸重新加载，其他客户端刷新后档位一致。动态页面分层仅在 4K 档传送 3840 × 2160 帧，其他档均为 1280 × 720。只看到 4K 按钮或帧率读数无法验证帧尺寸。
- [ ] 若有旧版测试环境，分别核对 Codex 受管插件从 0.2.0、0.2.1、0.2.2 更新时能识别原记录。Claude Code 支持 `AbovePrompt` 时，检查其他扩展的内容和 **LumaPane** 按钮能同时显示，点击后能打开面板。

### GPU 优化选测 · 本地分支

仅适用于 `perf/gpu-budget` 的本地构建，已发布的 0.2.3 不含这些优化。以下是预期行为。可用无声动态壁纸和普通模式检查，无需开启窗口捕获或页面分层。

- [ ] **持续负载与误判。** 在 **客户端插件 → 播放与窗口** 开启 **自动平衡显卡负载**，将上限设为 1080p 或更高。短暂峰值或仅其他应用繁忙时应保持原档。总负载持续偏高且壁纸引擎占用明显时，当前档位应降低，所选上限不变。显示 **等待显卡负载数据** 时暂不下结论。
- [ ] **恢复与切档。** 负载持续回落且余量足够后，应逐档恢复，允许冷却时间。关闭自动平衡，切换分辨率再调回，确认重载后保持所选档位，未出现重复播放窗口。
- [ ] **休眠与共享。** 开启 **最小化或完全遮挡 6 秒后释放闲置渲染窗口**。两个客户端用同一张壁纸，仅遮住一部分时应继续播放。最小化其中一个，另一个应继续播放。两端都隐藏且没有预览时，约 6 秒后应释放闲置渲染窗口。重新显示任一端应恢复播放。
- [ ] **托盘与预览。** 动态预览同一张壁纸，再关闭主窗口到托盘或持续遮住预览区。预览应停止，可见客户端继续播放。重新打开主窗口不应自动重启预览。核对桌面壁纸、客户端选图、透明度、音量和静音状态均未被自动改写。

开发者可在源码根目录按需运行 `.\build.ps1 -Test` 做离线检查，或用 `node tools/TestLayerVisibility.js` 模拟页面隐藏与恢复。另有可选的 `.\build.ps1 -GpuTests`，需启动 Wallpaper Engine。它会打开自己的无声网页壁纸测试窗口，不捕获客户端画面，也不调整音量或静音。

详见[使用指南](使用指南.md)。

## English

Test with a downloaded, working animated Wallpaper Engine scene in an empty workspace. Check the actual client window. Cover previews are simulations. **To avoid debugger access to signed-in sessions, launch all three clients from their usual shortcuts and skip 分层启动.** Normal mode requires no client capture.

- [ ] **Connect.** Start Wallpaper Engine and `LumaPane.exe`. Under **客户端插件**, install or update the plugins you need. Save work and restart those clients. After upgrading, check the existing wallpaper and opacity settings.
- [ ] **Codex side panel.** In a new local conversation, open **+** on the right and choose **LumaPane**. Verify the conversation stays visible. Select **浏览本机壁纸**, page through the library, collapse it and reopen it. Also try the `$lumapane:lumapane` skill in a new conversation. Test **打开全页** (Open full page) separately.
- [ ] **Claude Code.** In a local Desktop **Code** tab run `/reload-plugins`. Try both `/lumapane` and `/open_lumapane`. Select a title and check for an Apply button. The bundled 2.1.335 engine shows a text list.
- [ ] **Antigravity.** In the desktop app's side panel, select **+ → LumaPane** and browse the library. Also try `/lumapane` in a new conversation. The CLI and IDE give text guidance only. A text reply, a companion window or an installation badge alone does not verify the embedded UI.
- [ ] **Play.** In the companion, choose one client, clear **改用静态封面**, choose a wallpaper and click **应用到…**. In normal mode, raise **壁纸不透明度** from 18% to 52%. The wallpaper should become stronger and disappear at 0%. Return to 18%. Check scrolling, typing and clicking. Other clients and the desktop should be unchanged.
- [ ] **Grant capture access (optional, all three).** Select **壁纸打底** in the companion. Decline with **否** first and confirm the option stays off. Enable it again only if you consent. Permission covers current and future matching main windows of that app. The local GPU processes the entire window. Windows may show a capture border. For a dark theme, check **深色界面**.
- [ ] **Test regions (optional).** Check **分区调节**, then click **恢复分区预设**. Expect **20%, 56%, 38% and 54%** for the main area, sidebar, top bar and input area respectively. Set only the main area to 100%. Its original background should return while the sidebar can still show the wallpaper. Try 0% over empty space. Adjust **区域边界** if edges are misaligned. Defaults are a 24% wide left column and top and bottom bands of 8% and 18% on the right.
- [ ] **Check plugin regions (optional).** Refresh the client’s embedded panel and select the playing wallpaper. Change each of the four opacities independently. Only the selected area should change each time. Select a different wallpaper and adjust its sidebar. The active wallpaper should remain unchanged until you apply the new one. Click **撤销授权**, retry and decline the new prompt.
- [ ] **Test page layers (optional, Codex and Antigravity only).** A fresh process can still use your signed-in profile. The debugging interface can access conversations. If you accept this, save work, fully quit the client from the tray and select **分层启动**. Decline signature warnings with **否** and check the installation. Apply a wallpaper in a supported workspace. Test conversation, sidebar, top bar and input backgrounds separately. Codex also has controls for user bubbles and the expanded tools pane. **已连接 · 本机管道** alone confirms only a connection.
- [ ] **Check speed (optional).** In live page mode, change **动态壁纸帧率上限** from 30 to 60. Allow several seconds at each setting. The readout under the client name averages acknowledged page draws over about two seconds and may count repeats. GPU background mode has its own **流畅打底 · 60 帧** switch. The source and hardware can limit both modes.
- [ ] **Restore.** Try **暂停全部 → 恢复全部**. For page layers, click **断开分层** and select **改用兼容模式** if you want window effects. Fully quit the client and reopen it from its usual shortcut. If using Claude's color theme, select **停用柔光** in `/lumapane` separately. Previous themes require manual restoration. **恢复默认** clears the selected client's wallpaper. Revoke capture permission separately. Right-click the tray icon and select **退出并释放壁纸** to exit. Closing the main window normally leaves the companion running.

### Optional 0.2.3 checks

These steps are a checklist. Use a separate test profile where possible. Audio controls affect desktop wallpaper, and Windows may retain mixer changes. Note your original settings and restore them manually afterwards.

- [ ] With a wallpaper that plays sound, set the volume to 20% under **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) or in an embedded panel. Check Wallpaper Engine in Windows Volume Mixer. System master volume and other apps should stay unchanged. Mute and unmute to confirm 20% returns. Set 0% to mute, then raise the level to restore sound. A pending confirmation alone is inconclusive.
- [ ] In Codex or Antigravity, drag the volume slider rapidly and stop at 15%. Wait for sync and check that a late reply does not move it back. Refresh the panel and compare with the mixer.
- [ ] A new configuration should start at 1080p. Try 720p, 1080p, 1440p and 4K, then restore the original setting. Check that live wallpapers reload and other clients show the same setting after refresh. Live page layers use 3840 × 2160 frames only at 4K and 1280 × 720 at all other settings. A 4K selection or frame rate alone cannot verify frame dimensions.
- [ ] If older test installations are available, check upgrades from managed Codex plugins 0.2.0, 0.2.1 and 0.2.2 separately. Where Claude Code supports `AbovePrompt`, check that the **LumaPane** button appears alongside other extensions’ content and opens the panel.

### Optional GPU checks for the local branch

These checks cover a local build of `perf/gpu-budget`. The published 0.2.3 release predates these changes. The items below describe expected behavior. A silent live wallpaper in standard mode is sufficient. Window capture and page layers are optional.

- [ ] **Sustained load and false positives.** Under **客户端插件 → 播放与窗口**, enable **自动平衡显卡负载** (Automatic GPU balancing) and set a ceiling of 1080p or higher. Brief spikes or heavy activity from other apps alone should leave the tier unchanged. Sustained high load with significant Wallpaper Engine use should reduce the current tier while keeping the selected ceiling. **等待显卡负载数据** (Waiting for GPU data) is inconclusive.
- [ ] **Recovery and switching.** Sustained spare capacity should allow recovery one tier at a time after a cooldown. Turn off balancing, switch resolutions and switch back. After reloading, check that the selected tier holds and no duplicate player windows remain.
- [ ] **Sleep and sharing.** Enable **最小化或完全遮挡 6 秒后释放闲置渲染窗口** (Release idle players after six seconds). Use one wallpaper in two clients. Partial coverage should keep playback active. Minimize one client and verify the other keeps playing. With both hidden and no preview, the idle player should be released after about six seconds. Showing either client should restore playback.
- [ ] **Tray and preview.** Preview the same wallpaper, then close the companion to the tray or keep the preview fully covered. The preview should stop while the visible client keeps playing. Reopening the companion should leave the preview stopped. Check that the desktop wallpaper, client selections, opacity, volume and mute settings remain unchanged.

Optional checks from the source root include `.\build.ps1 -Test` for offline tests and `node tools/TestLayerVisibility.js` for simulated page visibility changes. With Wallpaper Engine running, `.\build.ps1 -GpuTests` opens its own silent web wallpaper test window. It does not capture client windows or change volume or mute settings.

See the [English guide](Guide.en.md).
