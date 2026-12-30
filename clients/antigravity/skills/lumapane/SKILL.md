---
name: lumapane
description: Opens the LumaPane wallpaper picker when the user runs /lumapane or asks to open LumaPane in Antigravity. 打开 LumaPane 壁纸选择面板。
disable-slash-command: false
---

# Open LumaPane

Call only `open_lumapane` on the LumaPane plugin's `lumapane_picker` MCP server once, with empty arguments `{}`. Antigravity normally registers this tool as `mcp_lumapane_picker_open_lumapane`. The user chooses the wallpaper and settings in the panel.

Never browse the library, inspect the panel, read files, run shell commands, or change any settings. Do not request or report wallpaper names, images, paths, or search terms.

In the user's language, direct them to **+ → LumaPane** in the desktop side panel or **LumaPane** in the left sidebar. A successful tool response alone does not confirm a visible panel. If the tool is unavailable, suggest checking **Plugins → Installed → LumaPane** and reopening the panel. For a text-only connection, explain that the interactive panel is available in the Antigravity desktop app. Do not open a separate Windows picker.
