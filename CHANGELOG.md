# 更新日志 · Changelog

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## [0.2.6](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6) · 2026-12-30 · Windows x64

- **R4 卡片和文字**　修复个人页卡片和带附件的输入框出现大块不透明底色的问题，改善窄面板上按钮周围的黑边。减少工具状态、统计标签和中英文粗体笔画局部发灰。固定字色和跟随主题都使用这项修复。
- **R4 托盘性能**　修复设置窗口隐藏、最小化或快捷抽屉关闭后，状态文字仍然反复排版的问题。重新打开时保留控件和最新数值。
- **R3 文字与图片**　减少侧栏、正文和代码间的黑斑。显卡文字着色会尽量保留截图预览、头像、缩略图和按钮原色，改善图表浅色格子只剩边角的问题。只换壁纸时复用上次的图像区域，客户端画面更新后重新计算。极小图块和接近背景的边缘仍可能误判。
- **底栏修复**　修复高壁纸强度下「完全访问」等浅色文字只剩轮廓的问题。设置图标、语音按钮和发送箭头保留内部明暗差异。
- **高刷修订版**　前台显卡着色随客户端新帧刷新，合并积压的刷新通知，改善滚动和输入的流畅度。壁纸继续按原来的帧率播放。优化半透明工具栏上的浅灰文字、细线图标和高不透明度下的彩色标签。
- 修复 Antigravity 等客户端未选字色时增强开关没有效果的问题。授权后可开启跟随主题的自动增强。拖动渐变时，仅使用普通壁纸的窗口保留原显示路径，避免中间亮度跳变和归零闪黑。
- 仍使用 0.2.6 版本号。请重新下载 ZIP 和校验文件并更新插件。设置页底部显示 **0.2.6 高刷修订版 R4**。
- 修复快速滚动和输入时旧字残留、字色来回切换的问题。普通模式的 GPU 着色将笔画与底图放在同一帧合成。静止时复用笔画覆盖图，壁纸可继续播放。
- 新增 **套用阅读布局**。保留主区强度，分别调整左栏、顶栏、对话、输入框、底栏和右栏。**向左加深** 与 **向下加深** 可以独立调节或关闭。
- 选用自定义字色后，可启用 **自动增强文字对比度**。亮壁纸上的浅色字会有深色衬底，暗背景上的深色字则相反。减少高不透明度下彩色链接变淡、分区交界处误着色的问题。
- **DeepSeek Harness** 可在原生文字样式和已授权的 GPU 对比度增强间切换。Codex、Claude Code、Antigravity 和 DeepSeek 的插件均可调整阅读设置。
- 桌面伴侣和快捷抽屉新增按客户端保存的 **隐藏捕获黄框**。仅在 Windows 允许时生效，默认关闭。只用普通模式渐变无需处理客户端画面。

## [0.2.5](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.5) · 2026-12-30 · Windows x64

- 新增 **DeepSeek Harness** Windows 桌面支持。右上角抽屉可直接换壁纸。在桌面伴侣中安装本地插件后，还能从 DeepSeek 侧栏底部打开右侧面板。四端独立保存壁纸、分区和文字颜色。
- 修复普通模式选色后只保存、不显示的问题。**普通模式和浅色增强** 支持独立的文字着色授权。选择预设或确认拾色后，已授权且可见的客户端可直接显示自选色，无需打底或调试启动。
- 桌面伴侣、快捷抽屉和面板显示授权、等待、暂停和实际着色状态。**恢复默认** 停止着色，**撤销着色授权** 同时取消该客户端普通模式的权限。清空、暂停、最小化或完全遮挡时停止处理窗口。
- 修复密集中文和 ClearType 字体出现断笔、彩边的问题，减少滚动时的重影。显卡着色在移动区域暂时保留原字色，停稳后自动恢复，减少叠字和跳动。
- 在 DeepSeek Harness 中，内嵌插件优先使用客户端自己的文字样式，文字随内容一起滚动。看到 **已由 DeepSeek 原生文字样式着色** 时，额外的 GPU 文字层已关闭。插件未连接时可回退到获准的本机 GPU 着色。
- GPU 着色只在本机处理已授权的主窗口。近灰色图标也可能变色，部分小字可能漏色。LumaPane 不读取会话文本，不保存或上传画面。

## [0.2.4](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.4) · 2026-12-30 · Windows x64

