---
name: lumapane
description: Open the embedded Wallpaper Engine picker in Codex when the user enters $lumapane or explicitly asks to open LumaPane. 打开 Codex 内置壁纸面板。
---

# LumaPane

For `$lumapane:lumapane`, `$lumapane` alone or an explicit request to open the picker, call the `lumapane` MCP server's `open_lumapane({})` once. Let Codex render the panel. Leave all wallpaper choices and changes to the user. For a question about LumaPane, answer without opening anything.

If the tool is unavailable, fails, or the host reports no panel support, give only the following steps in the user's language.

- 在 Codex 的插件列表中确认 LumaPane 已启用。新建对话，输入 `$lumapane` 并选择 `lumapane:lumapane`，然后发送。若会话侧栏提供 LumaPane 入口，也可以直接点击。
- Verify that LumaPane is enabled in Codex's plugin list. Start a new conversation, type `$lumapane`, choose `lumapane:lumapane`, and send. If LumaPane appears in the conversation side panel, you can open it there.

Never launch a separate desktop window, run a shell command, call the private `lumapane_view` tool, read the wallpaper library, or change settings through this skill.
