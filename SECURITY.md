# LumaPane 0.2.6 · 安全与隐私 · Security and privacy

[简体中文](#zh-cn) · [English](#en)

<a id="zh-cn"></a>

## 如何私下报告问题

如果仓库提供 [GitHub 私密报告入口](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/report-privately)，请选择 **Report a vulnerability**。否则请私下联系维护者。找不到私密渠道时，可在仓库中仅请求联系方式，先不要披露漏洞细节。

请附上 LumaPane、Windows、客户端和 Wallpaper Engine 版本、问题影响，以及用自制测试项目复现的最少步骤。隐去用户名、路径和项目标识。不要附上聊天记录、凭据、完整设置、插件通信原文、桌面截图或他人的壁纸。

报告性能问题时，请说明测试场景和采样时长，只分享耗时、CPU 占用率和内存用量等汇总数据。原始性能跟踪文件、日志和崩溃转储可能包含本机路径、进程参数和内存内容。

## 三种兼容模式

LumaPane 通过进程身份、窗口类别和位置识别目标。手动绑定终端后，该窗口内所有标签页都会显示效果。**单独绑定的终端窗口不支持壁纸打底。**

- **普通模式**通过 Windows 桌面窗口管理器（DWM）显示 Wallpaper Engine 为 LumaPane 单独打开的具名壁纸窗口或静态封面。使用默认字色时不捕获客户端画面。
- **窗口快捷按钮**使用非激活的 Win32 顶层工具窗口贴靠在四个桌面客户端右上角，不注入客户端页面、不读取聊天或截图，也不开放调试接口。点击后在本机伴侣进程内滑出快捷面板。可在设置或托盘菜单随时关闭。
- **会议 / 录屏自动隐藏**默认关闭。开启后在首次显示壁纸前检查进程名，随后定期检查。匹配到 OBS、腾讯会议、Zoom、Teams 等软件时隐藏壁纸、打底并收起快捷抽屉。无法枚举进程时保持隐藏。它不读取窗口标题、命令行或屏幕画面。轮询存在延迟，也无法识别所有录屏或浏览器共享，分享前请手动暂停并关闭预览、图库和客户端内的面板。
- **浅色增强**用 GPU 减弱壁纸中的白色并增强色彩。单独使用时，它只处理上述壁纸窗口的画面或静态封面。
- **壁纸打底**还会捕获整个客户端窗口，画面可能包含聊天、代码、内置终端和凭据。默认关闭，须在 LumaPane 桌面程序中分别授权 Codex、Claude 桌面版、Antigravity 或 DeepSeek Harness。授权保存在对应的本机配置中（`BaseAllowed`），适用于该客户端通过身份验证的本地主窗口，包括之后打开的窗口。插件能查看授权状态，只能为已授权的客户端启用打底。要阻止插件再次启用，请在桌面程序中选择对应客户端，点击 **撤销授权**。

打底使用 Windows.Graphics.Capture 的 [`CreateForWindow`](https://learn.microsoft.com/zh-cn/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) 逐窗捕获，排除鼠标指针，不捕获整个桌面。Windows 可能显示捕获边框。GPU 按客户端像素的亮度和色彩计算遮罩，调节壁纸颜色和透明度。柔化仅作用于壁纸。LumaPane 不把客户端帧读回 CPU、编码为 JPEG、传给插件或其他客户端，也不保存或上传这些帧。**合成结果仍可能显露文字或图形的轮廓。处理敏感信息或共享屏幕前，请关闭打底。**

**分区调节只改变显示效果。** 四端普通模式和打底模式按窗口比例划分主区、左右栏、顶部栏、输入区和底栏，手动设置输入框宽度和各区边界。程序不跟踪真实控件位置，也不操作 Windows 任务栏。普通模式下，分区调节本身无需捕获客户端。只要任一区域还在显示打底壁纸，打底仍会处理整个客户端窗口。请勿用分区遮挡敏感内容。

**客户端文字颜色。** 每端保存一个 `#RRGGBB` 色值或空字符串，以及自动增强偏好。旧配置中的默认勾选不会自动启用无固定色的窗口处理。普通或浅色增强模式下，在允许着色且显示壁纸时，选定字色或启用跟随主题的增强会通过 Windows Graphics Capture 处理获准客户端的整个主窗口。授权与打底独立，仅在本机桌面伴侣或抽屉中确认，设置中的标识必须与该客户端的 .ink 记录相符。恢复备份时需重新授权。点文字颜色旁的 **恢复默认**、撤销、暂停或完全遮挡后停止处理。文字着色和已授权的打底模式在本机 GPU 上根据亮度、色彩和局部对比度尝试给近中性笔画着色。部分小字可能漏色，图标和图像中的细线也可能着色。仅使用普通模式渐变无需获取客户端画面。页面分层向内置样式传入校验过的颜色和开关值，不接受用户提供的 CSS 或脚本。

**DeepSeek 原生文字样式**　关闭自动增强文字对比度时，已授权的 DeepSeek 桌面插件通过宿主现有的所有者通道和仅限当前用户的本机命名管道同步颜色。伴侣核验同一 Windows 会话中的 DeepSeek 签名进程。管道只传递七个字符的色值或清除标识及其回执。插件只设置应用根节点的标签颜色变量，不检查会话内容。收到回执后伴侣关闭额外的 GPU 文字层。断线时清除样式，仍有授权时可回退到 GPU 着色。启用自动对比度后，自选字色使用已授权的 GPU 路径。窗口帧、亮度分块和笔画覆盖图仅用于本机合成。停止着色时释放相应资源。普通模式只开启渐变时只需壁纸纹理。

**捕获边框**　在桌面伴侣或右上角抽屉中，勾选 **阅读渐变 → 隐藏捕获黄框**，让 LumaPane 为当前客户端向 Windows 申请隐藏捕获边框。默认关闭。它不授予捕获权限，也不更改系统隐私设置。[Windows 不允许或其他程序要求显示边框时](https://learn.microsoft.com/zh-cn/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100)，黄框仍可能出现。此选项只适用于当前客户端的文字着色和打底会话，内嵌面板无法通过工具调用改动它。

**插件权限。** 壁纸打底的授权与撤销、流畅打底开关和分层启动确认仍归桌面伴侣管理。内嵌面板只为当前客户端正在使用的壁纸提供外观设置。私有 `appearance` 请求须同时匹配当前客户端、壁纸修订标识和显示模式，每次只接受一个经校验的字段。分区开启后才接受各分区和边界参数。面板能看到对应百分比及预选色值。指令不能授权、切换显示模式、启动分层连接或修改终端。

兼容旧版面板的 `base` 和 `apply` 仍可在已授权、已开启分区时提交原有四区底色。显式指定 `target`、`id`、`baseMode=true`、主区 `panelOpacity` 和布尔值 `darkBase`。其他三区的 `regionSide`、`regionTop`、`regionBottom` 须一起附加或全部省略。四个不透明度值均须为 0 至 100 的整数。原有参数保留独立底栏、右栏和文字选色。

暂停播放、移除背景、撤销授权、离开打底模式或退出程序会释放对应的客户端捕获会话。关闭主窗口到托盘后，打底仍可继续运行。浅色增强失败时会回退到普通模式，打底失败时会隐藏背景。

**撤销记录。** 撤销打底时，当前实例先停止该客户端的捕获，再尝试写入 `settings.json.<app>.revoked` 和主设置。标记包含 16 字节随机版本号，防止旧实例覆盖较新的撤销。加载设置、启动捕获和定期检查窗口时，发现标记或无法核实标记都会禁用相应的打底。其他运行实例可能要等到下一次检查才停止。重新授权时，程序先核对标记版本并保存设置，成功后才清除相应标记。请勿单独删除标记。

主设置保存失败时，已写入的标记仍可阻止重启后恢复旧授权，程序会重试保存。若两处都写入失败，重启后旧授权可能恢复。此时请在退出提示中选 **否**，修复目录写入权限，等到保存成功。若收到释放捕获失败的提示，请完全退出 LumaPane。

## 可选的页面分层

**仅适用于 Codex 和 Antigravity 桌面版。** 每次都要保存工作并从托盘完全退出对应客户端，再在 LumaPane 中点击 **分层启动** 并确认。LumaPane 核验程序签名，启动新进程，以匿名管道连接其调试接口。正式版本按客户端的默认资料位置启动，可能载入已有账号和会话。独立测试构建可指定临时资料目录。程序可以记住分层偏好，插件能在连接期间调节外观，不能代替你启动调试连接。

**调试接口的权限超出外观设置。** [调试协议允许执行页面脚本](https://chromedevtools.github.io/devtools-protocol/tot/Runtime/#method-evaluate)，掌握连接的程序可能访问会话内容。LumaPane 在隔离的脚本环境里检查顶层页面的来源和界面标志，使用内嵌脚本添加画布和 CSS，定期检查工作区布局。只有检测到匹配的工作区后才开始供图。

**Antigravity 的本机页面服务。** LumaPane 选定通过签名和产品检查的主程序，再检查同一安装目录中 `language_server.exe` 的 Google 签名。确认后沿用同一次选择。辅助文件缺失、无法读取或无法验签时，警告默认选 **否**。只有明确选择继续才会启动分层。若不确定安装是否可信，请取消。

连接或重新连接时，LumaPane 查询 Windows 的 IPv4 TCP 监听表，核对页面端口在 `127.0.0.1` 上的唯一监听进程。它不向该端口发探测请求。监听者须为本次启动的 Antigravity 主进程，或由它直接启动、创建时间不早于它的配套服务。程序核对 Windows 会话、进程标识、创建时间和预期程序路径，再复查监听归属。通配监听、多个候选或无法核实时不向该页面供图。这些检查只确认连接当时的进程关系，无法保证服务文件和页面内容始终可信。

LumaPane 不请求聊天正文、输入内容或客户端截图。枚举页面时，[协议回复](https://chromedevtools.github.io/devtools-protocol/tot/Target/#type-TargetInfo)可能把标题和网址带入内存。程序只从页面列表提取类型和标识，不记录原始回复。

**客户端会收到壁纸图像。** 动态壁纸取自本次启动并核验的 Wallpaper Engine 专属窗口。程序将动态壁纸帧读入 CPU 可访问的内存并编码为 JPEG。默认传输尺寸为 1280 × 720。仅在实际渲染为 4K 时传送 3840 × 2160 帧。静态封面也会解码并重新编码。LumaPane 在内存中传送这些图像，不另存帧文件。管道发送壁纸图像和样式参数，不发送客户端帧、壁纸路径或项目脚本。画布与宿主页共享，页面脚本或扩展可能读取壁纸。请只选择愿意向该客户端展示的内容。

**页面控件与帧率。** 可分别调整会话区、侧栏、顶栏和输入框的底色。Codex 还支持单独调整用户消息气泡和右侧工具面板。这些样式不会限制宿主页访问壁纸。动态壁纸可设每秒 15、24、30、45 或 60 帧的上限，默认 30。实际帧率受壁纸源、编码和页面绘制速度限制。降低上限可减少处理量，客户端仍会收到壁纸图像。

LumaPane 不开放网络调试端口。Antigravity 可使用自己的本机网页服务，客户端和网页壁纸仍可能联网。暂停或移除背景会停止供图，调试连接可继续存在。选择 **断开分层** 可关闭连接并保留偏好，选择 **改用兼容模式** 可恢复普通使用。连接异常中断时，页面会尝试在心跳超时后移除样式。要结束以调试参数启动的进程，请保存工作、完全退出客户端，再从原图标启动。

**开发测试。** 像素测试仅对自建的色板或测试窗口取样。`build.ps1 -BaseTests` 或测试程序的 `--base-tests` 会为三个真实客户端临时开启打底，可能短暂还原最小化的窗口。它只检查窗口状态和渲染计数，不读取客户端像素值。仅在同意测试全部三个客户端且适合展示其窗口时运行。

## 全局播放权限

桌面伴侣、快捷抽屉和四个插件均可调整 **整个 Wallpaper Engine 的音量和静音，包括桌面壁纸**。0% 会静音并保留之前的音量，调高至 1%–100% 会解除静音。即使只选了一个客户端，操作也会影响引擎的其他壁纸。系统主音量和其他应用的音量保持原样。Windows 音量混音器可能在退出或卸载后保留修改，必要时请手动调回。

LumaPane 枚举活动输出设备上的 Windows 音频会话，核验进程身份、安装路径和签名，仅对匹配的引擎主进程及同一安装下的 `webwallpaper32.exe` 或 `webwallpaper64.exe` 应用音量设置并读回状态。切换静音时还向引擎发送静音或取消静音指令。仅发送指令无法确认声音已改变。此功能不录音、不访问麦克风。面板会收到音量、静音状态和同步提示。

渲染分辨率由所有 LumaPane 客户端共享，可选 720p、1080p（新配置默认）、1440p 或 4K。切换会重新加载动态壁纸，网页项目可能再次执行脚本。

## 显卡负载与窗口遮挡检查 · 0.2.4

默认开启 **自动平衡显卡负载**，所选分辨率作为上限。持续高负载时程序会临时降低分辨率，负载回落后逐档恢复。每次切换都可能重新执行网页壁纸脚本。要固定分辨率并停止 GPU 采样，请在 **客户端插件 → 播放与窗口** 中取消勾选 **自动平衡显卡负载**。

- **采样时机。** 上限高于 720p 且动态壁纸或动态预览稳定播放时，LumaPane 每隔几秒在本机采样。暂停、没有动态渲染需求或正在切换渲染窗口时停止安排新采样，已开始的采样结果会被丢弃。若关闭闲置窗口释放功能，客户端最小化后渲染和采样仍可能继续。
- **采样范围。** Windows GPU 3D 性能计数器包含其他应用的进程标识（PID）和利用率。程序枚举本机进程名、PID 和父 PID，结合 Windows 会话、创建时间和可执行文件路径核验 Wallpaper Engine 及其辅助进程。程序按 3D 引擎汇总负载，根据最繁忙引擎的总利用率和其中由 Wallpaper Engine 占用的部分调整画质。
- **数据保留。** 计数器读数、PID 集合和核验过的进程身份仅在内存中短期缓存。采样器不读取命令行、聊天、代码或屏幕内容。LumaPane 会保存开关和分辨率偏好，不保存或上传采样数据。
- **遮挡复核。** 客户端休眠和动态预览另行检查显示器与窗口的几何范围、前后顺序、可见性和窗口样式，并核对窗口归属。此检查不读取窗口标题或像素，也不需要壁纸打底授权。关闭自动平衡不会停用遮挡检查。

## 本地文件与外部内容

- **本地文件。** 扫描器读取 Steam 库信息、项目清单和预览图。它还会读取 Wallpaper Engine 的 `config.json`，按当前 Windows 用户匹配桌面选用的项目。选择、收藏、目录路径和打底授权以明文保存在 `%LOCALAPPDATA%\LumaPane\settings.json` 及可能存在的 `settings.json.bak` 中。同一账号下的程序可修改这些设置。程序自动从备份恢复时会清除打底授权。请使用可信的本地目录，映射盘可能产生网络访问。
- **字体。** 桌面程序和 MCP 面板使用内嵌的 Google Sans 子集，显示时无需向 Google 请求字体。源码的 `assets/fonts/` 和发布包的 `licenses/GoogleSans/` 附有 [SIL OFL 1.1](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/OFL.txt) 许可与商标说明。
- **动态内容。** [Wallpaper Engine](https://help.wallpaperengine.io/zh/functionality/cli.html) 使用单独的命名窗口播放壁纸。项目路径和预设参数可能出现在本机进程命令行中。网页壁纸及依赖网页的预设需要本次运行授权，可能执行脚本、联网或播放声音。请仅批准可信项目。LumaPane 禁止启动应用程序类壁纸。

## Claude Code 原生柔光

仅限 Claude 桌面版的本机 Code 会话，目标须为 **Claude 桌面**。先清除该客户端的窗口背景，再点 **从封面取色**。本机程序把所选静态封面采样为 20 × 12 的 RGB 色板。此次取色只返回成功状态和 240 个颜色值，仍可能透露封面的粗略布局。Mod 将其合并为 15 组渐变色，生成静态 SVG 预览。柔光不播放原壁纸，不使用调试管道或客户端捕获。浏览图库时，桌面面板仍可单独接收缩略图。

点击 **确认替换主题** 会改写本会话共享的主题，原有样式和声音设置可能丢失，停用后无法自动还原。识别到其他 Mod 的主题时，LumaPane 会让出控制权。收到本插件柔光场景的渲染请求后，才可分别调节用户消息、Claude 回复和玻璃底色的不透明度，或选择 **停用柔光**。无法确认归属时可结束该会话。暂停或退出 LumaPane 桌面程序不会清除此会话主题。

## 插件权限与安装位置

每个插件都包含一份以当前用户权限运行的 LumaPane 程序。面板可搜索壁纸、修改收藏、为对应客户端或已绑定终端应用或清除背景。**暂停和恢复影响桌面程序管理的所有背景，包括页面分层。** 暂停期间从插件应用壁纸只会保存选择。控制请求可启动托盘进程，通过限当前用户的本机命名管道传递。插件接口没有监听网络端口。同一 Windows 账号下的其他程序也可能发送本地请求。

| 客户端 | 安装和调用方式 |
| --- | --- |
| Claude Code | 默认写入 `%USERPROFILE%\.claude\skills\lumapane`，支持 `CLAUDE_CONFIG_DIR`。Mod 在会话开始时注册 `/lumapane`，面板通过标准输入输出调用本地程序。 |
| Codex | 使用桌面版 CLI 注册 `lumapane@lumapane-local`。本地市场位于 `%LOCALAPPDATA%\LumaPane\codex-market`。CLI 管理 `CODEX_HOME` 下的配置和缓存，默认目录为 `%USERPROFILE%\.codex`。首次安装和部分状态检查时，安装器会在 `config.toml` 中查找同名记录，以免覆盖现有配置。 |
| Antigravity | 写入 `%USERPROFILE%\.gemini\config\plugins\lumapane`。插件内的 `mcp_config.json` 指向自己的程序副本。 |
| DeepSeek Harness | 伴侣在 `%USERPROFILE%\.lumapane\deepseek\lumapane` 存放受管理的离线包。调用已签名客户端的 `dsh plugin --profile desktop` 注册或移除本地链接。只有桌面宿主的本机已认证所有者可连接。插件复用现有宿主通道，点击后才启动自己的标准输入输出子进程，不新开端口。 |

**客户端能看到面板数据。** 搜索词会经过宿主，面板可获得分页的标题、缩略图、项目标识、类型、收藏、桌面在用标记和播放设置。接口按项目标识选择壁纸，不接收任意文件路径。Codex 和 Antigravity 的 MCP 接口使用标准输入输出。公开工具 `open_lumapane` 用于打开选择器。面板工具 `lumapane_view` 将数据放在 `_meta.lumapane`，普通工具回复只含提示。面板的会话标记可防止误调用，宿主仍可读取它和面板数据。请仅使用可信的客户端和扩展。若不希望客户端获取图库信息，请只用独立桌面程序。

## 退出、卸载与分享

关闭主窗口默认保留托盘进程。选择“退出程序”停止桌面程序管理的效果。更新或卸载时，先关闭对应客户端及托盘程序，再从原解压目录启动 LumaPane，在“客户端插件”逐一操作。遇到文件锁定、同名冲突或手工修改时，请先检查并备份，勿直接删除客户端目录。要彻底清除本机设置，请在退出后同时删除主设置、备份和对应的撤销标记。分享导出的 Antigravity 主题前，请确认有权分发其中的封面图。

<a id="en"></a>

## Report a concern privately

Use **Report a vulnerability** if the repository offers [GitHub private reporting](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/report-privately). Otherwise contact the maintainer privately. If you cannot find a private channel, request one in the repository and withhold the details.

Include the LumaPane, Windows, client and Wallpaper Engine versions, impact, and minimal reproduction steps using synthetic content. Redact usernames, paths and project IDs. Omit chats, credentials, settings, raw plugin messages, screenshots and third-party wallpapers.

For performance reports, describe the workload and sampling duration. Share only aggregate timings, CPU usage and memory usage. Raw traces, logs and crash dumps can contain local paths, process arguments and memory contents.

## Three compatibility modes

LumaPane identifies targets by process identity, window class and position. A manually bound terminal shows the effect across all tabs in that window. **Standalone terminal windows cannot use wallpaper underlay.**

- **Standard mode** uses Desktop Window Manager (DWM) to show a separate, named window opened by Wallpaper Engine for LumaPane or a static cover. With the default text color, this mode does not capture client pixels.
- **Window quick button** uses a non-activating Win32 tool window docked beside each desktop client's titlebar. It performs no DOM injection, reads no chats or screenshots, and opens no debugging endpoint. Clicking it slides out the quick panel inside the local companion process. It can be disabled in Settings or the tray menu.
- **Meeting and recording auto-hide** is off by default. When enabled, it checks process names before the first wallpaper frame and periodically afterward. It hides overlays and underlays and closes the dock drawer when it detects a supported app. If enumeration fails, wallpapers stay hidden. It reads no window titles, command lines or pixels. Polling has a delay and cannot cover all recording tools or browser sharing. Before sharing, pause manually and close previews, galleries and client panels.
- **Light theme enhancement (浅色增强)** uses the GPU to reduce whites and boost color. On its own, it processes only that wallpaper window or the static cover.
- **Wallpaper underlay (壁纸打底)** also captures the entire client window, which may show chats, code, integrated terminals or credentials. It is off by default. Grant permission separately for Codex, Claude Desktop, Antigravity or DeepSeek Harness in the LumaPane desktop app. The local profile stores this permission as `BaseAllowed`. It covers verified local main windows of that client, including windows opened later. Plugins can see the permission status and enable underlay only for an authorized client. To prevent reactivation by a plugin, select that client in the desktop app and choose **撤销授权** (Revoke access).

Underlay uses Windows.Graphics.Capture [`CreateForWindow`](https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) for each window. It excludes the mouse pointer and never captures the entire desktop. Windows may show a capture border. The GPU uses each client pixel's luminance and color to compute a mask that adjusts wallpaper color and opacity. Only the wallpaper is softened. LumaPane does not read client frames back to the CPU, encode them as JPEG, pass them to plugins or other clients, save them or upload them. **The composite can still reveal outlines of text or graphics. Turn off underlay before working with sensitive information or sharing your screen.**

**Region controls only change appearance.** All four clients use window percentages for the main area, left and right sidebars, top bar, input and footer in overlay and underlay modes. You can adjust the boundaries and input width. LumaPane does not track actual controls or modify the Windows taskbar. Changing overlay regions alone does not require capture. Underlay still processes the entire client window while any region displays the wallpaper. Do not rely on regions to conceal sensitive content.

**Client text color.** Each profile stores a `#RRGGBB` value or an empty string and a separate adaptive contrast preference. A legacy check mark with no color does not opt into automatic tinting. In standard and enhanced modes, choosing a color or enabling adaptive contrast with no color on a visible wallpaper can trigger Windows Graphics Capture of the whole client window after approval. Only the local companion or drawer can grant access, independently of underlay. A matching per-client .ink record and settings entry are required. Restoring a backup requires fresh consent. Using **恢复默认** beside the color, revoking, pausing or fully covering the window stops processing. In both tinting and authorized underlay, the local GPU uses luminance, color and nearby contrast to tint neutral strokes. It can miss small type or tint icons and thin lines in images. Gradients alone in standard mode require no client capture. Page layers use validated colors and switches in bundled styles. Arbitrary CSS and scripts are rejected.

**DeepSeek label styles.** With adaptive contrast off, the desktop plugin uses the authenticated owner route and a local, user-restricted named pipe. The companion verifies the signed DeepSeek process in its Windows session. The pipe carries a seven-character color or reset marker and its acknowledgement. Only the app root’s label variables change. The plugin never inspects conversations. Once acknowledged, the separate GPU text layer stops. On disconnect the client clears the style and authorized GPU tinting may resume. With adaptive contrast on, custom colors use authorized GPU composition. The current window texture, luminance blocks and stroke coverage stay in local GPU resources and are released with the layer. Standard gradients alone need only the wallpaper texture.

**Capture border**　In the desktop companion or top-right drawer, enable **阅读渐变 → 隐藏捕获黄框** to request a borderless capture session for this client. It defaults to off. It grants no access and leaves system privacy settings unchanged. [Windows may still show the border](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100) if permission is unavailable or another app requires it. The setting applies only to client tint and underlay sessions. Embedded panel calls cannot change it.

**Plugin permissions.** Underlay consent and revocation, the smooth underlay switch and page launch confirmation stay with the companion. Embedded panels offer appearance settings for the current client's active wallpaper. Each private `appearance` request must match the client, wallpaper revision and display mode and carry exactly one validated setting. Individual regions and boundaries require region controls to be on. The panel can see the corresponding percentages and selected color. The command cannot grant permission, switch display mode, start a page session or target a terminal.

Older panels can still submit the original four background opacities with `base` or `apply` when authorized and regions are on. Specify `target`, `id`, `baseMode=true`, main area `panelOpacity` and a Boolean `darkBase`. Include `regionSide`, `regionTop` and `regionBottom` together or omit all three. Each opacity must be an integer from 0 to 100. These fields preserve the separate footer, right sidebar and text color.

Pausing playback, removing a background, revoking permission, leaving underlay mode or quitting LumaPane releases the corresponding client capture sessions. Underlay can continue while LumaPane runs in the tray. If light theme enhancement fails, LumaPane returns to standard mode. If underlay fails, it hides the background.

**Revocation markers.** When you revoke underlay access, the current instance stops capture for that client before trying to write `settings.json.<app>.revoked` and the main settings. The marker carries a random 16-byte version to prevent a stale instance from overriding a newer revocation. LumaPane checks when loading settings, starting capture and polling windows. A present or unreadable marker disables underlay for that client. Other running instances may take until their next check to stop. When you grant access again, LumaPane verifies the marker version and saves the settings before removing the matching marker. Keep the marker with your settings.

If the main settings write fails, a saved marker still blocks the old grant after restart and LumaPane retries the save. If both writes fail, the old permission may return after restart. Choose **否** (No) at the exit prompt, restore write access to the settings folder and wait for a successful save. If LumaPane reports that it could not release capture, quit the app completely.

## Optional page layers

**Available for Codex and Antigravity desktop only.** For each launch, save your work, quit the client completely from the tray, then select **分层启动** (Launch with page layers) in LumaPane and confirm. LumaPane verifies the executable's signature and starts a new process with an anonymous debugging pipe. Release builds use the client's default local profile, which may include existing accounts and sessions. A separate test build can specify temporary profile directories. LumaPane can remember layer preferences. Plugins can adjust appearance during a connection but cannot start a debugging connection on your behalf.

**Debugging permissions extend beyond appearance.** The [debugging protocol supports script execution](https://chromedevtools.github.io/devtools-protocol/tot/Runtime/#method-evaluate). Software controlling the connection could access session content. In an isolated JavaScript context, LumaPane runs bundled code to check the top-level page's origin and interface markers, add a canvas and CSS, and periodically check the workspace layout. It starts sending images only after detecting a matching workspace.

**Antigravity's local page service.** LumaPane selects a main executable that passes its signature and product checks, then checks the Google signature on `language_server.exe` from the same installation. Launch uses that same selection. If the helper is missing, unreadable or unverifiable, the warning defaults to **No**. Continuing requires explicit confirmation. Cancel if you are unsure whether to trust the installation.

On attachment and reattachment, LumaPane checks the Windows IPv4 TCP listener table for a unique listener on `127.0.0.1` at the page's port. It sends no probe to that port. The listener must be the newly launched Antigravity process or its direct service child, created no earlier than the parent. LumaPane checks the Windows session, process IDs, creation times and expected executable paths, then rechecks listener ownership. Wildcard listeners, ambiguous results or failed checks prevent image delivery to that page. These checks establish process relationships at attachment time. They cannot guarantee the ongoing integrity of the service or page content.

LumaPane does not request chat bodies, input contents or client screenshots. [Page discovery replies](https://chromedevtools.github.io/devtools-protocol/tot/Target/#type-TargetInfo) may bring titles and URLs into memory. LumaPane extracts only page types and IDs from the list and does not log raw replies.

**The client receives wallpaper images.** For live wallpaper, LumaPane verifies the dedicated Wallpaper Engine window it opened, reads its frames into CPU-accessible memory and encodes them as JPEG. The default stream size is 1280 × 720. LumaPane sends 3840 × 2160 frames only while the active render resolution is 4K. Static covers are also decoded and re-encoded. LumaPane streams these images from memory without saving frame files. The pipe carries wallpaper images and appearance settings without sending client frames, wallpaper paths or project scripts. The host page shares the canvas, so its scripts or extensions may read the wallpaper. Choose content you are willing to share with that client.

**Page controls and frame rate.** You can adjust the backgrounds of the conversation, sidebar, top bar and composer separately. Codex also has separate controls for user message bubbles and the right tool pane. These styles do not restrict the page's access to wallpaper images. Live wallpaper has a selectable cap of 15, 24, 30, 45 or 60 fps, with 30 as the default. The source, encoder and page renderer limit the actual frame rate. Lowering the cap can reduce processing load while the client still receives wallpaper images.

LumaPane opens no network debugging port. Antigravity may run its own local web service. Clients and web wallpapers may still access the network. Pausing or clearing the background stops the image stream and can leave the debugging connection open. Select **断开分层** (Disconnect layers) to close the connection and keep your preferences, or **改用兼容模式** (Switch to compatibility mode) to return to the standard controls. After an unexpected disconnect, the page attempts to remove the styling once heartbeats expire. To end the process started with debugging flags, save your work, fully quit the client and relaunch it from its usual icon.

**Developer tests.** Pixel tests sample only synthetic color patterns or purpose-built test windows. Running `build.ps1 -BaseTests` or the test executable with `--base-tests` temporarily enables underlay for all three real clients and may briefly restore minimized windows. It checks window state and rendering counters without reading back client pixels. Run it only with consent for all three clients and when it is safe to show their windows.

## Global playback permissions

The companion, shortcut drawer and all four plugins can adjust **volume and mute for all of Wallpaper Engine, including desktop wallpaper**. Setting 0% mutes while preserving the previous level. Raising the level to 1–100% unmutes. Selecting one client still affects the engine’s other wallpapers. System master volume and other apps stay unchanged. Windows Volume Mixer may retain the changes after exit or removal. Restore your previous mixer settings manually if needed.

LumaPane enumerates Windows audio sessions on active output devices and checks process identity, installation path and signature. It adjusts and reads back only matching engine sessions and sessions belonging to `webwallpaper32.exe` or `webwallpaper64.exe` in the same installation. Toggling mute also sends a mute or unmute command to the engine. Sending a command alone cannot confirm a change in sound. This feature neither records audio nor accesses the microphone. Panels receive the volume, mute state and sync status.

Rendering resolution is shared across LumaPane clients. Choose 720p, 1080p (default for new installations), 1440p or 4K. Switching reloads live wallpapers and may run web project scripts again.

## GPU load and window occlusion checks · 0.2.4

Automatic GPU balancing is on by default. The selected resolution sets a ceiling. LumaPane lowers the resolution under sustained load and restores it in steps as load drops. Each change may run web wallpaper scripts again. To keep a fixed resolution and stop GPU sampling, open **客户端插件 → 播放与窗口** (Client plugins → Playback and windows) and clear **自动平衡显卡负载** (Automatically balance GPU load).

- **When sampling runs.** With a ceiling above 720p, LumaPane samples locally every few seconds during steady live playback or live preview. It stops scheduling samples and discards pending results when paused, when live rendering is no longer needed or while switching renderers. If idle window release is disabled, rendering and sampling may continue while a client is minimized.
- **What sampling covers.** Windows GPU 3D performance counters include process IDs (PIDs) and utilization for other apps. LumaPane enumerates local process names, PIDs and parent PIDs. It checks Windows sessions, creation times and executable paths to identify Wallpaper Engine and its helpers. LumaPane aggregates load per 3D engine and adjusts quality using the busiest engine’s total utilization and Wallpaper Engine’s share of that load.
- **Retention.** Counter readings, PID sets and verified process identities are cached briefly in memory. The sampler reads no command lines, chats, code or screen content. LumaPane saves the switch and resolution preferences. It neither persists nor uploads sampling data.
- **Occlusion checks.** Client sleep and live preview separately check monitor and window geometry, stacking order, visibility, window styles and window ownership. These checks read no window titles or pixels and require no underlay permission. Turning off automatic balancing leaves occlusion checks active.

## Local files and external content

- **Local files.** The scanner reads Steam library locations, project manifests and previews. It reads Wallpaper Engine's `config.json` to match desktop selections for the current Windows user. Choices, favorites, paths and underlay permissions are stored in plaintext in `%LOCALAPPDATA%\LumaPane\settings.json` and, when present, `settings.json.bak`. Other programs running under your account can edit these settings. Automatic recovery from backup clears underlay permissions. Use trusted local folders. Mapped drives may cause network traffic.
- **Fonts.** The desktop app and MCP panel use embedded Google Sans subsets without fetching fonts from Google. The [SIL OFL 1.1 license](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/OFL.txt) and trademark notice are in `assets/fonts/` in the source tree and `licenses/GoogleSans/` in the release archive.
- **Live content.** [Wallpaper Engine](https://help.wallpaperengine.io/en/functionality/cli.html) renders in separate named windows. Project paths and preset values may appear in local process arguments. Web projects and web-based presets require per-session consent and can run scripts, contact external services or play audio. Approve only trusted content. LumaPane blocks application wallpapers.

## Claude Code native glow

This option is available in local Code sessions in Claude Desktop with **Claude 桌面** selected. Clear the client's window background first, then choose **从封面取色** (Sample cover colors). The local app samples the selected static cover into a 20 × 12 RGB grid. A successful sample returns only a success flag and 240 colors, which may still reveal the cover's rough layout. The Mod combines them into 15 gradients for a static SVG preview. Native glow uses no live wallpaper playback, debugging pipe or client capture. Browsing the library can separately send thumbnails to the desktop panel.

**确认替换主题** (Confirm theme replacement) changes the theme shared by this session. Existing styles and sound settings may be lost and cannot be restored automatically. LumaPane yields control when it detects another Mod's theme. Once the Mod receives a request to render its own scene, you can adjust opacity separately for user messages, Claude replies and the glass background, or choose **停用柔光** (Stop glow). If ownership is uncertain, end the session. Pausing or quitting the LumaPane desktop app does not clear the session theme.

## Plugin access and installation

Each plugin includes a LumaPane executable running with your Windows account's permissions. Panels can search the library, change favorites and apply or clear backgrounds for their client or a bound terminal. **Pause and resume affect all backgrounds managed by the desktop app, including page layers.** Applying from a plugin while paused saves your choice for later. Control requests can launch the tray process and travel over a local named pipe restricted to the current user. Plugin interfaces open no network listener. Other programs running under the same Windows account may also send local requests.

| Client | Installation and invocation |
| --- | --- |
| Claude Code | Defaults to `%USERPROFILE%\.claude\skills\lumapane` and honors `CLAUDE_CONFIG_DIR`. The Mod registers `/lumapane` at session start. Its panel communicates with the local executable over standard input and output. |
| Codex | The desktop CLI registers `lumapane@lumapane-local`. The local marketplace lives in `%LOCALAPPDATA%\LumaPane\codex-market`. The CLI manages configuration and cache under `CODEX_HOME`, which defaults to `%USERPROFILE%\.codex`. On first install and during some status checks, the installer looks for the plugin ID in `config.toml` to avoid overwriting existing registrations. |
| Antigravity | Installs under `%USERPROFILE%\.gemini\config\plugins\lumapane`. The plugin's `mcp_config.json` points to its own executable copy. |
| DeepSeek Harness | The managed bundle lives under `%USERPROFILE%\.lumapane\deepseek\lumapane`. The signed desktop app’s `dsh plugin --profile desktop` command adds or removes a local link. The extension accepts authenticated local owner requests on the existing desktop host, launches a private stdio helper on demand and opens no new port. |

**The client can see panel data.** Search terms pass through the host. Panels receive pages of titles, thumbnails, project IDs, types, favorites, desktop selections and playback settings. The API selects projects by ID and accepts no arbitrary file paths. Codex and Antigravity communicate via MCP over standard input and output. The public tool `open_lumapane` opens the picker. The panel tool `lumapane_view` places library data in `_meta.lumapane` and returns a short message as ordinary tool content. A session token guards against accidental calls. The host can read the token and the data. Use trusted clients and extensions. Use the standalone desktop app alone to keep the library out of client panels.

## Exit, removal and sharing

Closing the main window leaves the tray process running by default. Choose **退出程序** to stop effects managed by the desktop app. Before updating or removing plugins, quit the relevant client and the tray app, then run the original extracted program and manage each plugin under **客户端插件**. If files are locked, modified or in conflict, inspect and back them up. Preserve unrelated client files. To erase local settings completely, quit and remove the settings file, its backup and the corresponding revocation markers together. An exported Antigravity theme contains the cover image. Check your distribution rights before sharing it.