- Codex、Claude Code 和 Antigravity 可分别保存**客户端文字颜色**。在完整窗口、快捷抽屉或内嵌面板中选色、输入 `#RRGGBB` 或恢复默认。普通模式只预选。Codex 和 Antigravity 页面分层直接应用文字样式。三端授权打底后可为近中性文字着色，部分图标也可能变色。
- 普通和打底模式都能单独调整主区、侧栏、顶部栏、输入框、底栏和右栏，可改变区域边界及输入框宽度。升级时保留旧分区的底部高度和底色。页面分层新增独立底栏。所有调整仅作用在客户端内部，Windows 任务栏保持原样。
- 在完整窗口的 **客户端插件 → 播放与窗口** 新增 **自动平衡显卡负载**，默认开启。所选分辨率是三端共享的画质上限，最高 4K。显卡持续繁忙且壁纸占用较高时临时降档，持续有足够余量后逐档恢复。切档会重载动态壁纸，关闭自动平衡即可固定画质。
- 开启闲置释放时，最小化或完全遮挡的窗口停止显示，约 6 秒后释放无人使用的渲染窗口。共用同一壁纸的可见窗口继续播放。动态预览持续不可见时自动停止，需手动重开。
- 打底窗口按各自的帧率上限刷新，跳过重复绘制。隐藏的页面暂停接收壁纸帧。动态分层在实际渲染为 4K 时传输 4K 帧，其他档位传输 720p 帧。
- 三个插件分别显示所选上限与最近一次获取的实际档位。切换网页壁纸分辨率时会等待旧窗口关闭，减少切档后画面卡住的问题。自动切档失败时会尝试恢复之前可用的档位。

## [0.2.3](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.3) · 2026-12-30 · Windows x64

- 桌面伴侣、快捷抽屉和三个插件可调 **Wallpaper Engine 全局音量**（0%–100%），包括桌面壁纸。静音保留原音量，调至 0% 静音，调高恢复声音。切换静音时同步通知引擎，并读回经签名核验的主进程和网页壁纸进程的 Windows 音频会话状态。系统主音量和其他应用保持原样，混音器可能保留修改。
- 所有客户端共享 **渲染分辨率**，可选 720p、1080p（新配置默认）、1440p 或 4K。切换时重新加载动态壁纸。Codex 和 Antigravity 动态页面分层在 4K 档传送 3840 × 2160 帧，其他三档仍为 1280 × 720。4K 可能降低实际帧率。
- **Codex** 可更新校验通过的 0.2.0、0.2.1 和 0.2.2 受管插件。Claude Code 的 `AbovePrompt` 快捷按钮会等待其他扩展的异步渲染结果。快速拖动音量滑块时，旧请求的延迟回复不再覆盖最新设定。
- 安装和卸载脚本会检查目录归属、文件清单和占用状态，保留陌生文件、其他程序的启动项和撤权记录。更新前请从托盘退出 LumaPane。
- 托盘模式下可以筛选当前桌面壁纸。会议保护在首帧前检查，进程枚举失败时保持隐藏。老板键隐藏壁纸时会一并收起快捷抽屉。
- 页面分层复用同一张静态封面的编码结果。没有普通叠加窗口时，无需为这张封面创建隐藏窗口。

## 0.2.2 · Windows 预览版

- **深色毛玻璃抽屉与动效**：快捷面板支持 **跟随系统 / 深色毛玻璃 / 浅色** 三态切换，打开时带 150ms 侧滑淡入动画。
- **悬停滚轮调透明度**：鼠标悬停在右上角快捷按钮上滚动滚轮，即可实时调节当前模式的壁纸不透明度 / 底色 / 遮罩，并在左侧显示半透明百分比气泡。
- **一键静音**：抽屉顶栏、快捷按钮右键菜单与托盘菜单均支持一键静音 / 取消静音 Wallpaper Engine 动态壁纸。
- **老板键与隐私护盾**：默认开启全局 `Ctrl + Alt + Shift + L` 一键隐藏/恢复全部壁纸；可选开启 **会议 / 录屏自动隐藏**（仅按进程名识别 OBS、腾讯会议、Zoom、Teams 等，结束后自动恢复）。
- **开源工程化与签名准备**：新增 MIT `LICENSE`、README 展示图与徽章、`docs/CODE_SIGNING_POLICY.md`（SignPath Foundation 免费开源代码签名规范），以及 `.github/workflows/ci.yml` 与 `release.yml` 自动构建、审计和发布工作流。
- **修复**：修复快捷面板切换可播放壁纸时可能粘住「静态封面」以及 900ms 轮询覆盖控件和重置滚动条的问题。

## 0.2.1 · Windows 预览版

### 在客户端里打开壁纸库

