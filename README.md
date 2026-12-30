# LumaPane

**0.2.2 预览版 · Windows 10 / 11 x64**

[![CI](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml/badge.svg)](https://github.com/SOUGO235/LumaPane/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/SOUGO235/LumaPane?include_prereleases&label=Release)](https://github.com/SOUGO235/LumaPane/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-3159DA.svg)](LICENSE)
![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0f172a)

[English README](README.en.md) · [中文指南](docs/使用指南.md) · [代码签名策略](docs/CODE_SIGNING_POLICY.md) · [安全与隐私](SECURITY.md) · [更新日志](CHANGELOG.md)

<p align="center">
  <img src="assets/screenshots/hero.png" width="100%" alt="LumaPane 概念展示图：三端窗口右上角快捷按钮与深色毛玻璃壁纸抽屉" />
</p>
<p align="center"><sub>概念展示图（非实机隐私截图）· 零 DOM 注入 · 不改动客户端程序与系统桌面壁纸</sub></p>

给 **Codex、Antigravity 和 Claude 桌面版** 装上你本机的 **Wallpaper Engine** 动态壁纸——三端独立选图、实时调透明度，点一下窗口右上角的图标就能换壁纸。

> **环境要求**：Windows 10 / 11 x64 · .NET Framework 4.8（系统自带） · Steam 版 [Wallpaper Engine](https://help.wallpaperengine.io/zh/functionality/cli.html)（先启动并确认壁纸能播放）

## 30 秒快速开始

### 方法 A：一行命令安装（推荐）

打开 PowerShell，粘贴回车即可自动下载、校验 SHA-256、创建开始菜单快捷方式并启动：

```powershell
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | iex
```

想顺便开启**开机自动在托盘启动**：

```powershell
$s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1; & ([scriptblock]::Create($s)) -AutoStart
```

### 方法 B：下载绿色版

1. 打开 [Releases](https://github.com/SOUGO235/LumaPane/releases)，下载 `LumaPane-0.2.2-win-x64.zip`。
2. 完整解压到任意本地文件夹，双击运行 **`LumaPane.exe`**。

> **提示**：官方免费开源代码签名正在按 [SignPath Foundation 策略](docs/CODE_SIGNING_POLICY.md) 接入中。签名生效前若看到 SmartScreen 提示，确认来源和 SHA-256 后点“更多信息 → 仍要运行”。

## 日常使用（就两步）

1. **保持 LumaPane 在后台运行**：关闭主窗口默认最小化到系统托盘；可在 **设置 → 播放与窗口** 或右键托盘图标勾选 **开机自动启动**。
2. **点右上角图标换壁纸**：打开 **Codex、Antigravity 或 Claude 桌面版**，点击窗口右上角的 **LumaPane 图标**，在滑出面板里选图 → 应用（**双击卡片直接应用**）。

**日常使用无需安装任何客户端插件、无需重启客户端、无需输入命令。**

- **深色毛玻璃抽屉**：点击右上角按钮以 150ms 侧滑展开，支持 **跟随系统 / 深色毛玻璃 / 浅色** 一键切换。
- **悬停滚轮调透明度**：鼠标移到右上角图标上直接滚动滚轮，实时调节透明度并弹出百分比气泡，连面板都不用点开。
- **一键静音**：抽屉顶栏喇叭按钮、图标右键菜单、托盘菜单均可随时静音 / 取消静音动态壁纸。
- **老板键与隐私护盾**：默认开启全局 **`Ctrl + Alt + Shift + L`** 一键隐藏/恢复全部壁纸；可选开启 **会议 / 录屏自动隐藏**（仅按进程名识别 OBS、腾讯会议、Zoom、Teams 等，运行期间自动隐藏、退出后恢复）。
- **拖动图标**：按住右上角 LumaPane 图标可左右拖动位置，松手自动记住。
- **右键菜单**：暂停/恢复全部、静音、会议自动隐藏、打开完整窗口、隐藏快捷按钮。
- **单独绑定终端**：在完整窗口选 **终端窗口 → 绑定窗口**，10 秒内切到目标 Windows Terminal 或控制台即可。

## 显示模式一览

| 模式 | 效果 | 使用方式 |
| --- | --- | --- |
| **普通 / 浅色增强** | 开箱即用，无需捕获窗口；默认不透明度 Claude **36%**、其余 **18%** | 选图后直接点 **应用** |
| **壁纸打底** | 保留文字清晰，支持 **主区 / 侧栏 / 顶栏 / 输入区** 独立调节底色 | 在完整窗口开启 **壁纸打底** 并单独授权 |
| **页面分层（实验）** | 仅 **Codex & Antigravity**，把壁纸放进主页面文字下方 | 彻底退出目标客户端，在完整窗口点 **分层启动** |

---

<details>
<summary><strong>进阶：客户端内置面板插件（Codex / Antigravity / Claude Code）与原生柔光</strong></summary>

桌面伴侣已自带右上角快捷按钮。如果你还想把壁纸库嵌进客户端侧栏或终端里，可以在完整窗口点 **客户端插件 → 一键接入三端**（安装后重启对应客户端）：

| 客户端 | 内置入口 | 说明 |
| --- | --- | --- |
| **Codex** | 本地新对话右侧 **＋ → LumaPane**（或输入 `$lumapane`） | 全页入口：`客户端插件 → Codex → 打开全页` 或 `.\LumaPane.exe --open-codex-panel` |
| **Antigravity** | 侧面板 **＋ → LumaPane** / 左栏 **Plugins → LumaPane** | 对话里也可输入 `/lumapane`（CLI/IDE 仅返回文字提示） |
| **Claude Code** | 点输入框上方的 **`LumaPane 壁纸`** 按钮，或输入 `/lumapane` | 旧会话先执行 `/reload-plugins`；兼容别名 `/open_lumapane`；2.1.335 用文字列表，2.1.337+ 支持封面 |

**Claude Code 原生柔光**：在桌面版 Code 标签页点 **原生柔光 · 封面配色 → 从封面取色**（与窗口背景互斥），把本地封面的 20 × 12 色板变成抽象玻璃渐变，可分别调节用户消息、Claude 回复和玻璃底色不透明度。确认后会替换当前会话主题。

</details>

<details>
<summary><strong>进阶：页面分层、壁纸打底与隐私说明</strong></summary>

- **页面分层（实验）**：仅 Codex 和 Antigravity 支持。先保存工作并从托盘彻底退出目标客户端，再在桌面伴侣点 **分层启动** 并确认。通过匿名调试管道向已签名的主页面添加临时样式和 1280 × 720 JPEG 壁纸帧（默认 30 fps，可选 15–60 fps），不读取聊天、不截屏、不开放调试端口。各层默认值：壁纸遮罩 `28%`、会话区 `18%`、侧栏 `56%`、顶栏 `38%`、输入框 `54%`、用户气泡 `54%`（仅 Codex）、工具面板 `56%`（仅 Codex）、壁纸柔化 `3 px`。
- **壁纸打底**：默认关闭，需按应用单独授权。使用 [Windows.Graphics.Capture](https://learn.microsoft.com/zh-cn/windows/uwp/audio-video-camera/screen-capture) 在本机 GPU 上处理客户端像素，不保存或上传任何帧。可开启 **分区调节**（主区 `20%`、侧栏 `56%`、顶栏 `38%`、输入区 `54%`）和 **流畅打底 · 60 帧**。处理敏感内容或共享屏幕前请关闭打底。
- **网页壁纸**：网页项目及其预设可能运行脚本、联网或发声，每次运行需手动确认。应用类壁纸不会被执行。
- 完整参数与排障见 [中文指南](docs/使用指南.md) 与 [安全与隐私](SECURITY.md)。

</details>

<details>
<summary><strong>更新、卸载、手动校验、命令行与源码构建</strong></summary>

**更新**：再次运行一行安装命令即可自动退出旧进程、校验新包并覆盖更新：

```powershell
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/install.ps1 | iex
```

**卸载**：（如曾安装过客户端插件，请先在 LumaPane 的 **客户端插件** 里点卸载）

```powershell
# 卸载程序、快捷方式和开机启动项（保留个人设置）
irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1 | iex

# 连同设置文件一起清除
$s = irm https://raw.githubusercontent.com/SOUGO235/LumaPane/main/uninstall.ps1; & ([scriptblock]::Create($s)) -Purge
```

**手动校验 SHA-256**：

```powershell
Get-FileHash .\LumaPane-0.2.2-win-x64.zip -Algorithm SHA256
```

**常用命令行**（在程序目录运行，目标可选 `claude`、`antigravity`、`codex`、`terminal`）：

| 命令 | 作用 |
| --- | --- |
| `.\LumaPane.exe` | 打开桌面伴侣 |
| `.\LumaPane.exe --resident` | 仅在系统托盘后台启动 |
| `.\LumaPane.exe --open-codex-panel` | 在 Codex 中打开 LumaPane 全页 |
| `.\LumaPane.exe --app codex` | 打开并选中指定目标 |
| `.\LumaPane.exe --pause` / `--resume` | 暂停或恢复全部背景 |
| `.\LumaPane.exe --clear codex` / `--clear all` | 清除指定或全部背景选择 |
| `.\LumaPane.exe --exit` | 退出并释放所有图层 |

**从源码构建与测试**（Windows PowerShell 5.1）：

```powershell
.\build.ps1 -Test
.\build.ps1 -DesktopTests -UiTests
.\tools\Package.ps1
.\tools\Audit-Release.ps1 -PackagePath .\dist\LumaPane-0.2.2-win-x64.zip -SourceRoot .
```

其他可选测试：`-EngineTests`、`-LightTests`、`-ClientTests`、`-TerminalTests`、`-BaseTests`（仅在明确授权后运行），以及离线脚本 `python -B tools\CheckLayers.py`、`python -B tools\CheckPanelRegions.py`。

</details>

## 致谢与字体

- 页面分层设计思路参考了 [XiGuaOhh/codex-prism](https://github.com/XiGuaOhh/codex-prism)（[GPL-3.0](https://github.com/XiGuaOhh/codex-prism/blob/main/LICENSE)），LumaPane 独立实现且未复用其代码。
- 内嵌字体 Google Sans © 2025 The Google Sans Project Authors，采用 [SIL Open Font License 1.1](https://github.com/google/fonts/blob/main/ofl/googlesans/OFL.txt)（见程序内 **Google Sans 字体许可** 或 `licenses/GoogleSans/OFL.txt`）。
- 本项目为非官方独立工具，不包含 Wallpaper Engine 或创意工坊作品。
