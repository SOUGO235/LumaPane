# LumaPane 0.2.6 · 首次验收 / First-run checklist

[中文](#中文) · [English](#english) · [安全与隐私 / Security and privacy](../SECURITY.md)

## 中文

用一张已下载、能正常播放的内置动态壁纸和一个空白工作区测试。看实际客户端窗口，封面预览只能模拟效果。**想避开已登录会话的调试权限，四端都用原图标正常启动，跳过「分层启动」。** 普通模式使用默认字色时无需捕获客户端画面。

- [ ] **接入。** 启动 Wallpaper Engine 和 `LumaPane.exe`，在 **客户端插件** 中安装或更新插件。保存工作，重启对应客户端。升级后核对之前选择的壁纸和不透明度。
- [ ] **Codex 右栏。** 在本地新会话中从对话右侧的 **＋** 找到 **LumaPane**，确认对话仍然可见。点 **浏览本机壁纸**，翻页、收起，再打开。在新会话里选中 `$lumapane:lumapane` 也能请求打开。另测 **打开全页**，将两种入口分开验收。
- [ ] **Claude Code。** 在桌面版的本地 **Code** 标签页输入 `/reload-plugins`，再试 `/lumapane` 和 `/open_lumapane`。选择一个标题，确认显示应用按钮。内置引擎 2.1.335 显示文字列表。
- [ ] **Antigravity。** 在桌面 App 的侧面板点 **＋ → LumaPane**，确认能打开图库。另在新对话试 `/lumapane`。CLI 和 IDE 只显示文字指引。仅有文字回复、桌面伴侣窗口或“已安装”标记均不足以确认内嵌面板可用。
- [ ] **实际播放。** 在桌面伴侣选一个客户端，取消 **改用静态封面**，选壁纸并点 **应用到…**。普通模式下把 **壁纸不透明度** 从 18% 调到 52%，壁纸应更明显，0% 时隐藏。调回 18%，检查滚动、输入和点击，确认其他客户端与桌面背景未变。
- [ ] **打底授权（选测，四端）。** 在桌面伴侣点 **壁纸打底**，首次选 **否** 应保持关闭。如同意再开启。授权覆盖该客户端当前及未来的匹配主窗口，整个窗口画面在本机显卡处理，可能出现系统捕获边框。深色主题勾选 **深色界面**。
- [ ] **普通分区。** 在四端分别开启 **分区调节**。确认主区、侧栏、顶部栏、输入框、底栏和右栏都可以独立调节。将右栏宽度从 0 调到 20%，输入框宽度调到 60%，检查输入框两侧沿用主区设置。主区调到 0% 后仍应看得到其他非零区域，所有可见区域都调到 0% 才隐藏。Windows 任务栏应保持原样。
- [ ] **分区打底（选测）。** 已确认授权后点 **恢复分区预设**。上述六区的界面底色应依次为 **20%、56%、38%、54%、54%、56%**。在 **区域边界** 核对默认左栏宽 24%，顶栏、输入框、底栏分别高 8%、18%、4%，右栏宽 0%。仅把输入框调到 100%，确认底栏不变。若从旧版已开启分区的配置升级，输入框与底栏初始应沿用原底部区域的底色和合计高度。
- [ ] **插件与文字颜色。** 选中当前壁纸，设置客户端文字为 `#2871BC`，切换客户端核对独立保存，再恢复默认。在普通模式确认未授权时仅预选，授权后直接生效，清空和撤销都能停止着色。授权打底时用深浅两种界面检查中性笔画，留意同色图标和小字。切换卡片、撤销授权或输入无效颜色后，旧操作不得改动其他壁纸或重启捕获。
- [ ] **DeepSeek Harness。** 启动过一次后完全退出。安装并重新打开，确认左下角的 LumaPane 能打开右侧面板。选色、撤销和卸载均不应修改其他客户端的配置。可运行 `node tools/TestDeepSeek.mjs` 检查面板握手和访问控制。
- [ ] **文字滚动**　内嵌插件连接后，在 DeepSeek 关闭右侧面板并滚动，确认字色继续跟随内容。检查撤销、隐藏和断线后的恢复。用 `build\x64\LumaPane.Tests.exe --ink-raster` 验证两种配色下的中英文、ClearType、连续滚动和静止侧栏。
- [ ] **底栏字形和图标**　用 85% 壁纸强度和 73% 底部渐变检查深浅两种主题。确认「完全访问」没有空心笔画，语音波形和发送箭头与圆按钮底色能分辨，彩色链接和长条背景保持正常。离线测试用 WARP 对合成控件做相同检查，无需打开客户端。
- [ ] **文字间隙和图片预览**　在测试页交替查看中英文、代码、头像、浅色按钮和灰阶热力图，逐行滚动。把同一张测试图片在客户端内外打开，换壁纸时检查图片内部是否出现第二层图案。检查缩略图边缘，关闭预览后原处应立即恢复壁纸。执行 `build\x64\LumaPane.Tests.exe --ink-raster`，用合成图验证两种主题、错位裁剪、滚动和换壁纸。
- [ ] **高不透明度与渐变**　用自建测试页把壁纸调至 85%，设置白色或深色字，连续滚动并输入中文。文字应保持颜色，光标、选区和输入法候选框应可见。切换自动对比度，确认只改变字后衬底。点 **套用阅读布局**，分别调节两个方向和六个区域，确认中间和右栏可分开设置。
- [ ] **空字色与独立渐变**　用 Antigravity 快捷抽屉把壁纸调为 18%，不选固定色。开启自动增强，检查授权提示、深浅两种主题、重启与恢复默认。分别在启用和关闭增强时把左侧、底部渐变逐项从 0% 拉到 100% 再归零。中心亮度和另一侧应稳定，不应闪黑。用自建窗口运行 `--ink-tests`，检查前台通知和撤销后的停止。
- [ ] **黄框**　在授权的文字着色或打底中切换 **隐藏捕获黄框**。检查系统允许和不允许两种情形、停止后释放、其他窗口的设置不变。仅用渐变或点击隐藏开关不得启动客户端捕获。用 `build\x64\LumaPane.Tests.exe --ink-tests` 在测试窗口核对跨帧合成和撤销。
- [ ] **页面分层（选测）。** 在已确认的 Codex 或 Antigravity 工作区分别调整底栏、输入框和文字颜色。核对链接、按钮、代码高亮仍保留原色，恢复默认后不再覆盖文字颜色。切回兼容模式后，旧分层请求应失效。
- [ ] **页面分层（选测，仅 Codex、Antigravity）。** 新进程仍可能使用已登录的资料，调试接口能访问会话。只在接受此权限时保存工作、从托盘彻底退出客户端，再点 **分层启动**。遇到签名警告请选 **否** 并检查安装。进入受支持的工作区后应用壁纸，分别试调会话区、侧栏、顶部栏和输入框。Codex 还可检查用户气泡和展开的工具面板。仅看到 **已连接 · 本机管道** 不能确认效果。
- [ ] **帧率（选测）。** 动态分层时把 **动态壁纸帧率上限** 从 30 调到 60，每档等待几秒，看客户端名称下的读数。它统计约两秒内页面确认绘制的平均帧率，重复画面也可能计入。打底另有 **流畅打底 · 60 帧**。两种模式都可能受壁纸源和硬件限制。
- [ ] **恢复。** 试点 **暂停全部 → 恢复全部**。分层用户先点 **断开分层**，需要窗口效果时选 **改用兼容模式**，完全退出客户端后从原图标重开。若用过 Claude 的原生柔光，在 `/lumapane` 中单独点 **停用柔光**，原主题不会自动还原。点 **恢复默认** 清除当前目标的壁纸选择，打底权限需另行撤销。右键托盘图标选 **退出并释放壁纸**，仅关闭主窗口默认仍会在托盘运行。

### 音量、画质与升级选测

这些是待核验步骤。建议用独立测试配置。声音操作会影响桌面壁纸，Windows 混音器可能保留修改。开始前记下原设置，测试后手动恢复。

- [ ] 在 **客户端插件 → 播放与窗口** 或内置面板，将有声壁纸音量设为 20%。在 Windows 混音器核对 Wallpaper Engine 的音量，系统主音量和其他应用应保持原样。试 **静音 → 取消静音**，应恢复 20%。再调到 0%，确认静音，调高后应恢复声音。如果只提示等待音频确认，暂不判定成功。
- [ ] 在 Codex 或 Antigravity 面板快速拖动音量滑块，停在 15%。等同步结束，检查旧回复没有让控件跳回，刷新后再核对混音器。
- [ ] 新配置应默认 1080p。暂时关闭自动平衡，依次试 720p、1080p、1440p、4K，再恢复原档位和自动平衡设置。检查动态壁纸重新加载，其他客户端刷新后档位一致。动态页面分层仅在 4K 档传送 3840 × 2160 帧，其他档均为 1280 × 720。只看到 4K 按钮或帧率读数无法验证帧尺寸。
- [ ] 若有旧版测试环境，分别核对 Codex 受管插件从 0.2.0、0.2.1、0.2.2、0.2.3 更新时能识别原记录。Claude Code 支持 `AbovePrompt` 时，检查其他扩展的内容和 **LumaPane** 按钮能同时显示，点击后能打开面板。

### GPU 优化选测 · 0.2.4

可用无声动态壁纸和普通模式检查，无需开启窗口捕获或页面分层。

- [ ] **持续负载与误判。** 在 **客户端插件 → 播放与窗口** 开启 **自动平衡显卡负载**，将上限设为 1080p 或更高。短暂峰值或仅其他应用繁忙时应保持原档。总负载持续偏高且壁纸引擎占用明显时，当前档位应降低，所选上限不变。显示 **等待显卡负载数据** 时暂不下结论。
- [ ] **恢复与切档。** 负载持续回落且余量足够后，应逐档恢复，允许冷却时间。关闭自动平衡，切换分辨率再调回，确认重载后保持所选档位，未出现重复播放窗口。
- [ ] **休眠与共享。** 开启 **最小化或完全遮挡 6 秒后释放闲置渲染窗口**。两个客户端用同一张壁纸，仅遮住一部分时应继续播放。最小化其中一个，另一个应继续播放。两端都隐藏且没有预览时，约 6 秒后应释放闲置渲染窗口。重新显示任一端应恢复播放。
- [ ] **托盘与预览。** 动态预览同一张壁纸，再关闭主窗口到托盘或持续遮住预览区。预览应停止，可见客户端继续播放。重新打开主窗口不应自动重启预览。核对桌面壁纸、客户端选图、透明度、音量和静音状态均未被自动改写。

开发者可在源码根目录按需运行 `.\build.ps1 -Test` 做离线检查，或用 `node tools/TestLayerVisibility.js` 模拟页面隐藏与恢复。另有可选的 `.\build.ps1 -GpuTests`，需启动 Wallpaper Engine。它会打开自己的无声网页壁纸测试窗口，不捕获客户端画面，也不调整音量或静音。

详见[使用指南](使用指南.md)。

## English

Test with a downloaded, working animated Wallpaper Engine scene in an empty workspace. Check the actual client window. Cover previews are simulations. **To avoid debugger access to signed-in sessions, launch all four clients from their usual shortcuts and skip 分层启动.** Normal mode requires no client capture.

- [ ] **Connect.** Start Wallpaper Engine and `LumaPane.exe`. Under **客户端插件**, install or update the plugins you need. Save work and restart those clients. After upgrading, check the existing wallpaper and opacity settings.
- [ ] **Codex side panel.** In a new local conversation, open **+** on the right and choose **LumaPane**. Verify the conversation stays visible. Select **浏览本机壁纸**, page through the library, collapse it and reopen it. Also try the `$lumapane:lumapane` skill in a new conversation. Test **打开全页** (Open full page) separately.
- [ ] **Claude Code.** In a local Desktop **Code** tab run `/reload-plugins`. Try both `/lumapane` and `/open_lumapane`. Select a title and check for an Apply button. The bundled 2.1.335 engine shows a text list.
- [ ] **Antigravity.** In the desktop app's side panel, select **+ → LumaPane** and browse the library. Also try `/lumapane` in a new conversation. The CLI and IDE give text guidance only. A text reply, a companion window or an installation badge alone does not verify the embedded UI.
- [ ] **Play.** In the companion, choose one client, clear **改用静态封面**, choose a wallpaper and click **应用到…**. In normal mode, raise **壁纸不透明度** from 18% to 52%. The wallpaper should become stronger and disappear at 0%. Return to 18%. Check scrolling, typing and clicking. Other clients and the desktop should be unchanged.
- [ ] **Grant capture access (optional, all four).** Select **壁纸打底** in the companion. Decline with **否** first and confirm the option stays off. Enable it again only if you consent. Permission covers current and future matching main windows of that app. The local GPU processes the entire window. Windows may show a capture border. For a dark theme, check **深色界面**.
- [ ] **Overlay regions.** In each client, enable **分区调节** and independently adjust the main area, left sidebar, top bar, input, footer and right sidebar. Increase the right sidebar width from 0% to 20% and narrow the input to 60%. The space beside the input should use the main setting. Other visible regions should keep displaying the wallpaper at 0% main opacity. Set every visible region to 0% to hide it. The Windows taskbar should remain unchanged.
- [ ] **Underlay regions (optional).** With consent in place, click **恢复分区预设**. Expect **20%, 56%, 38%, 54%, 54% and 56%** background opacity in the order above. Check **区域边界** for a 24% left sidebar, 8% top bar, 18% input, 4% footer and 0% right sidebar. Set only the input to 100%. The footer should stay unchanged. Upgrading an existing split underlay should preserve the previous bottom strip’s opacity and combined height.
- [ ] **Panels and text color.** Select the active wallpaper, set client text to `#2871BC`, switch clients to check independent storage and restore the default. Verify that overlay only saves a color before consent, applies it after permission and stops when cleared or revoked. Check neutral text on light and dark backgrounds in authorized underlay, watching for tinted icons or missed fine print. Switching cards, revoking access or entering an invalid color should never let a pending edit change another wallpaper or restart capture.
- [ ] **DeepSeek Harness.** Launch once, quit, install the bundle, restart and open the right panel from the sidebar. Check tinting, revocation and removal without affecting another client. Run `node tools/TestDeepSeek.mjs` for the handshake and access checks.
- [ ] **Scrolling.** With the desktop plugin connected, close the DeepSeek picker and scroll. Confirm that the client retains its label color, then check reset, hiding and disconnect. Run `build\x64\LumaPane.Tests.exe --ink-raster` after a test build to check light and dark CJK and Latin fixtures, ClearType, moving rows and a fixed sidebar.
- [ ] **Toolbar labels and icons.** Test both themes with 85% wallpaper strength and a 73% bottom gradient. Check that Full access has solid strokes and that voice and send symbols remain distinct from the button fill. Inspect colored links and wide panels for spill. The offline suite uses WARP to check synthetic controls with the clients closed.
- [ ] **Text gaps and previews** · Scroll through mixed scripts, code, avatars, filled buttons and a neutral activity grid. View the same test picture inside and outside the client. Change wallpapers while the preview is open, check its edges and close it to check for stale regions. Run `build\x64\LumaPane.Tests.exe --ink-raster` for synthetic checks in both themes with inset crops, scrolling and wallpaper changes.
- [ ] **Gradients and legibility.** Use a synthetic page at 85% wallpaper opacity. Test white and dark custom colors, continuous scrolling and Chinese input. Check the caret, selections and IME popup. Toggle adaptive contrast and verify the chosen color stays fixed. Apply the reading layout, vary both gradients and confirm all six regions can be adjusted independently.
- [ ] **No fixed color** · At 18% in the Antigravity drawer, enable adaptive contrast with an empty color. Check permission, both themes, restart and reset. With enhancement on and off, sweep each gradient from 0% to 100% and back. The center and opposite edge should stay steady without a black flash. Run `--ink-tests` to check frame notifications and shutdown on synthetic windows.
- [ ] **Border.** In an authorized tint or underlay session, toggle **隐藏捕获黄框**. Check Windows acceptance and refusal, release on stop and isolation across profiles. Gradients and the border preference alone must never initiate client capture. Run `build\x64\LumaPane.Tests.exe --ink-tests` for a synthetic window, inter-frame presentation and revocation.
- [ ] **Page layers (optional).** In a confirmed Codex or Antigravity workspace, change the footer, input and text color independently. Check links, controls and code highlighting for unintended recoloring. Restore the default and confirm the override is gone. After returning to compatibility mode, stale page commands should fail.
- [ ] **Test page layers (optional, Codex and Antigravity only).** A fresh process can still use your signed-in profile. The debugging interface can access conversations. If you accept this, save work, fully quit the client from the tray and select **分层启动**. Decline signature warnings with **否** and check the installation. Apply a wallpaper in a supported workspace. Test conversation, sidebar, top bar and input backgrounds separately. Codex also has controls for user bubbles and the expanded tools pane. **已连接 · 本机管道** alone confirms only a connection.
- [ ] **Check speed (optional).** In live page mode, change **动态壁纸帧率上限** from 30 to 60. Allow several seconds at each setting. The readout under the client name averages acknowledged page draws over about two seconds and may count repeats. GPU background mode has its own **流畅打底 · 60 帧** switch. The source and hardware can limit both modes.
- [ ] **Restore.** Try **暂停全部 → 恢复全部**. For page layers, click **断开分层** and select **改用兼容模式** if you want window effects. Fully quit the client and reopen it from its usual shortcut. If using Claude's color theme, select **停用柔光** in `/lumapane` separately. Previous themes require manual restoration. **恢复默认** clears the selected client's wallpaper. Revoke capture permission separately. Right-click the tray icon and select **退出并释放壁纸** to exit. Closing the main window normally leaves the companion running.

### Optional playback and upgrade checks

These steps are a checklist. Use a separate test profile where possible. Audio controls affect desktop wallpaper, and Windows may retain mixer changes. Note your original settings and restore them manually afterwards.

- [ ] With a wallpaper that plays sound, set the volume to 20% under **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) or in an embedded panel. Check Wallpaper Engine in Windows Volume Mixer. System master volume and other apps should stay unchanged. Mute and unmute to confirm 20% returns. Set 0% to mute, then raise the level to restore sound. A pending confirmation alone is inconclusive.
- [ ] In Codex or Antigravity, drag the volume slider rapidly and stop at 15%. Wait for sync and check that a late reply does not move it back. Refresh the panel and compare with the mixer.
- [ ] A new configuration should start at 1080p. Temporarily turn off balancing. Try 720p, 1080p, 1440p and 4K, then restore the original resolution and balancing settings. Check that live wallpapers reload and other clients show the same setting after refresh. Live page layers use 3840 × 2160 frames only at 4K and 1280 × 720 at all other settings. A 4K selection or frame rate alone cannot verify frame dimensions.
- [ ] If older test installations are available, check upgrades from managed Codex plugins 0.2.0, 0.2.1, 0.2.2 and 0.2.3 separately. Where Claude Code supports `AbovePrompt`, check that the **LumaPane** button appears alongside other extensions’ content and opens the panel.