- 新增 **一行命令安装 / 卸载脚本**（`install.ps1`、`uninstall.ps1`，自动校验 SHA-256 并创建开始菜单快捷方式）与 **开机自动在托盘启动** 开关（设置及托盘菜单），日常开箱即用。
- 新增 **窗口右上角快捷按钮与贴边滑出面板**：在 **Codex、Antigravity 和 Claude 桌面版** 右上角贴靠原生 Win32 图标按钮（零 DOM 注入、不抢占焦点、支持按住水平拖动并按客户端记忆偏移），点击即在当前窗口右侧弹出快捷壁纸面板，支持搜索、筛选、收藏、双击应用及实时调节不透明度/打底分区/页面分层。可在设置与托盘菜单随时开关。
- **Codex** 可在桌面伴侣点 **打开全页**，或运行 `LumaPane.exe --open-codex-panel`。想边聊边选壁纸，可在本机新对话中打开右侧 **＋ → LumaPane**，部分版本将它放在 **Plugins** 下。也可输入 `$`，搜索 `lumapane` 并选择 `$lumapane:lumapane` 技能。安装前已打开的对话可能没有新工具。
- **Antigravity** 新增 `/lumapane` 技能，并将 `open_lumapane` 配置为预先加载。桌面 App 可用侧面板的 **＋** 菜单或 **Plugins → LumaPane** 全页入口。CLI 和 IDE 提供文字提示。
- **Claude Code** 在输入框上方新增官方 `AbovePrompt` 快捷按钮（点一下直接打开面板，无需输入命令，渲染期间不调用外部进程），并修复了部分旧版桌面内置引擎（包括 2.1.335）无法显示壁纸卡片的问题。旧版可点文字标题选择壁纸，支持图片的版本保留封面。更新后先执行 `/reload-plugins`，再输入 `/lumapane`。新增兼容别名 `/open_lumapane`。

### 连接与调节

- Codex 和 Antigravity 在缺少内嵌界面支持时，调用 `open_lumapane` 默认只返回文字，不再自动弹出独立选择器。仍可手动运行 `LumaPane.exe`。
- 内嵌面板显示连接状态和 **重新连接** 入口。重连只检查状态，不会重复提交上一次操作。改进拖动滑块后松手时的数值提交。

## 0.2.0 · Windows 预览版

### 三个内置插件

- 桌面伴侣新增 **客户端插件 → 一键接入三端**，也可逐个安装、检查、更新或卸载。插件按当前用户安装，保留客户端程序文件。遇到同名冲突或未知改动时停止操作。
- **Claude Code** 在桌面版 Code 标签页或本机终端输入 `/lumapane` 打开面板。终端可用数字键选图，跳过封面传输。
- **Antigravity** 可从桌面 App 的 **Plugins → LumaPane** 或侧栏加号打开。**Codex** 可在新会话中请求调用 `open_lumapane`。内嵌面板需要客户端支持 MCP Apps，也可直接使用桌面伴侣。
- 三个面板均支持搜索、筛选、收藏、调整布局和不透明度、清除当前背景及暂停或恢复全部背景。选中已启用的壁纸时，不透明度调整实时生效。全局暂停期间只保存选择和调整。
- 客户端图标取自本机安装的应用。桌面伴侣和网页面板内嵌 Google Sans，Claude Code 面板使用宿主字体。

### 实验功能 · 页面分层

- **Codex 和 Antigravity 桌面版** 可在本次启动的主页面内把壁纸放在文字下方。先保存工作并从托盘彻底退出目标客户端，再到桌面伴侣点 **分层启动**。每次都需明确确认。只有桌面伴侣启动并连接成功后，对应插件才显示页面控件。
- 新增工作区识别。仅在识别到支持的主工作区时向页面传送图像，其他状态显示 **等待进入客户端工作区**。Antigravity 的引导页面不接收壁纸。
- 可分别调节 **壁纸遮罩 28%**、**会话区底色 18%**、**侧栏底色 56%**、**顶部栏底色 38%**、**输入框底色 54%** 和 **壁纸柔化 3 px**。仅 Codex 另有 **用户气泡底色 54%** 和 **工具面板底色 56%**，不影响回复。旧配置沿用原来的气泡值作为初始输入框底色。遮罩调到 100% 可隐藏壁纸。柔化范围为 0–16 px。
- 动态壁纸帧率上限可选 **15、24、30、45 或 60 fps**，默认 **30 fps**。实际帧率取决于壁纸源、编码和页面绘制速度。**恢复分层预设** 同时重置外观和帧率上限。
- **断开分层** 会移除临时样式并保留参数，下一次仍需手动启动。**改用兼容模式** 可恢复窗口合成。连接失败时可彻底退出目标客户端后重试。Claude Code 和终端不支持页面分层。
- 分层通过匿名调试管道连接由 LumaPane 启动的已签名客户端。接口具备访问会话的能力。分层只传入本机壁纸、设置页面样式并检查效果，不读取聊天、截取客户端画面或开放调试端口。
- Antigravity 额外核验回环端口归属，仅接受本次启动的主进程或同一安装目录下的直接子进程 `language_server.exe`。签名检查和启动使用同一份安装。辅助程序的 Google 签名无法验证时，警告框默认选择 **否**。不确定原因时请取消。

### Claude Code · 原生柔光

- 桌面版 Code 标签页的本机会话新增 **原生柔光 · 封面配色**。从静态封面在本机采样 20 × 12 个颜色，生成抽象玻璃渐变，不显示原图或实时壁纸。**用户消息** 和 **Claude 回复** 可分别调节底色，默认各 45%。**玻璃底色** 独立调节，默认 42%。
- 柔光与 Claude 窗口背景互斥。先清除窗口背景，点 **从封面取色** 预览，选择 **取消** 或 **确认替换主题**。确认后会覆盖当前会话的主题样式和声音。**停用柔光** 不会自动恢复其他 Mod 的主题。无法确认归属时可结束本次会话。

