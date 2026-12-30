# LumaPane

**Windows 10 / 11 x64 · v0.2.6**

[![CI](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml/badge.svg)](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/SOUGO235/LumaPane?label=Release)](https://github.com/SOUGO235/LumaPane/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3159DA.svg)](LICENSE)
![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0f172a)

[English README](README.en.md) · [中文指南](docs/使用指南.md) · [代码签名策略](docs/CODE_SIGNING_POLICY.md) · [安全与隐私](SECURITY.md) · [更新日志](CHANGELOG.md)

<p align="center">
  <img src="assets/screenshots/reading-layout.svg" width="100%" alt="LumaPane 四端阅读布局示意，展示独立的左右栏、顶栏、主对话、输入框和底栏" />
</p>
<p align="center"><sub>阅读布局示意图 · 每个客户端可单独调节六个区域</sub></p>

在 **Codex、Antigravity、Claude 桌面版和 DeepSeek Harness** 窗口右上角点一下，就能从本机 **Wallpaper Engine** 壁纸库里换背景。每个客户端都能单独选图和调节不透明度。LumaPane 保留桌面壁纸的选择，不修改客户端程序文件。

**0.2.6 高刷修订版 R4**　[改善滚动时的文字清晰度](#standard-text)，[独立调节左侧和底部渐变](#reading-layout)。自动增强可直接跟随界面深浅，也可保留自选字色。桌面伴侣支持按客户端申请隐藏 Windows 捕获黄框。

R4 改善了工具状态行、统计标签和粗体正文的字色，减少个人页卡片、带附件的输入框和窄面板上的深色块。四个客户端共用这项修复。伴侣隐藏或最小化时暂停排版，重新打开后保留控件状态。

已安装 0.2.6 的用户请重新下载 ZIP 和校验文件，更新伴侣和插件。设置页底部应显示 **0.2.6 高刷修订版 R4**。

**[DeepSeek Harness 桌面版](clients/deepseek/README.md#中文)**　首次运行后完全退出。在 LumaPane 中点 **客户端插件 → DeepSeek Harness → 安装** 或 **更新**，重启后在左侧栏的设置上方点 **LumaPane**。仅用右上角抽屉时可免装插件。

> **[下载 0.2.6 便携包](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.6/LumaPane-0.2.6-win-x64.zip)** · [SHA-256 校验文件](https://github.com/SOUGO235/LumaPane/releases/download/v0.2.6/LumaPane-0.2.6-win-x64.zip.sha256) · [中英文更新说明](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6)

**[显卡负载自动平衡](#gpu-balance)。** 选择 4K 后，显卡持续繁忙时会暂时降低壁纸分辨率，负载回落并留有余量后逐档恢复。完全被遮挡的窗口也能休眠。

## 安装 0.2.6

准备好 .NET Framework 4.8 和 Steam 版 [Wallpaper Engine](https://help.wallpaperengine.io/zh/functionality/cli.html)。启动引擎，确认已下载的壁纸能正常播放。

### 建议手动下载 ZIP

1. 从 [0.2.6 发布页](https://github.com/SOUGO235/LumaPane/releases/tag/v0.2.6) 下载 `LumaPane-0.2.6-win-x64.zip` 和同名 `.sha256` 文件。升级前请先保存工作，右键托盘图标选择 **退出并释放壁纸**，备份 `%LOCALAPPDATA%\LumaPane\settings.json` 和需要保留的其他配置。
2. 按下方命令核对摘要。确认来源可信后，将整个 ZIP 解压到独立的新版本目录，再运行 **LumaPane.exe**。当前发布包未做代码签名（提供 SHA-256 校验）；浏览器下载运行若弹出 SmartScreen 提示，核对来源和摘要后点 **更多信息 → 仍要运行** 即可。若 ZIP 中没有项目许可证或签名说明，可在 GitHub 阅读 [MIT 许可证](https://github.com/SOUGO235/LumaPane/blob/main/LICENSE)和[代码签名策略](https://github.com/SOUGO235/LumaPane/blob/main/docs/CODE_SIGNING_POLICY.md)。

### PowerShell 单行安装命令，仅供首次安装

> **已有安装请跳过此命令。** `main` 的[安装脚本](https://github.com/SOUGO235/LumaPane/blob/main/install.ps1)和[卸载脚本](https://github.com/SOUGO235/LumaPane/blob/main/uninstall.ps1)已加入目录校验。请勿使用 v0.2.2 标签中的旧脚本，它们会递归删除目标目录。请只在默认的专用路径 `%LOCALAPPDATA%\LumaPane\App` **尚不存在**时使用下方命令。不要将 `-InstallDir` 指向已有内容的文件夹。旧版 `-Purge` 还会按 `settings.json*` 通配符删除文件，可能误删撤销授权的记录。

先审阅脚本并确认来源。以下命令先检查默认目录，再从 `main` 获取脚本。脚本会下载已发布的 ZIP、校验 SHA-256、创建开始菜单快捷方式并启动。

```powershell
if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'LumaPane\App') -ErrorAction Stop) { throw 'Install path already exists.' } else { Invoke-RestMethod https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | Invoke-Expression }
```

如需登录 Windows 后自动启动，可在系统托盘菜单勾选 **开机自动启动**。

## 可选的源码构建方式

在 `v0.2.6` 标签的源码根目录打开 Windows PowerShell 5.1。先从系统托盘退出已安装的版本，再构建并启动。

```powershell
.\build.ps1 -Test
.\build\x64\LumaPane.exe
```

## 日常使用

1. 保持 LumaPane 在后台运行。默认关闭主窗口后它会留在系统托盘。右键托盘图标可随时退出。
2. 打开 **Codex、Antigravity、Claude 桌面版或 DeepSeek Harness**，点窗口右上角的 **LumaPane 图标**，在抽屉里选图后点 **应用壁纸**，也可双击卡片直接应用。使用这个抽屉无需额外安装插件。

- 在抽屉顶栏切换跟随系统、深色毛玻璃或浅色主题。按住快捷图标可水平拖动，悬停滚动鼠标滚轮可调整不透明度。
- 默认快捷键 **Ctrl + Alt + Shift + L** 可暂停或恢复全部窗口壁纸。可选的 **会议/录屏自动隐藏** 按进程名识别 OBS、腾讯会议、Zoom、Teams 等，分享敏感内容前请手动确认画面。
- 右键图标可暂停、静音、打开完整窗口或隐藏快捷按钮。在完整窗口选 **终端窗口 → 绑定窗口**，10 秒内切到目标终端即可单独绑定。

## 音量、静音与 4K

| 在哪里 | 怎么调 |
| --- | --- |
| 四个客户端右上角的抽屉 | 点顶栏喇叭按钮切换静音，拖动 **音量**。在 **画质上限** 选 **4K**，悬停可查看当前档位。 |
| 完整窗口 | 选 **客户端插件** 打开设置，在 **播放与窗口** 调整 **壁纸音量**、**静音** 和 **渲染分辨率**。 |
| Codex、Antigravity 和 DeepSeek 内嵌面板 | 展开 **Wallpaper Engine 播放**，调整 **音量**、**静音** 和 **全局画质上限**。 |
| Claude Code 原生面板 | 在 **音量 (%)** 输入整数并提交，或用 **−5 / +5**。旁边可切换 **静音**，在 **画质上限** 里选 **4K**。 |

**音量和静音影响整个 Wallpaper Engine，包括桌面壁纸。** 音量为 0%–100%，调到 0% 即静音，调高会解除静音。静音保留之前的音量。系统主音量和其他应用不变。Windows 音量混合器可能在 LumaPane 退出后保留该设置。没有可用音频会话时会显示等待提示，可播放一张有声壁纸后再确认。

**四端共用画质上限。** 新配置默认 **1080p**（1920 × 1080），最高 **4K**（3840 × 2160）。动态壁纸切档会重新加载，播放进度可能重置。4K 会增加显存、CPU 和 GPU 负载，实际帧率取决于壁纸源和硬件。

<a id="gpu-balance"></a>

## 自动平衡显卡负载 · 0.2.4

在 LumaPane 完整窗口打开 **客户端插件 → 播放与窗口**。**自动平衡显卡负载** 默认开启。

- 显卡持续繁忙且 Wallpaper Engine 占用较高时，LumaPane 会暂时降低动态壁纸分辨率。等显卡持续有足够余量后，画质会逐档恢复。可在 **渲染分辨率** 下查看当前档位。关闭自动平衡可固定画质，抽屉中的选项会变为 **全局分辨率**。
- 同一页的 **最小化或完全遮挡 6 秒后释放闲置渲染窗口** 可单独开关。其他窗口仍在用的壁纸会继续播放。动态预览持续不可见时会停止，回来后点 **动态预览** 可重新开启。
- **壁纸打底** 按各窗口的帧率上限刷新，画面未变时跳过重复绘制。**页面分层** 在页面隐藏后暂停传输。实际渲染为 4K 时传输 4K 帧，其他档位传输 720p 帧。

<a id="client-colors"></a>

## 分区和客户端文字颜色

在完整窗口选中客户端，或在对应的内置面板选中当前已应用的壁纸。四端各自保存设置，默认沿用客户端文字颜色。Windows 任务栏和终端不参与分区或文字改色。

| 显示模式 | 如何启用 | 怎样让壁纸更明显 |
| --- | --- | --- |
| **普通 / 浅色增强** | 选图后直接应用，开启 **分区调节**。仅显示壁纸时无需捕获客户端。文字着色需另行授权。 | 调高各区 **壁纸不透明度**（0%–85%）。普通模式默认 Claude 36%，其他客户端 18%。 |
| **壁纸打底** | 在完整窗口为该应用单独授权并启用 **壁纸打底**，开启 **分区调节**。 | 调低各区 **底色不透明度**（0%–100%）。可先试主区 20%、侧栏 56%。 |
| **页面分层（实验）** | 仅 Codex 和 Antigravity。彻底退出客户端，在完整窗口点 **分层启动** 并确认调试连接。 | 调低壁纸遮罩，或单独调低会话区、侧栏、顶栏、输入框和底栏的底色。Codex 还可调整用户气泡和右侧工具面板。 |

普通、浅色增强和打底按窗口比例划分主区、侧栏、顶部栏、输入框、底栏和右栏。在完整窗口展开 **区域边界** 调整宽高。左右栏贯穿全高，右栏默认宽 0%，调宽后才可见。输入框居中，缩窄后两侧归主区，底栏高度单独设置。浅色和深色预览是示意图。

<a id="reading-layout"></a>

### 阅读渐变与分区

1. 选中正在使用的壁纸，点 **套用阅读布局**。主区保留当前强度，左右栏、顶栏、输入框和底栏各有单独的值。这个按钮会重设分区大小、两侧和上下区域的强度及两个方向的渐变。已有自定义布局时，也可以只动滑块。
2. 在 **阅读渐变** 调 **向左加深** 和 **向下加深**。数值越大，任务列表左侧和输入区下方越暗。单项调到 0% 即关闭该方向。仅用普通模式渐变无需捕获客户端画面。
3. 在普通模式的 **客户端文字颜色** 中点 **允许着色**。留空颜色并开启 **自动增强文字对比度**，文字会随客户端的深浅底色自动选用浅色或深色。选定固定字色后，增强只调整字后衬底。点 **恢复默认** 可清除字色并关闭增强。

以 Antigravity 为例，打开右上角快捷抽屉，选中当前壁纸，在 **阅读渐变** 下开启增强。已授权的窗口显示 **自动增强已生效** 时，切换主题即可检查效果。旧版的默认勾选不会自动开启窗口处理，升级后需要主动开启一次。

在桌面伴侣或右上角抽屉中，勾选 **阅读渐变 → 隐藏捕获黄框**，让 LumaPane 为当前客户端向 Windows 申请隐藏捕获边框。默认关闭。它不授予捕获权限，也不更改系统隐私设置。[Windows 不允许或其他程序要求显示边框时](https://learn.microsoft.com/zh-cn/uwp/api/windows.graphics.capture.graphicscapturesession.isborderrequired?view=winrt-26100)，黄框仍可能出现。

在完整窗口的 **客户端文字颜色** 中点预设色或 **选色**，也可输入 `#RRGGBB`（如 `#E6EDF3`）后点 **应用**。**恢复默认** 清除自选色并关闭增强。页面分层可调整支持区域的正文，避开代码、链接和按钮。授权打底后，本机 GPU 可给接近灰阶的文字着色，相似颜色的图标也可能变化。打底各区底色都为 100% 时不显示自选色。

<a id="standard-text"></a>
### 普通模式文字着色

在桌面伴侣或窗口右上角的抽屉里，选中已应用的壁纸，展开 **客户端文字颜色**，点 **允许着色**。每个客户端只需单独确认一次。点预设、确定拾色器选色，或输入 `#RRGGBB` 后点 **应用**。看到 **正在着色** 表示窗口已经显示结果。普通模式和浅色增强都支持，无需打底或分层启动。

DeepSeek Harness 默认优先使用内嵌插件的原生文字样式。看到 **已由 DeepSeek 原生文字样式着色** 时，文字随客户端一起滚动。打开 **自动增强文字对比度** 后，已授权的窗口使用本机 GPU 合成。未选色时跟随主题，选色后保留所选色。关闭增强后可回到原生样式。

使用显卡着色时，Windows 会把获准客户端的可见主窗口画面交给本机 GPU。前台窗口滚动时，GPU 随客户端新帧更新文字和背景。壁纸按自己的节奏播放。捕获和合成仍可能有轻微延迟。LumaPane 按局部对比度识别近灰色笔画，可能漏掉细字或影响同色图标。不会读取对话文本、保存或上传画面。**恢复默认** 停止着色并保留授权，**撤销着色授权** 立即停止并取消该客户端的普通模式授权。

**查看图片**　显卡着色会尽量保留预览、头像、缩略图和实心按钮的原色。仅显示壁纸或渐变时不分析客户端画面。小图边缘和接近界面底色的图块仍可能透出壁纸。核对截图原色时，点 **暂停全部**，查看后点 **恢复全部**。这只改变窗口显示，不会改写图片文件。

内置面板操作详见 [Codex](clients/codex/README.md)、[Antigravity](clients/antigravity/README.md)、[Claude Code](clients/claude/README.md) 和 [DeepSeek Harness](clients/deepseek/README.md#中文)。

---

<details>
<summary><strong>客户端内置面板与 Claude Code 原生柔光</strong></summary>

可选安装内置面板。在完整窗口点 **客户端插件 → 接入可用客户端**，或单独安装所需插件，然后重启相应客户端。

| 客户端 | 内置入口 | 说明 |
| --- | --- | --- |
| **Codex** | 本机新对话右侧 **＋ → LumaPane**，或输入 `$` 搜索 `lumapane`，选择 `$lumapane:lumapane` 并发送。 | 全页备用入口为 **客户端插件 → Codex → 打开全页** 或 `.\LumaPane.exe --open-codex-panel`。 |
| **Antigravity** | 桌面 App 侧面板 **＋ → LumaPane** 或左栏 **Plugins → LumaPane**。 | 桌面会话可输入 `/lumapane`。CLI 和 IDE 仅返回文字提示。 |
| **Claude Code** | 点输入框上方的 **LumaPane 壁纸**，或输入 `/lumapane`。 | 旧会话先执行 `/reload-plugins`。兼容别名为 `/open_lumapane`。内置 Code 2.1.335 用文字列表，支持图片的 2.1.337 及更新版本可显示封面。 |
| **DeepSeek Harness** | 侧栏底部，设置上方的 **LumaPane**。 | 首次先运行一次官方 Windows 桌面版，完全退出后在伴侣里安装。通过自带的 `dsh` 命令离线接入。 |

**Claude Code 原生柔光**　在桌面版 Code 标签页点 **原生柔光 · 封面配色 → 从封面取色**。它与窗口背景互斥，将本地封面配色转为抽象玻璃渐变，可分别调节用户消息、Claude 回复和玻璃底色不透明度。确认后会替换当前会话主题，停用后需手动恢复原主题。

</details>

<details>
<summary><strong>页面分层、壁纸打底与隐私</strong></summary>

- **页面分层** 需先保存工作并从托盘彻底退出目标客户端，再在桌面伴侣点 **分层启动** 并确认。匿名调试管道有访问会话的能力。LumaPane 只给新启动的签名客户端主页面添加临时样式和背景元素，传入本机壁纸，不读取聊天、不截屏、不开调试端口。默认 30 帧/秒，可选 15、24、30、45 或 60。默认遮罩 28%、会话区 18%、侧栏 56%、顶栏 38%、输入框 54%、底栏 0%、柔化 3 px。Codex 另有用户气泡 54%、工具面板 56%。
- **壁纸打底** 默认关闭，需按应用单独授权。通过 [Windows.Graphics.Capture](https://learn.microsoft.com/zh-cn/windows/uwp/audio-video-camera/screen-capture) 在本机 GPU 上处理整个客户端窗口，不保存或上传捕获画面。可单独开启 **分区调节** 和 **流畅打底 · 60 帧**。处理敏感内容或共享屏幕前请关闭打底。
- 网页壁纸及其预设可能运行脚本、联网或发声，每次运行需手动确认。应用程序类壁纸不会被执行。
- 完整参数与排障见[中文指南](docs/使用指南.md)和[安全与隐私](SECURITY.md)。

</details>

<details>
<summary><strong>更新、卸载、手动校验、命令行与源码构建</strong></summary>

**更新或卸载前**　先保存工作，退出对应客户端，备份需要保留的配置。卸载前先在完整窗口按需撤销打底和普通模式文字着色的各自授权，再移除可选插件。右键 LumaPane 托盘图标，选择 **退出并释放壁纸**。v0.2.2 标签中的旧脚本有整目录删除风险。已有安装请使用独立的新版 ZIP，或按下文核对 `main` 中的脚本。新版本启动后，在 **客户端插件** 中逐项点 **更新**。

**`main` 的本地脚本**　在审阅过的 `main` 源码根目录运行 `.\install.ps1` 可安装已发布的 ZIP。该脚本不会构建源码。运行 `.\uninstall.ps1` 则卸载已核验的安装。两者均使用默认专用目录，限制如下。

- 全新安装要求本机专用目录尚未建立。已有空文件夹也会被拒绝。升级或卸载要求现有目录是完整、未经改动的发布包，所有文件均须与 `SHA256SUMS` 一致。文件缺失、额外内容、链接或文件被占用均可能阻止操作。请保留原目录，检查提示。
- 卸载默认保留个人设置。只有核验通过的默认安装可使用 `-Purge`。该选项仅清除可识别的 `settings.json` 和 `settings.json.bak`，保留 `.revoked` 权限撤销标记及其他文件。

**核对已发布包的 SHA-256**　在下载目录运行，将结果与对应的 `.sha256` 文件对比。

```powershell
Get-FileHash .\LumaPane-0.2.6-win-x64.zip -Algorithm SHA256
```

**命令行**　在程序目录运行。目标可选 `claude`、`antigravity`、`codex`、`deepseek` 或 `terminal`。

| 命令 | 作用 |
| --- | --- |
| `.\LumaPane.exe` | 打开桌面伴侣 |
| `.\LumaPane.exe --resident` | 仅在系统托盘后台启动 |
| `.\LumaPane.exe --open-codex-panel` | 在 Codex 中打开 LumaPane 全页 |
| `.\LumaPane.exe --app codex` | 打开并选中指定目标 |
| `.\LumaPane.exe --pause` / `--resume` | 暂停或恢复全部背景 |
| `.\LumaPane.exe --clear codex` / `--clear all` | 清除指定或全部背景选择 |
| `.\LumaPane.exe --exit` | 退出并释放所有图层 |

**本地构建和自检 0.2.6**　在 `v0.2.6` 标签的源码根目录使用 Windows PowerShell 5.1。下方 ZIP 是本地打包输出。

```powershell
.\build.ps1 -Test
.\build.ps1 -DesktopTests -UiTests
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.6-win-x64.zip -SourceRoot .
.\tests\Test-Install.ps1
```

可选测试包括 `-EngineTests`、`-LightTests`、`-ClientTests`、`-TerminalTests`、`-BaseTests`（仅在明确授权后运行），以及离线检查 `python -B tools\CheckLayers.py` 和 `python -B tools\CheckPanelRegions.py`。

</details>

## 致谢与字体

- 页面分层设计思路参考了 [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism)（[GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)），LumaPane 独立实现且未复用其代码。
- 内嵌字体 Google Sans © 2025 The Google Sans Project Authors，采用 [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt)（见程序内 **Google Sans 字体许可** 或 `licenses/GoogleSans/OFL.txt`）。
- 本项目为非官方独立工具，不包含 Wallpaper Engine 或创意工坊作品。