### Optional GPU checks for 0.2.4

Use a silent live wallpaper in standard mode. Window capture and page layers are optional.

- [ ] **Sustained load and false positives.** Under **客户端插件 → 播放与窗口**, enable **自动平衡显卡负载** (Automatic GPU balancing) and set a ceiling of 1080p or higher. Brief spikes or heavy activity from other apps alone should leave the tier unchanged. Sustained high load with significant Wallpaper Engine use should reduce the current tier while keeping the selected ceiling. **等待显卡负载数据** (Waiting for GPU data) is inconclusive.
- [ ] **Recovery and switching.** Sustained spare capacity should allow recovery one tier at a time after a cooldown. Turn off balancing, switch resolutions and switch back. After reloading, check that the selected tier holds and no duplicate player windows remain.
- [ ] **Sleep and sharing.** Enable **最小化或完全遮挡 6 秒后释放闲置渲染窗口** (Release idle players after six seconds). Use one wallpaper in two clients. Partial coverage should keep playback active. Minimize one client and verify the other keeps playing. With both hidden and no preview, the idle player should be released after about six seconds. Showing either client should restore playback.
- [ ] **Tray and preview.** Preview the same wallpaper, then close the companion to the tray or keep the preview fully covered. The preview should stop while the visible client keeps playing. Reopening the companion should leave the preview stopped. Check that the desktop wallpaper, client selections, opacity, volume and mute settings remain unchanged.

Optional checks from the source root include `.\build.ps1 -Test` for offline tests and `node tools/TestLayerVisibility.js` for simulated page visibility changes. With Wallpaper Engine running, `.\build.ps1 -GpuTests` opens its own silent web wallpaper test window. It does not capture client windows or change volume or mute settings.

See the [English guide](Guide.en.md).