### 三种兼容模式

| 模式 | 显示效果与控件 |
| --- | --- |
| **普通** | 通过 Windows 桌面窗口管理器（DWM）叠加壁纸，文字也会参与混色。无需捕获客户端画面。 |
| **浅色增强** | 仅处理 LumaPane 打开的壁纸窗口或静态封面，改善白底上的色彩和深色文字对比度。**三端开启** 和 **三端关闭** 只切换增强，保留各端壁纸和不透明度。增强不可用时回退到普通模式。 |
| **壁纸打底** | 在已授权客户端的窗口画面中识别底色，尽量保留文字和按钮。新增 **深色界面** 选项。处理失败时隐藏壁纸，方便阅读。 |

- **普通和浅色增强** 可调节 **壁纸不透明度**（0%–85%），提供轻柔 10%、标准 18%、醒目 36%、浓郁 52% 四档。首次使用 Claude 桌面版默认 36%，其他目标默认 18%，保留已有设置。超过 40% 会提示小字可能变淡。调到 0% 隐藏壁纸并释放该目标的渲染资源。
- **壁纸打底** 单独调节 **界面底色不透明度**（0%–100%），提供 0%、20%、45%、100% 四档，默认 20%。数值越低，壁纸越明显。桌面伴侣新增独立的 GPU **壁纸柔化**，范围为 0–12 px，默认 3 px。
- 新增 **流畅打底 · 60 帧**，可将动态壁纸打底的目标帧率从默认约 30 帧/秒提高到 60 帧/秒。共用同一张动态壁纸的打底窗口按较高档位取帧，可能增加 GPU 占用和耗电。静态封面不会触发高速刷新。
- 三个桌面客户端均可在 **分区调节** 中手动设置左侧栏宽度，以及主区顶部和底部的高度，默认分别为窗口的 24%、8% 和 18%。边界按比例计算，不跟踪实际控件。主区、左侧栏、顶部和底部的不透明度默认分别为 20%、56%、38% 和 54%。所有有效区域都为 100% 时，程序释放该目标的打底资源。

### 窗口授权与隐私

- 壁纸打底默认关闭，仅支持三个桌面客户端。首次使用需在桌面伴侣右侧点 **壁纸打底**，分别确认各客户端的窗口捕获权限，适用于该客户端当前和之后打开的匹配主窗口。
- 在桌面伴侣中授权并开启 **分区调节** 后，刷新 Codex、Antigravity 的 MCP 面板或 Claude 桌面版 Code 标签页里的 `/lumapane` 面板。三个面板均可独立调节主区、侧栏、顶部栏和输入区的底色不透明度（0%–100%），支持预调和播放中调整。旧版主机只支持主区，请同步更新桌面伴侣和插件。
- 授权、分区开关、边界和流畅打底开关由桌面伴侣管理。授权后，插件可切换打底和调整底色。**同步到三端** 保留独立的打底模式和授权。在桌面伴侣点 **撤销授权** 可停止处理并阻止插件再次开启。自动从备份恢复设置后需重新授权。
- 撤销时先停止捕获，再写入按客户端区分的撤销标记和主设置。加载设置、启动捕获和定期检查窗口时都会复核标记。主设置写入失败会重试。若两处都无法写入，退出前会再次提示，重启后旧授权可能恢复。
- 打底通过 Windows.Graphics.Capture 在本机 GPU 上处理壁纸画面和指定客户端的整个窗口。LumaPane 不保存或上传捕获画面。系统可能显示捕获边框。**处理敏感内容或共享屏幕前请关闭打底，缩到托盘仍会继续运行。**

### 壁纸库与终端

- 扫描 Steam 库、已下载的创意工坊项目、引擎自带壁纸和手动添加的目录。新增桌面同款筛选、动态预览、静态封面和 Antigravity 静态主题导出。
- 通过 Wallpaper Engine 独立窗口播放场景、视频、网页和兼容预设。网页项目及依赖网页的预设可能联网或发声，每次启动后需在本机确认。应用程序类壁纸不会被执行。
- 客户端分别保存壁纸、布局、静态模式和聚焦设置。终端需在发起绑定后 10 秒内手动切换到目标窗口。该窗口的所有标签页共用背景，终端不支持壁纸打底。

### 性能与恢复

- 插件启动后台服务时延迟加载图库、字体和控件。插件预览图缓存同时限制数量和总字节数。
- 页面分层以 1280 × 720 的 JPEG 帧传输动态壁纸。两个客户端共用播放窗口时，编码器按较高的帧率上限工作，各端按自己的上限取最新画面，避免积压。要降低共享编码负载，可同时调低两端的帧率上限，或改用静态封面。
- 动态预览和多个客户端复用相同项目的播放窗口。快速换图时合并待发请求、取消过期任务，并回收已启动的旧窗口。
- 根据显示模式调整窗口跟踪频率，无绑定图层时停止高频检查。连续调整窗口大小时减少重复分配，最小化后释放闲置的捕获缓冲区。
- 默认在目标持续不可见约六秒后释放闲置渲染窗口，保留其他目标仍在使用的共享资源。支持在暂停、清除、退出及异常退出后回收专属播放窗口。

### 已知边界

- 页面分层仅针对连接到的主页面。客户端更新可能导致部分样式失效，其他窗口和嵌入页面不保证跟随。
- 三种兼容模式在 Windows 桌面上合成画面，独立于客户端的原生背景。打底根据像素颜色识别界面，滚动或移动窗口时可能短暂延迟，接近底色的图块也可能被误识别。
- 浅色增强和壁纸打底都会增加 GPU 占用，建议先用 **720p**。实际效果受 Wallpaper Engine 版本、壁纸依赖和显卡驱动影响。
- 置顶窗口、远程会话和部分客户端版本可能无法显示效果或内置面板。

请参阅[使用指南](docs/使用指南.md)和[安全与隐私说明](SECURITY.md#zh-cn)。

### 致谢

页面分层的设计思路参考了 [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism)（[GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)）。LumaPane 独立实现了页面样式和壁纸传输，未复用该项目的代码。

<a id="en"></a>

## [0.2.6](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6) · 2026-12-30 · Windows x64

- **R4 panels and text** · Reduced patches of opaque fill on profile cards and composers with attachments, including dark edges around controls in narrow panels. Tool status lines, metric labels and bold strokes keep a more consistent color in fixed and automatic modes.
- **R4 tray performance** · Stop measuring status labels in hidden or minimized settings and the closed quick drawer. Restore the same controls with their latest values when reopened.
- **R3 text and images** · Reduced dark spots in sidebars, paragraphs and code. GPU tinting better preserves reopened images, avatars, thumbnails, buttons and pale chart cells. Image regions are reused across wallpaper-only changes and rebuilt for new client frames. Small areas or edges close to the background can still be misclassified.
- **Toolbar fix** · Lightly tinted labels such as Full access keep solid strokes at high wallpaper opacity. Settings icons, voice buttons and send arrows retain their internal contrast.
- **High-refresh revision** · Foreground GPU tinting follows new client frames and coalesces queued updates. Wallpaper speed stays independent. Improved dim labels, thin controls on translucent bars and colored badges at high opacity.
- Fixed the inactive contrast switch in Antigravity and other panels when no color was selected. Enable it after approval to follow the client theme. Gradients alone now keep the original wallpaper surface, preventing center brightness shifts and black flashes at zero.
- The version remains 0.2.6. Download the new ZIP and checksum, then update the client plugins. Look for **0.2.6 高刷修订版 R4** in Settings.
- Fixed stale strokes and color changes during scrolling and typing. GPU tinting now uses one client frame for text and background. When only the wallpaper changes, the renderer reuses the stroke map.
- Added **Reading layout**. Keep the main wallpaper level and adjust the sidebar, top bar, conversation, composer, footer and right pane separately. Darken the left and bottom edges independently, or set either fade to zero.
- **Adaptive contrast** adds local backing for a chosen text color on bright or dark wallpaper. High-opacity backgrounds preserve colored links better, with fewer false strokes along pane boundaries.
- **DeepSeek Harness** can switch between native labels and authorized GPU contrast. Reading controls are available in the Codex, Claude Code, Antigravity and DeepSeek integrations.
- The desktop companion and quick drawer can request a **borderless capture** per client when Windows permits it. This setting defaults to off. Standard gradients alone need no client capture.

## [0.2.5](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.5) · 2026-12-30 · Windows x64

- Added **DeepSeek Harness** for Windows. Use the quick drawer or install the local bundle from the companion to open a right-hand panel from the DeepSeek sidebar. Each of the four clients retains its own wallpaper, regions and text color.
- Fixed color selections being saved with no visible effect in standard mode. **Standard and light-enhanced modes** now support per-client text tinting. Approve once, then pick a preset or confirm a color while the wallpaper is visible. No underlay or debugging session is required.
- The companion, drawer and embedded panels report permission, first-frame wait, pause and active tinting states. Restore the default to stop tinting, or revoke the client's permission separately. Clearing, pausing, minimizing or fully covering a window stops processing.
- Improved stroke coverage for dense CJK text and ClearType fonts. While an area scrolls, GPU tinting lets the client draw its original text there. Tinting resumes once the area settles to reduce ghosting.
- In DeepSeek Harness the installed plugin applies the client’s own label colors so text scrolls with the page. **已由 DeepSeek 原生文字样式着色** confirms that the separate GPU tint layer has stopped. The approved local GPU method is available as a fallback when the plugin is disconnected.
- GPU tinting processes authorized main windows locally. Small text may be missed, neutral icons can change color and GPU use can increase. LumaPane does not read conversation text or store or upload frames.

## [0.2.4](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.4) · 2026-12-30 · Windows x64

- Set a separate **client text color** for Codex, Claude Code and Antigravity. Choose a color, enter `#RRGGBB` or restore the default in the companion, drawer or embedded panel. Overlay saves the choice. Codex and Antigravity page layers style supported text directly. Authorized underlay tints neutral text in all three clients and can also tint similar icons.
- Adjust the main area, left sidebar, top bar, input, footer and right sidebar independently in overlay and underlay modes. Change region boundaries and input width. Existing split profiles retain the old bottom strip's total height and color. Page layers gain an independent footer. The Windows taskbar stays unchanged.
- **自动平衡显卡负载** (Automatic GPU balancing) is on by default under **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) in the full companion. The selected resolution sets a shared ceiling up to 4K. Sustained high GPU load with substantial wallpaper usage lowers live rendering resolution temporarily. Recovery is gradual once enough capacity stays available. Switching tiers reloads live wallpapers. Turn off balancing to keep a fixed resolution.
- With idle release enabled, minimized or fully covered windows stop displaying wallpaper. Unused renderers are released after about six seconds. Other visible windows sharing a wallpaper keep playing. Live previews stop after staying out of view and require a manual restart.
- Each underlay window follows its own frame rate cap and skips redundant draws. Hidden pages stop receiving wallpaper frames. Live page layers transfer 4K frames when rendering at 4K and 720p frames at other resolutions.
- The three panels distinguish the selected limit from the last reported resolution. Switching a web wallpaper waits for its previous window to close to prevent a stuck image. If an automatic switch fails, LumaPane tries to restore the previous working resolution.

## [0.2.3](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.3) · 2026-12-30 · Windows x64

- **Global audio** controls in the companion, shortcut drawer and three plugins adjust Wallpaper Engine’s app volume (0–100%), including desktop wallpaper. Mute preserves the previous level. Setting 0% mutes, and raising the level restores sound. LumaPane sends mute transitions to the engine and reads back Windows audio sessions for verified, signed engine and web wallpaper processes. System master volume and other apps stay unchanged. Windows may retain mixer changes.
- **Rendering resolution** is shared across clients. Choose 720p, 1080p (default for new installations), 1440p or 4K. Switching reloads live wallpapers. Live page layers in Codex and Antigravity send 3840 × 2160 frames at 4K and 1280 × 720 at all three other settings. Actual frame rates may drop at 4K.
- **Compatibility** improvements allow validated, managed Codex plugins from 0.2.0, 0.2.1 and 0.2.2 to update. Claude Code’s `AbovePrompt` shortcut waits for other extensions to finish rendering. Late replies during rapid volume adjustments no longer overwrite the latest setting.
- Install and uninstall scripts check the destination, file inventory and locks. They preserve unrelated files, other apps’ startup entries and permission revocation records. Exit LumaPane from the tray before updating.
- The desktop wallpaper filter now works in tray-only mode. The meeting guard runs before the first frame and keeps wallpapers hidden if process enumeration fails. The hide shortcut also closes the dock drawer.
- Page layers using the same cover share the encoded image. A page-only cover no longer needs a hidden desktop window.

## 0.2.2 · Windows preview

- **Dark smoked-glass drawer & motion**: The quick drawer now supports **Auto / Dark / Light** themes with a 150ms slide-in fade animation.
- **Hover-wheel opacity HUD**: Scroll over any docked quick button to adjust live opacity, underlay fill, or layer shade with a floating percentage pill.
- **One-click mute**: Toggle Wallpaper Engine audio mute from the drawer header, button context menu, or tray menu.
- **Boss key & privacy guard**: Global `Ctrl + Alt + Shift + L` emergency hide/restore (enabled by default) plus optional meeting/screen-recording auto-hide (strictly by process name for OBS, Tencent Meeting, Zoom, Teams, etc.).
- **CI, showcase & code signing readiness**: Added MIT `LICENSE`, README hero showcase and badges, `docs/CODE_SIGNING_POLICY.md` (SignPath Foundation), and `.github/workflows/ci.yml` + `release.yml` for automated build, audit, optional signing, and release publishing.
- **Fixes**: Fixed `DockDrawer` static cover stickiness when switching to playable wallpapers and stopped periodic status polls from resetting scroll position or form controls.

## 0.2.1 · Windows preview

### Open the library in your client

- Added **one-line install / uninstall PowerShell scripts** (`install.ps1`, `uninstall.ps1` with automatic SHA-256 verification and Start Menu shortcut) plus a built-in **start at login** toggle in Settings and the tray menu.
- Added a **Win32 window-docked quick button and edge-docked slide-out panel** on the top-right titlebar of **Codex, Antigravity and Claude Desktop** (no DOM injection, no focus stealing, horizontally draggable with per-client saved offset). Click once to open the quick picker beside the active window with search, filters, favorites, double-click apply, and live opacity/underlay/layer controls. Toggleable from Settings and the tray menu.
- **Codex** adds **打开全页** (Open full page) in the companion and the shortcut `LumaPane.exe --open-codex-panel`. To browse beside a chat, start a new local conversation and choose **＋ → LumaPane** in the right panel. Some versions list it under **Plugins**. You can also type `$`, search for `lumapane` and select the `$lumapane:lumapane` skill. Older conversations may lack newly installed tools.
- **Antigravity** adds the `/lumapane` skill and requests eager loading for `open_lumapane`. In the desktop app, use the side panel’s **＋** menu or open **Plugins → LumaPane** for a full page. The CLI and IDE provide text instructions.
- **Claude Code** adds an official `AbovePrompt` quick-launch button (opens the panel directly without spawning the binary during render) and fixes missing wallpaper cards in older embedded desktop engines, including 2.1.335. Select a title from the text list on older versions. Engines with image support retain cover previews. After the update, run `/reload-plugins`, then `/lumapane`. The new compatibility alias is `/open_lumapane`.

### Connections and controls

- Without embedded UI support, `open_lumapane` in Codex and Antigravity now returns text by default without launching a separate picker. You can still run `LumaPane.exe` manually.
- Embedded panels now show connection status and a **重新连接** (Reconnect) option. Reconnecting checks status without resubmitting the previous action. Slider handling now accounts for the final value when you release the control.

## 0.2.0 · Windows preview

### Three bundled plugins

- In **客户端插件** (Client plugins), install all three plugins together or install, check, update and remove each one individually. Per-user installation preserves client binaries and stops on naming conflicts or unexpected modifications.
- **Claude Code** opens a panel with `/lumapane` in the desktop Code tab or a local terminal. Terminals support number keys and skip cover transfers.
- **Antigravity** offers **Plugins → LumaPane** and a sidebar plus menu in the desktop app. In **Codex**, ask a new session to call `open_lumapane`. Embedded panels require MCP Apps support. The standalone desktop app also works on its own.
- All three panels support search, filters, favorites, layout, opacity, clearing a background and pausing or resuming all backgrounds. Opacity changes apply live to the selected active wallpaper. While paused, the app saves changes for later.
- Client icons come from local installations. The desktop app and web panels bundle Google Sans. The Claude Code panel uses its host font.

### Experimental page layers

- **Codex and Antigravity desktop** can display wallpaper beneath the text of the main page. Save your work, quit the client from the tray and choose **分层启动** (Launch with page layers) in LumaPane. Each launch requires confirmation. The plugin shows layer controls only during a connection initiated by the desktop app.
- Image delivery starts when LumaPane recognizes a supported main workspace. Otherwise it displays **等待进入客户端工作区** (Waiting for the client workspace). Antigravity onboarding pages receive no wallpaper.
- Independent defaults are **28% wallpaper shade**, **18% conversation background**, **56% sidebar**, **38% top bar**, **54% composer** and **3 px wallpaper blur**. Only Codex offers separate controls for **user message bubbles at 54%** and the **right tool pane at 56%**. Replies are unaffected. Existing profiles use the former bubble value as the initial composer setting. A 100% shade hides the wallpaper. Blur ranges from 0 to 16 px.
- Live frame rate caps are **15, 24, 30, 45 or 60 fps**. The default is **30 fps**. The source, encoder and page renderer limit the actual rate. **恢复分层预设** resets both appearance and the cap.
- **断开分层** (Disconnect layers) removes temporary styles and keeps settings for the next manual launch. **改用兼容模式** (Switch to compatibility mode) restores window compositing. If connection fails, fully quit the client before retrying. Claude Code and terminals do not support page layers.
- LumaPane connects to a signed client it starts through an anonymous debugging pipe. The interface can access session content. LumaPane sends wallpaper images, applies styles and checks the result without reading chats, capturing client screenshots or opening a debugging port.
- Antigravity also checks the loopback port owner. It must be the new main process or its direct child `language_server.exe` in the same installation. Signature checks and launch use the same installation. If the helper's Google signature cannot be verified, the warning defaults to **No**. Cancel if you are unsure why.

### Claude Code native glow

- Local sessions in the desktop Code tab can sample a 20 × 12 grid of cover colors to create an abstract glass gradient. The effect displays neither the source image nor a live wallpaper. The backgrounds of **user messages** and **Claude replies** each default to 45% and can be adjusted separately. **Glass background** defaults to 42%.
- Clear the Claude window background first. Preview with **从封面取色** (Sample cover colors), then cancel or confirm theme replacement. Confirmation replaces the current session's styles and sounds. Stopping glow cannot automatically restore another Mod's theme. End the session if ownership is unclear.

### Three compatibility modes

| Mode | Effect and controls |
| --- | --- |
| **Standard** | Desktop Window Manager (DWM) blends wallpaper over the window, including text. It requires no client capture. |
| **Light theme enhancement** | Processes only LumaPane's wallpaper window or a static cover to improve color and dark text contrast on light backgrounds. Enable or disable it across all three clients while preserving each wallpaper and opacity. It falls back to standard mode when unavailable. |
| **Wallpaper underlay** | Detects background colors in the permitted client's window to preserve text and controls. Includes a dark theme option. A processing failure hides the wallpaper for readability. |

- **Standard and light theme enhancement** support 0%–85% wallpaper opacity, with presets of 10%, 18%, 36% and 52%. New Claude Desktop profiles default to 36%, other targets to 18%. Existing settings remain intact. A warning above 40% flags reduced contrast for small text. At 0% the app hides the wallpaper and releases that target's rendering resources.
- **Underlay** has its own 0%–100% background opacity control with presets of 0%, 20%, 45% and 100%. The default is 20%. Lower values reveal more wallpaper. Separate GPU wallpaper blur ranges from 0 to 12 px and defaults to 3 px.
- **流畅打底 · 60 帧** (Smooth underlay) raises the live underlay target from about 30 fps to 60 fps. Underlay windows sharing the same live wallpaper use the higher rate, which can increase GPU use and power consumption. Static covers do not trigger high-rate refresh.
- **Region controls** in the desktop app let all three clients set the left sidebar width and the heights of the top and bottom bands in the main area. Defaults are 24%, 8% and 18% of the window dimensions. Boundaries use manual percentages without tracking controls. Main, sidebar, top and bottom opacity default to 20%, 56%, 38% and 54% respectively. When all active regions reach 100%, the app releases underlay resources for that target.

### Window access and privacy

- Underlay is off by default and supports only the three desktop clients. Grant window capture access separately for each in the desktop app. Access covers matching main windows open now or later.
- After you grant access and enable **分区调节** in the companion, refresh the MCP panel in Codex or Antigravity, or `/lumapane` in Claude Desktop’s Code tab. All three panels now support separate 0%–100% opacity for the main area, sidebar, top bar and input area, both before applying a wallpaper and during playback. Older hosts support only the main area. Update both the companion and the plugin.
- Only the companion can manage access, toggle region controls or smooth underlay, and change boundaries. Plugins can switch underlay and adjust opacity after permission is granted. Syncing wallpapers across clients preserves individual modes and grants. **撤销授权** (Revoke access) stops processing and blocks plugin reactivation. Automatic backup recovery clears prior grants.
- Revocation stops capture before writing a per-client marker and the main settings. LumaPane checks markers on settings load, capture startup and periodic window checks. It retries a failed settings write. If both writes fail, the app warns again before exit because an old grant may return after restart.
- Underlay uses Windows.Graphics.Capture and the local GPU to process wallpaper and the entire selected client window. LumaPane never saves or uploads captured client frames. Windows may show a capture border. **Disable underlay before handling sensitive content or sharing your screen. It can keep running in the tray.**

### Library and terminals

- Scan Steam libraries, downloaded Workshop projects, built-in wallpapers and manually added directories. Filter by current desktop wallpaper, preview live content, use static covers or export a static Antigravity theme.
- Wallpaper Engine plays scenes, video, web projects and compatible presets in separate windows. Web content and dependent presets may access the network or play sound and require local confirmation each session. Application wallpapers are blocked.
- Clients store separate wallpaper, layout, static and focus settings. After starting a terminal binding, switch to the target window within 10 seconds. All tabs in the window share the background. Terminals cannot use underlay.

### Performance and recovery

- Background startup from a plugin defers library, font and control loading. The plugin thumbnail cache limits both item count and total bytes.
- Page layers stream live wallpaper as 1280 × 720 JPEG frames. When two clients share a playback window, the encoder uses the higher frame rate cap. Each client takes the latest frame at its own rate without building a queue. Lower both caps or use a static cover to reduce the shared encoding load.
- Live preview and clients can share playback windows for the same project. Rapid changes combine pending requests, cancel outdated work and reclaim old windows.
- Window tracking adapts to the display mode and stops frequent checks when no layers are bound. Resizing reuses buffers where possible. Minimizing releases idle capture buffers.
- By default, the app releases idle rendering windows after a target stays hidden for about six seconds, preserving resources still in use elsewhere. It can reclaim dedicated playback windows after pause, clear, exit or an unexpected shutdown.

### Known limits

- Page layers target the connected main page. Client changes may break styling. Other windows and embedded pages may look different.
- Compatibility modes composite on the Windows desktop independently of client backgrounds. Underlay relies on pixel colors. Scrolling or moving the window may introduce a brief delay, and graphics close to the background color can be misclassified.
- Light theme enhancement and underlay increase GPU load. Start at **720p**. Results depend on the Wallpaper Engine version, project dependencies and graphics drivers.
- Always-on-top windows, remote sessions and some client versions may prevent effects or embedded panels from appearing.

See the [English overview](README.en.md) and [Security and privacy](SECURITY.md#en).

### Acknowledgments

[XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism) ([GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)) inspired the page layer design. LumaPane implements styling and wallpaper delivery independently and uses no code from that project.
