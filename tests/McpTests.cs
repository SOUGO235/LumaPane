using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LumaPane.Tests
{
    // Exercise the real framed transport and embedded document with an in-memory
    // application API. No wallpaper, settings, rendering process or UI is opened.
    internal static class McpTests
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
        private static readonly string[] Regions = { "regionSide", "regionTop", "regionBottom" };
        private static readonly string[] Boundaries = { "sidePercent", "topPercent", "bottomPercent" };

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("MCP: " + description);
        }

        private static string Request(int id, string method, object args)
        {
            return Json.Serialize(new { jsonrpc = "2.0", id, method, @params = args }) + "\n";
        }

        private static string Setup(bool codex, bool ui)
        {
            var caps = new Map();
            if (ui) caps["extensions"] = new Map {
                { "io.modelcontextprotocol/ui", new { mimeTypes = new[] { "text/html;profile=mcp-app" } } }
            };
            return Request(1, "initialize", new {
                protocolVersion = "2025-06-18", capabilities = caps,
                clientInfo = new { name = codex ? "codex-mcp-client" : "plain", title = codex ? "Codex" : "Other", version = "1" }
            }) + "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\r\n";
        }

        private static Map[] Replies(MemoryStream output)
        {
            string text = Utf8.GetString(output.ToArray());
            Check(text.EndsWith("\n", StringComparison.Ordinal) && !text.StartsWith("\uFEFF", StringComparison.Ordinal),
                "UTF-8 without BOM, newline terminated");
            return text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => (Map)Json.DeserializeObject(line)).ToArray();
        }
        private static Map Result(Map frame) { return (Map)frame["result"]; }
        private static int Error(Map frame) { return (int)((Map)frame["error"])["code"]; }

        internal static void Run()
        {
            string key = Interactive("codex", null);
            Check(Interactive("antigravity", key) != key, "tokens are process-local");
            Check(Interactive("deepseek", key) != key, "DeepSeek panel nonce scope");
            TextClient("deepseek");
            TextClient("antigravity");
            TextClient("codex");
            // An explicit lack of HTML support overrides even a known bridge.
            TextClient("codex", Setup(true, true).Replace("text/html;profile=mcp-app", "text/plain"));
            TextClient("antigravity", Setup(false, true).Replace("\"text/html;profile=mcp-app\"", ""));
            Opacity();
            Lighting();
            Playback("codex");
            Playback("antigravity");
            Playback("deepseek");
            BaseMode();
            BaseRegions("codex");
            BaseRegions("antigravity");
            BaseRegions("deepseek");
            Surface("codex");
            Surface("antigravity");
            AppearanceEdits("codex");
            AppearanceEdits("antigravity");
            foreach (string unsupported in new[] { "claude", "terminal" })
            {
                using (var input = new MemoryStream(Utf8.GetBytes(Setup(false, true))))
                using (var output = new MemoryStream())
                    Check(McpServer.Serve(unsupported, input, output, null) == 2 && output.Length == 0,
                        "unsupported desktop hosts cannot initialize this MCP server");
            }
            Modern("codex");
            Modern("antigravity");
            Framing();
        }

        private static void PanelFont(Map page, string html)
        {
            var assembly = typeof(McpServer).Assembly;
            var match = Regex.Match(html, @"data:font/woff2;base64,([a-zA-Z0-9+/=]+)");
            Check(match.Success && html.Contains("font-weight:400 700") &&
                html.Contains("\"Google Sans\",\"Noto Sans SC\",\"Microsoft YaHei UI\"") &&
                html.Contains(".title,#chosen {font-family:\"Noto Sans SC\""), "offline fonts and title fallback order");
            using (var font = assembly.GetManifestResourceStream("LumaPane.GoogleSans.woff2"))
            using (var original = new MemoryStream())
            {
                Check(font != null, "embedded font");
                font.CopyTo(original);
                byte[] bytes = Convert.FromBase64String(match.Groups[1].Value);
                Check(bytes.Length > 48 && Encoding.ASCII.GetString(bytes, 0, 4) == "wOF2" &&
                    bytes.SequenceEqual(original.ToArray()), "the complete original WOFF2 is in the panel");
            }
            using (var file = assembly.GetManifestResourceStream("LumaPane.GoogleSans.OFL.txt"))
            using (var reader = new StreamReader(file, Utf8, true))
            {
                var license = reader.ReadToEnd();
                Check(license.Contains("Copyright") && license.Contains("Google Sans Project Authors") &&
                    license.Contains("SIL OPEN FONT LICENSE Version 1.1") &&
                    html.Contains(System.Net.WebUtility.HtmlEncode(license) + "</pre>"), "complete escaped font notice");
            }
            var ui = (Map)((Map)page["_meta"])["ui"];
            var csp = (Map)ui["csp"];
            Check(((object[])csp["connectDomains"]).Length == 0 && ((object[])csp["resourceDomains"]).Length == 0 &&
                html.Contains("default-src 'none'") && html.Contains("font-src data:") &&
                html.Contains("img-src data:"), "embedded resources need no remote domains");
        }

        private static void PublicTool(Map descriptor)
        {
            var schema = (Map)descriptor["inputSchema"];
            Check((string)descriptor["name"] == "open_lumapane" &&
                (bool)((Map)descriptor["annotations"])["readOnlyHint"] &&
                !(bool)schema["additionalProperties"] && ((Map)schema["properties"]).Count == 0,
                "the public entrypoint has no side effects and accepts only empty arguments");
        }

        private static void PanelTools(object[] tools)
        {
            Check(tools.Length == 2, "embedded panel tool count");
            PublicTool((Map)tools[0]);
            var meta = (Map)((Map)tools[0])["_meta"];
            Check((string)((Map)meta["ui"])["resourceUri"] == McpServer.Uri &&
                (string)meta["openai/outputTemplate"] == McpServer.Uri, "resource linked from public tool");
            foreach (var provider in new[] { "openai/ui", "com.google.antigravity/ui" })
            {
                var entries = (object[])((Map)meta[provider])["entrypoints"];
                var surfaces = entries.Cast<Map>().Select(entry => (string)entry["type"]).ToArray();
                Check(surfaces.Contains("global") && surfaces.Contains(provider == "openai/ui" ? "thread" : "aux_pane"),
                    "global and secondary entrypoints");
            }
            var helper = (Map)((Map)tools[1])["_meta"];
            var visibility = (object[])((Map)helper["ui"])["visibility"];
            Check((string)((Map)tools[1])["name"] == "lumapane_view" && visibility.Length == 1 &&
                (string)visibility[0] == "app", "app-only tool");
        }

        private static void TextGuidance(string host, Map result)
        {
            var blocks = (object[])result["content"];
            string label = host == "codex" ? "Codex" : host == "deepseek" ? "DeepSeek Harness" : "Antigravity";
            string text = String.Join(" ", blocks.Cast<Map>().Select(b => (string)b["text"]));
            Check(!(bool)result["isError"] && text.Contains("LumaPane") && text.Contains(label) &&
                !result.ContainsKey("structuredContent") &&
                (!result.ContainsKey("_meta") || !((Map)result["_meta"]).ContainsKey("lumapane")),
                "text-only clients receive host-specific entrypoint guidance without private data");
        }

        private static string Interactive(string host, string previousToken)
        {
            using (var output = new MemoryStream())
            {
                string nonce = "";
                var calls = new List<Map>();
                using (var input = new Script(step =>
                {
                    if (step == 0) return Setup(host == "codex", host != "codex") +
                        Request(2, "tools/list", new { }) +
                        Request(3, "resources/list", new { }) +
                        Request(4, "resources/read", new { uri = McpServer.Uri }) +
                        Request(5, "tools/call", new { name = "open_lumapane", arguments = new { } });
                    if (step != 1) return null;
                    var answers = Replies(output);
                    Check(answers.Length == 5 && calls.Count == 0, "no side effects when opening a panel");
                    Check((string)Result(answers[0])["protocolVersion"] == "2025-06-18", "negotiated version");
                    var tools = (object[])Result(answers[1])["tools"];
                    PanelTools(tools);
                    var fields = (Map)((Map)((Map)tools[1])["inputSchema"])["properties"];
                    var range = (Map)fields["strength"];
                    Check(((object[])((Map)fields["action"])["enum"]).Contains("opacity") &&
                        (string)range["type"] == "integer" && (int)range["minimum"] == 0 &&
                        (int)range["maximum"] == 85, "app-only opacity schema");
                    Check(((object[])((Map)fields["action"])["enum"]).Contains("lighting") &&
                        (string)((Map)fields["lightBoost"])["type"] == "boolean", "app-only lighting schema");
                    var playback = (object[])((Map)fields["action"])["enum"];
                    var volume = (Map)fields["volume"];
                    var resolution = (Map)fields["resolution"];
                    Check(playback.Contains("audio") && playback.Contains("quality") &&
                        (string)volume["type"] == "integer" && (int)volume["minimum"] == 0 &&
                        (int)volume["maximum"] == 100 && (string)((Map)fields["muted"])["type"] == "boolean" &&
                        (string)resolution["type"] == "integer" &&
                        ((object[])resolution["enum"]).Cast<int>().SequenceEqual(new[] { 1280, 1920, 2560, 3840 }) &&
                        !fields.ContainsKey("audioStatus") && !fields.ContainsKey("playbackSupported"),
                        "app-only playback schema, read-only status");
                    var panelRange = (Map)fields["panelOpacity"];
                    Check(((object[])((Map)fields["action"])["enum"]).Contains("base") &&
                        (string)((Map)fields["baseMode"])["type"] == "boolean" &&
                        (string)((Map)fields["darkBase"])["type"] == "boolean" &&
                        (string)panelRange["type"] == "integer" && (int)panelRange["minimum"] == 0 &&
                        (int)panelRange["maximum"] == 100 && !fields.ContainsKey("baseAllowed") && !fields.ContainsKey("baseRegions"),
                        "desktop base settings never expose an authorization field");
                    Check(((object[])((Map)fields["action"])["enum"]).Contains("surface") &&
                        !fields.ContainsKey("pageLayer") && !fields.ContainsKey("pagePending") &&
                        !fields.ContainsKey("baseHidden") && !Boundaries.Any(fields.ContainsKey),
                        "state and geometry cannot be submitted as top-level arguments");
                    var names = ((object[])((Map)fields["field"])["enum"]).Cast<string>();
                    Check(playback.Contains("appearance") && !fields.ContainsKey("appearance") &&
                        ((object[])((Map)fields["appearanceMode"])["enum"]).SequenceEqual(new[] { "overlay", "base", "surface" }) &&
                        names.Contains("textColor") && names.Contains("inputWidth") && names.Contains("footer") &&
                        names.Contains("leftFade") && names.Contains("bottomFade") && names.Contains("readingPreset") &&
                        names.Contains("protectText") && !names.Contains("borderless") &&
                        !names.Contains("baseAllowed") && !names.Contains("pageLayer") &&
                        ((object[])((Map)fields["value"])["anyOf"]).Length == 3, "private single-field appearance schema");
                    foreach (string key in Regions)
                    {
                        var field = (Map)fields[key];
                        Check((string)field["type"] == "integer" && (int)field["minimum"] == 0 &&
                            (int)field["maximum"] == 100, "region opacity schema " + key);
                    }
                    var fps = (Map)fields["fps"];
                    Check((string)fps["type"] == "integer" &&
                        ((object[])fps["enum"]).Cast<int>().SequenceEqual(new[] { 15, 24, 30, 45, 60 }),
                        "app-only frame cap choices");
                    Check(fields.ContainsKey("toolsOpacity") == (host == "codex"), "Codex-only tools schema");
                    if (host == "codex")
                    {
                        var toolsRange = (Map)fields["toolsOpacity"];
                        Check((string)toolsRange["type"] == "integer" && (int)toolsRange["minimum"] == 0 &&
                            (int)toolsRange["maximum"] == 100, "tools opacity schema");
                    }
                    foreach (string key in new[] { "shade", "area", "sidebar", "bubble", "blur", "composer", "topbar" })
                    {
                        var field = (Map)fields[key];
                        Check((string)field["type"] == "integer" && (int)field["minimum"] == 0 &&
                            (int)field["maximum"] == (key == "blur" ? 16 : 100), "whole-number layer settings");
                    }
                    Check(((object[])Result(answers[2])["resources"]).Length == 1, "one panel resource");
                    var page = (Map)((object[])Result(answers[3])["contents"])[0];
                    var html = (string)page["text"];
                    Check((string)page["mimeType"] == "text/html;profile=mcp-app" &&
                        html.Contains(host) && !html.Contains("__LUMAPANE_"), "rendered host, icon and token");
                    PanelFont(page, html);
                    if (host == "codex")
                    {
                        var ui = (Map)((Map)page["_meta"])["openai/ui"];
                        var modes = (object[])ui["availableDisplayModes"];
                        Check((string)ui["preferredDisplayMode"] == "fullscreen" &&
                            modes.Contains("inline") && modes.Contains("fullscreen"),
                            "prefer the expanded Codex tab and allow inline clients");
                        Check(Program.CodexPanelLink == "codex://plugins/lumapane@lumapane-local/app/open_lumapane",
                            "fixed global Codex plugin link");
                    }
                    Check(html.Contains("壁纸不透明度") && html.Contains("min=\"0\" max=\"85\" step=\"1\"") &&
                        html.Contains("轻柔 10%") && html.Contains("标准 18%") &&
                        html.Contains("醒目 36%") && html.Contains("浓郁 52%"), "opacity slider and four presets");
                    Check(html.Contains("浅色增强") && html.Contains("白底模拟预览") && html.Contains("GPU") &&
                        html.Contains("普通叠加"), "lighting switch and preview limits");
                    Check(html.Contains("壁纸打底") && html.Contains("界面底色不透明度") &&
                        html.Contains("0% 纯壁纸") && html.Contains("100% 原界面") && html.Contains("深色客户端") &&
                        html.Contains("先在桌面版允许该客户端") && html.Contains("捕获边框") &&
                        html.Contains("不保存或上传窗口画面"), "desktop-only base mode and local consent notice");
                    string label = host == "codex" ? "Codex" : host == "deepseek" ? "DeepSeek Harness" : "Antigravity";
                    Check(html.Contains(label + " 真分层") && html.Contains("桌面版 " + label + " 页选择「分层启动」") &&
                        html.Contains("壁纸遮罩") && html.Contains("会话区底色") && html.Contains("侧栏底色") &&
                        html.Contains("用户气泡") && html.Contains("输入框底色") && html.Contains("顶部栏底色") &&
                        (host != "codex" || html.Contains("工具面板底色")) &&
                        html.Contains("壁纸柔化"), "host label and separate layer sliders");
                    Check(html.Contains("正在等待页面分层") && html.Contains("改用兼容模式") &&
                        html.Contains("所有分区都已遮住壁纸"), "waiting and fully opaque backgrounds have recovery guidance");
                    Check(Regions.All(key => html.Contains("id=\"" + key + "\"")), "three optional desktop region controls");
                    nonce = Regex.Match(html, @"\b[0-9a-f]{64}\b").Value;
                    Check(nonce.Length == 64 && !Json.Serialize(answers[1]).Contains(nonce) &&
                        !Json.Serialize(answers[4]).Contains(nonce), "nonce only in panel");
                    return Request(6, "tools/call", new { name = "lumapane_view", arguments = new { action = "clear" } }) +
                        Request(7, "tools/call", new { name = "lumapane_view", arguments = new {
                            action = "apply", nonce = previousToken ?? new string('0', 64) } }) +
                        Request(8, "tools/call", new { name = "lumapane_view", arguments = new {
                            nonce, action = "clear", target = host == "codex" ? "antigravity" : "codex" } }) +
                        Request(9, "tools/call", new { name = "lumapane_view", arguments = new {
                            nonce, action = "library", target = host, query = "夜色 🌙", page = 0, count = 6 } }) +
                        Request(10, "tools/call", new { name = "lumapane_view", arguments = new {
                            nonce, action = "status", target = "terminal" } }) +
                        Request(11, "resources/read", new { uri = "file:///not-a-panel" });
                }))
                {
                    int exit = McpServer.Serve(host, input, output, (app, req) =>
                    {
                        calls.Add(req);
                        if (calls.Count == 2) throw new IOException("EXCEPTION_MARKER");
                        return new Map { { "ok", true }, { "message", "PRIVATE_MARKER" },
                            { "items", new[] { new { title = "夜色 🌙", png = new string('a', 100000) } } } };
                    });
                    var replies = Replies(output);
                    Check(exit == 0 && replies.Length == 11, "all panel requests handled");
                    Check((bool)Result(replies[5])["isError"] && (bool)Result(replies[6])["isError"] &&
                          Error(replies[7]) == -32602, "missing, wrong or cross-target credentials");
                    Check(calls.Count == 2 && calls.All(r => !r.ContainsKey("nonce")) &&
                          (string)calls[0]["query"] == "夜色 🌙" && (int)calls[0]["count"] == 6 &&
                          (string)calls[1]["target"] == "terminal", "only authorized calls dispatched");
                    var data = Result(replies[8]);
                    Check(Object.Equals(((Map)((Map)data["_meta"])["lumapane"])["lightBoost"], false),
                        "lighting defaults off for earlier profiles");
                    var profile = (Map)((Map)data["_meta"])["lumapane"];
                    Check(!(bool)profile["baseAllowed"] && !(bool)profile["baseMode"] && !(bool)profile["baseRegions"] &&
                        !(bool)profile["darkBase"] && (int)profile["panelOpacity"] == 20,
                        "earlier profiles cannot enable base mode implicitly");
                    Check(!(bool)data["isError"] && !data.ContainsKey("structuredContent") &&
                        !Json.Serialize(data["content"]).Contains("PRIVATE_MARKER") &&
                        Json.Serialize(((Map)data["_meta"])["lumapane"]).Contains("PRIVATE_MARKER") &&
                        !Json.Serialize(data).Contains(nonce), "private data confined to app metadata");
                    Check((bool)Result(replies[9])["isError"] && !Json.Serialize(replies[9]).Contains("EXCEPTION_MARKER"),
                        "redacted errors");
                    Check(Error(replies[10]) == -32002, "no file reader");
                }
                return nonce;
            }
        }

        private static void Opacity()
        {
            string project = new string('b', 64);
            var calls = new List<Map>();
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(false, true) + Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string token = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                int seq = 2;
                Func<object, string> call = arguments => Request(++seq, "tools/call",
                    new { name = "lumapane_view", arguments });
                string wire = "";
                foreach (var amount in new object[] { 0, 85, -1, 86, 2.5, "18", true, null })
                    wire += call(new { nonce = token, action = "opacity", target = "antigravity", id = project, strength = amount });
                return wire +
                    call(new { nonce = token, action = "opacity", target = "terminal", id = project }) +
                    call(new { nonce = token, action = "opacity", target = "terminal", id = "unknown", strength = 18 }) +
                    call(new { nonce = token, action = "opacity", target = "terminal", id = project, strength = 18, still = true }) +
                    call(new { nonce = token, action = "opacity", id = project, strength = 18 }) +
                    call(new { nonce = token, action = "opacity", target = "terminal", id = project, strength = 18 });
            }))
            {
                McpServer.Serve("antigravity", input, output, (host, request) =>
                {
                    calls.Add(request);
                    return new Map { { "ok", true }, { "strength", request["strength"] } };
                });
                var replies = Replies(output);
                Check(replies.Length == 15 && replies.Skip(4).Take(10).All(r => Error(r) == -32602),
                    "reject invalid opacity values, missing bindings and playback flags");
                Check(calls.Count == 3 && calls.All(c => c.Count == 4 && (string)c["action"] == "opacity" &&
                    (string)c["id"] == project && !c.ContainsKey("nonce")) &&
                    calls.Select(c => (int)c["strength"]).SequenceEqual(new[] { 0, 85, 18 }) &&
                    (string)calls[2]["target"] == "terminal", "opacity never promotes to an apply or pause");
            }
        }

        private static void Lighting()
        {
            string id = new string('4', 64), target = "codex";
            var calls = new List<Map>();
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(true, false) + Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                int seq = 2;
                Func<object, string> call = arguments => Request(++seq, "tools/call",
                    new { name = "lumapane_view", arguments });
                return call(new { nonce, action = "apply", target, id, strength = 52 }) +
                    call(new { nonce, action = "apply", target, id, strength = 52, lightBoost = true }) +
                    call(new { nonce, action = "lighting", target, id, lightBoost = false }) +
                    call(new { nonce, action = "lighting", target = "terminal", id, lightBoost = true }) +
                    call(new { nonce, action = "lighting", target, id }) +
                    call(new { nonce, action = "lighting", id, lightBoost = true }) +
                    call(new { nonce, action = "lighting", target, lightBoost = false }) +
                    call(new { nonce, action = "lighting", target, id, lightBoost = "true" }) +
                    call(new { nonce, action = "lighting", target, id, lightBoost = 1 }) +
                    call(new { nonce, action = "lighting", target, id, strength = 0 }) +
                    call(new { nonce, action = "lighting", target, id, lightBoost = true, strength = 20 }) +
                    call(new { nonce, action = "opacity", target, id, strength = 52, lightBoost = true }) +
                    call(new { nonce, action = "apply", target, id, lightBoost = 0 });
            }))
            {
                McpServer.Serve(target, input, output, (host, request) =>
                {
                    calls.Add(request);
                    return new Map { { "ok", true }, { "lightBoost", request.ContainsKey("lightBoost") &&
                        (bool)request["lightBoost"] } };
                });
                var replies = Replies(output);
                Check(replies.Length == 15 && replies.Skip(6).All(r => Error(r) == -32602),
                    "lighting rejects invalid flags, missing targets, missing projects and combined live writes");
                Check(calls.Count == 4 && !calls[0].ContainsKey("lightBoost") && (bool)calls[1]["lightBoost"] &&
                    calls.Skip(2).All(c => c.Count == 4 && (string)c["action"] == "lighting" &&
                        !c.ContainsKey("strength") && !c.ContainsKey("nonce")) &&
                    !(bool)calls[2]["lightBoost"] && (bool)calls[3]["lightBoost"] &&
                    (string)calls[3]["target"] == "terminal", "independent on and off updates");
                Check(replies.Skip(2).Take(4).Select(r => (bool)((Map)((Map)Result(r)["_meta"])["lumapane"])["lightBoost"])
                    .SequenceEqual(new[] { false, true, false, true }), "booleans retained in private replies");
            }
        }

        private static void Playback(string host)
        {
            int seq = 2;
            var calls = new List<Map>();
            var expected = new List<Map>();
            string id = new string('a', 64);
            foreach (string target in new[] { host, "terminal" })
            {
                expected.Add(new Map { { "action", "audio" }, { "target", target }, { "volume", 0 } });
                expected.Add(new Map { { "action", "audio" }, { "target", target }, { "volume", 100 } });
                foreach (bool muted in new[] { true, false })
                    expected.Add(new Map { { "action", "audio" }, { "target", target }, { "muted", muted } });
                foreach (int width in new[] { 1280, 1920, 2560, 3840 })
                    expected.Add(new Map { { "action", "quality" }, { "target", target }, { "resolution", width } });
            }
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(host == "codex", host != "codex") +
                    Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                var wire = new StringBuilder();
                Action<object> send = arguments => wire.Append(Request(++seq, "tools/call",
                    new { name = "lumapane_view", arguments }));
                send(new { action = "audio", target = host, muted = true });
                send(new { nonce = new string('x', 64), action = "quality", target = host, resolution = 1920 });
                foreach (var valid in expected) send(new Map(valid) { { "nonce", nonce } });
                send(new { nonce, action = "audio", target = host, volume = 42 }); // Older resident.
                wire.Append(Request(++seq, "tools/call", new { name = "open_lumapane",
                    arguments = new { nonce, action = "audio", target = host, muted = false } }));
                send(new { nonce, action = "audio", volume = 0 });
                send(new { nonce, action = "quality", resolution = 1280 });
                send(new { nonce, action = "audio", target = host });
                send(new { nonce, action = "quality", target = host });
                send(new { nonce, action = "audio", target = host, volume = 0, muted = false });
                send(new { nonce, action = "audio", target = host, id, muted = true });
                send(new { nonce, action = "audio", target = host, muted = 1 });
                send(new { nonce, action = "audio", target = host, volume = 101 });
                send(new { nonce, action = "audio", target = host, volume = 20.1 });
                send(new { nonce, action = "quality", target = host, id, resolution = 1920 });
                send(new { nonce, action = "quality", target = host, resolution = "1280" });
                send(new { nonce, action = "quality", target = host, resolution = 720 });
                send(new { nonce, action = "quality", target = host, resolution = 2560, fps = 30 });
                send(new { nonce, action = "quality", target = "claude", resolution = 1920 });
                send(new { nonce, action = "audio", target = "claude", muted = false });
                send(new { nonce, action = "apply", target = "terminal", id, volume = 0 });
                send(new { nonce, action = "clear", target = host, muted = false });
                send(new { nonce, action = "library", target = host, resolution = 1280 });
                send(new { nonce, action = "status", target = host, playbackSupported = true });
                send(new { nonce, action = "status", target = host, audioStatus = "invalid" });
                send(new { nonce, action = "status", target = host, autoBalance = false });
                send(new { nonce, action = "status", target = host, qualityStatus = "invalid" });
                send(new { nonce, action = "quality", target = host, resolution = 3840, autoBalance = false });
                send(new { nonce, action = "quality", target = host, resolution = 3840, qualityStatus = "invalid" });
                return wire.ToString();
            }))
            {
                McpServer.Serve(host, input, output, (app, request) =>
                {
                    calls.Add(request);
                    if (calls.Count > expected.Count) return PluginApi.Failure("无效的插件指令。");
                    // A desktop reply enables page layering mid-sequence. Playback must work in either mode.
                    return new Map { { "ok", true }, { "playbackSupported", true }, { "volume", 37 }, { "muted", false },
                        { "resolution", 2560 }, { "audioStatus", "PRIVATE_AUDIO_STATUS" }, { "pageLayer", true },
                        { "autoBalance", true }, { "qualityStatus", "PRIVATE_QUALITY_STATUS" },
                        { "enabled", true }, { "active", id } };
                });
                var frames = Replies(output);
                Check(frames.Length == seq && calls.Count == expected.Count + 1 &&
                    frames.Skip(expected.Count + 5).All(frame => Error(frame) == -32602),
                    "malformed or mixed playback requests must never reach the resident");
                foreach (Map frame in frames.Skip(2).Take(2))
                    Check((bool)Result(frame)["isError"] && !Result(frame).ContainsKey("_meta"),
                        "playback requires the current private nonce");
                for (int i = 0; i < expected.Count; ++i)
                {
                    Check(calls[i].Count == 3 && expected[i].All(pair => Object.Equals(calls[i][pair.Key], pair.Value)),
                        "forward exactly one playback setting with its target " + i);
                    var result = Result(frames[4 + i]);
                    var data = (Map)((Map)result["_meta"])["lumapane"];
                    string content = Json.Serialize(result["content"]);
                    Check(!(bool)result["isError"] && (bool)data["playbackSupported"] &&
                        (int)data["volume"] == 37 && !(bool)data["muted"] && (int)data["resolution"] == 2560 &&
                        (bool)data["autoBalance"] && (string)data["qualityStatus"] == "PRIVATE_QUALITY_STATUS" &&
                        !content.Contains("autoBalance") && !content.Contains("PRIVATE_QUALITY_STATUS") &&
                        (string)data["audioStatus"] == "PRIVATE_AUDIO_STATUS" && !result.ContainsKey("structuredContent") &&
                        !content.Contains("37") && !content.Contains("2560") && !content.Contains("PRIVATE_AUDIO_STATUS"),
                        "playback state stays in private panel metadata");
                }
                var legacy = Result(frames[4 + expected.Count]);
                Check((bool)legacy["isError"] && (int)calls.Last()["volume"] == 42 &&
                    ((string)((Map)((Map)legacy["_meta"])["lumapane"])["message"]).Contains("更新并重启") &&
                    !Json.Serialize(legacy["content"]).Contains("更新并重启"), "single attempt and private upgrade guidance");
            }
        }

        private static void BaseMode()
        {
            string id = new string('a', 64), target = "antigravity";
            var calls = new List<Map>();
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(false, true) + Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                int seq = 2;
                Func<object, string> call = arguments => Request(++seq, "tools/call",
                    new { name = "lumapane_view", arguments });
                var valid = new Map { { "nonce", nonce }, { "action", "base" }, { "target", target }, { "id", id },
                    { "baseMode", true }, { "panelOpacity", 45 }, { "darkBase", false } };
                Func<string, object, string> invalid = (field, value) =>
                {
                    var request = new Map(valid);
                    if (value == null) request.Remove(field); else request[field] = value;
                    return call(request);
                };
                return call(valid) +
                    call(new { nonce, action = "base", target, id, baseMode = true, panelOpacity = 0, darkBase = true }) +
                    call(new { nonce, action = "base", target, id, baseMode = false, panelOpacity = 100, darkBase = false }) +
                    call(new { nonce, action = "apply", target, id, baseMode = true, panelOpacity = 20, darkBase = true }) +
                    call(new { nonce, action = "apply", target = "terminal", id, strength = 36 }) +
                    invalid("target", "terminal") + invalid("target", null) + invalid("id", null) + invalid("id", "bad") +
                    invalid("panelOpacity", null) + invalid("panelOpacity", -1) + invalid("panelOpacity", 101) +
                    invalid("panelOpacity", 20.5) + invalid("panelOpacity", "20") +
                    invalid("baseMode", null) + invalid("baseMode", 1) + invalid("darkBase", null) +
                    invalid("darkBase", "false") + invalid("strength", 52) + invalid("lightBoost", true) +
                    invalid("baseAllowed", true) + invalid("other", 0) + invalid("action", "status") +
                    invalid("baseRegions", true) +
                    call(new { nonce, action = "apply", target, id, baseRegions = false }) +
                    call(new { nonce, action = "status", target, baseRegions = true }) +
                    call(new { nonce, action = "apply", target, id, baseMode = true }) +
                    call(new { nonce, action = "apply", target, id, baseAllowed = true }) +
                    call(new { nonce, action = "apply", target = "terminal", id, baseMode = false, panelOpacity = 20, darkBase = false });
            }))
            {
                McpServer.Serve(target, input, output, (host, request) =>
                {
                    calls.Add(request);
                    // Even a stale service cannot report a terminal as eligible.
                    var data = new Map(request) { { "ok", true }, { "baseAllowed", true }, { "baseRegions", true } };
                    if ((string)request["target"] == "terminal") data["baseMode"] = true;
                    return data;
                });
                var r = Replies(output);
                Check(r.Length == 31 && r.Skip(7).All(frame => Error(frame) == -32602),
                    "reject invalid groups, extra fields, terminal base requests and attempts to grant permission");
                Check(calls.Count == 5 && calls.Take(3).All(c => c.Count == 6 && (string)c["action"] == "base" &&
                    !c.ContainsKey("nonce") && !c.ContainsKey("baseAllowed")) &&
                    calls.Take(4).Select(c => (int)c["panelOpacity"]).SequenceEqual(new[] { 45, 0, 100, 20 }) &&
                    (bool)calls[1]["darkBase"] && !(bool)calls[2]["baseMode"] &&
                    !calls[4].ContainsKey("baseMode"), "base settings travel together on desktop targets only");
                var desktop = (Map)((Map)Result(r[2])["_meta"])["lumapane"];
                var terminal = (Map)((Map)Result(r[6])["_meta"])["lumapane"];
                Check((bool)desktop["baseAllowed"] && (bool)desktop["baseMode"] && (bool)desktop["baseRegions"] &&
                    !Regions.Any(desktop.ContainsKey) &&
                    !(bool)terminal["baseAllowed"] && !(bool)terminal["baseMode"] && !(bool)terminal["baseRegions"],
                    "legacy split mode reports the main area without inventing missing percentages");
            }
        }

        private static void BaseRegions(string host)
        {
            string id = new string('c', 64);
            var full = new Map { { "ok", true }, { "baseAllowed", true }, { "baseMode", true },
                { "baseRegions", true }, { "panelOpacity", 100 }, { "regionSide", 0 }, { "regionTop", 100 },
                { "regionBottom", 43 }, { "sidePercent", 24 }, { "topPercent", 8 }, { "bottomPercent", 18 } };
            // First two calls are live adjustment and apply. All later replies
            // simulate old, partially upgraded or no-longer-authorized helpers.
            var service = new List<Map> { full, full, new Map { { "ok", false }, { "message", "无效的插件指令。" } },
                full, full }; // Replayed data for a terminal and an unspecified target.
            foreach (string key in new[] { "baseAllowed", "baseRegions", "ok" })
            {
                var denied = new Map(full);
                denied[key] = false;
                service.Add(denied);
            }
            service.Add(new Map(full) { { "pageLayer", true } });
            service.Add(new Map(full) { { "pagePending", true } });
            foreach (string key in Regions)
            {
                var old = new Map(full);
                old.Remove(key);
                service.Add(old);
                foreach (object bad in new object[] { "25", -1, 101, 1.5, null, true })
                {
                    var corrupt = new Map(full);
                    corrupt[key] = bad;
                    service.Add(corrupt);
                }
            }
            int seq = 2;
            var calls = new List<Map>();
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(host == "codex", host != "codex") +
                    Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                var wire = new StringBuilder();
                Action<object> send = arguments => wire.Append(Request(++seq, "tools/call",
                    new { name = "lumapane_view", arguments }));
                var valid = new Map { { "nonce", nonce }, { "action", "base" }, { "target", host }, { "id", id },
                    { "baseMode", true }, { "panelOpacity", 100 }, { "darkBase", false },
                    { "regionSide", 0 }, { "regionTop", 100 }, { "regionBottom", 43 } };
                var apply = new Map(valid) { { "strength", 18 }, { "fit", "contain" }, { "still", false } };
                apply["action"] = "apply";
                send(valid);
                send(apply);
                send(apply); // Old helper rejects this request. Never retry it with fields omitted.
                send(new { nonce, action = "status", target = "terminal" });
                send(new { nonce, action = "status" });
                for (int i = 5; i < service.Count; ++i) send(new { nonce, action = "status", target = host });
                foreach (var source in new[] { valid, apply })
                {
                    foreach (string key in Regions.Concat(new[] { "baseMode", "panelOpacity", "darkBase", "target", "id" }))
                    {
                        var missing = new Map(source);
                        missing.Remove(key);
                        send(missing);
                    }
                    foreach (string key in Regions)
                        foreach (object bad in new object[] { -1, 101, "25", 2.5, true, null })
                        {
                            var wrong = new Map(source);
                            wrong[key] = bad;
                            send(wrong);
                        }
                    foreach (string key in Boundaries.Concat(new[] { "baseRegions", "baseAllowed", "baseHidden", "pagePending" }))
                        send(new Map(source) { { key, 1 } });
                    foreach (var change in new Map { { "target", "terminal" }, { "baseMode", false }, { "id", "bad" },
                        { "action", "status" }, { "darkBase", 0 }, { "panelOpacity", 101 } })
                    {
                        var wrong = new Map(source);
                        wrong[change.Key] = change.Value;
                        send(wrong);
                    }
                }
                return wire.ToString();
            }))
            {
                McpServer.Serve(host, input, output, (app, request) =>
                {
                    calls.Add(request);
                    return new Map(service[calls.Count - 1]);
                });
                var frames = Replies(output);
                Check(frames.Length == seq && calls.Count == service.Count &&
                    frames.Skip(2 + service.Count).All(r => Error(r) == -32602),
                    "partial, non-integer, disabled and cross-target region edits never reach the service");
                Check((string)calls[0]["action"] == "base" && calls[0].Count == 9 &&
                    (string)calls[1]["action"] == "apply" && (string)calls[1]["fit"] == "contain" &&
                    calls.Take(3).All(c => Regions.All(key => Object.Equals(c[key], full[key])) && !c.ContainsKey("nonce")),
                    "independent region values retained on base and apply");
                for (int i = 0; i < service.Count; ++i)
                {
                    var result = Result(frames[2 + i]);
                    var data = (Map)((Map)result["_meta"])["lumapane"];
                    Check(!Boundaries.Any(data.ContainsKey) && (i < 2 ?
                        Regions.All(key => Object.Equals(data[key], full[key])) : !Regions.Any(data.ContainsKey)),
                        "only complete authorized groups reach the current desktop view " + i);
                    string content = Json.Serialize(result["content"]);
                    Check(!result.ContainsKey("structuredContent") && !Regions.Any(content.Contains) &&
                        !content.Contains("43") && !content.Contains("更新并重启"),
                        "region settings and compatibility errors stay outside model-visible text");
                    if (i == 2) Check((bool)result["isError"] && ((string)data["message"]).Contains("更新并重启"),
                        "legacy helper receives a single apply and reports private upgrade guidance");
                }
            }
        }

        private static void Surface(string target)
        {
            bool codex = target == "codex";
            string other = target == "codex" ? "antigravity" : "codex";
            string id = new string('1', 64), next = new string('2', 64);
            int seq = 2, status = 0, rateStart = 0, controls = 0, toolsStart = 0, unsupported = 0, disabled = 0, stopped = 0;
            int saved = 0;
            int[] rates = { 15, 24, 30, 45, 60 };
            var rejected = new HashSet<int>();
            var calls = new List<Map>();
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(target == "codex", target == "antigravity") +
                    Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                string nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                var wire = new StringBuilder();
                Action<object, bool> call = (arguments, allow) =>
                {
                    ++seq;
                    if (!allow) rejected.Add(seq);
                    wire.Append(Request(seq, "tools/call", new { name = "lumapane_view", arguments }));
                };
                var mode = new { nonce, action = "status", target };
                var valid = new Map { { "nonce", nonce }, { "action", "surface" }, { "target", target }, { "id", id },
                    { "shade", 0 }, { "area", 100 }, { "sidebar", 56 }, { "bubble", 54 }, { "blur", 16 } };
                Action<string, object> reject = (key, value) =>
                {
                    var bad = new Map(valid);
                    if (value == null) bad.Remove(key); else bad[key] = value;
                    call(bad, false);
                };
                call(valid, false); // No desktop mode has been observed.
                call(new Map(valid) { { "fps", 60 } }, false);
                call(mode, true);
                call(new { nonce, action = "status", target = "terminal" }, true);
                call(valid, true); // A legacy panel must not reset the saved cap.
                rateStart = seq;
                foreach (int fps in rates)
                    call(new Map(valid) { { "fps", fps } }, true);
                foreach (object fps in new object[] { null, -1, 0, 14, 25, 31, 44, 61, 120, "30", true, 29.5 })
                    call(new Map(valid) { { "fps", fps } }, false);
                call(new { nonce, action = "status", target, fps = 60 }, false);
                call(new { nonce, action = "apply", target, id, fps = 60 }, false);
                call(new { nonce, action = "surface", target, id, fps = 60 }, false);
                controls = seq;
                call(new Map(valid) { { "composer", 0 } }, true);
                call(new Map(valid) { { "topbar", 100 } }, true);
                call(new Map(valid) { { "composer", 100 }, { "topbar", 0 } }, true);
                toolsStart = seq;
                call(new Map(valid) { { "toolsOpacity", 0 } }, codex);
                call(new Map(valid) { { "toolsOpacity", 100 } }, codex);
                unsupported = seq;
                call(new Map(valid) { { "composer", 12 } }, true); // rejected by an older desktop
                foreach (string key in new[] { "composer", "topbar", "toolsOpacity" })
                {
                    foreach (object bad in new object[] { null, -1, 101, "50", false, 99.5 })
                    {
                        call(new Map(valid) { { key, bad } }, false);
                        var invalidApply = new Map(valid) { { key, bad } };
                        invalidApply["action"] = "apply";
                        call(invalidApply, false);
                    }
                    call(new Map { { "nonce", nonce }, { "action", "apply" }, { "target", target },
                        { "id", id }, { key, 50 } }, false);
                }
                valid["fps"] = 60;
                valid["composer"] = 81;
                valid["topbar"] = 7;
                if (codex) valid["toolsOpacity"] = 42;
                reject("pageLayer", true);
                reject("target", null);
                reject("target", "terminal");
                reject("target", "claude");
                reject("target", other);
                reject("id", null);
                reject("id", next);
                reject("fit", "contain");
                reject("strength", 36);
                reject("lightBoost", false);
                reject("action", "favorite");
                foreach (string key in new[] { "shade", "area", "sidebar", "bubble", "blur" })
                {
                    reject(key, null);
                    reject(key, -1);
                    reject(key, key == "blur" ? 17 : 101);
                    reject(key, 2.5);
                    reject(key, true);
                    reject(key, "1");
                }
                call(new { nonce, action = "apply", target, id, strength = 36 }, false);
                var apply = new Map(valid);
                apply["action"] = "apply";
                apply["id"] = next;
                if (!codex) call(new Map(apply) { { "toolsOpacity", 42 } }, false);
                foreach (string forbidden in new[] { "terminal", "claude", other })
                {
                    var cross = new Map(apply);
                    cross["target"] = forbidden;
                    call(cross, false);
                }
                call(new Map(apply) { { "strength", 18 } }, false);
                call(new Map(apply) { { "lightBoost", true } }, false);
                call(new Map(apply) { { "baseMode", true }, { "panelOpacity", 20 }, { "darkBase", false } }, false);
                var legacy = new Map(apply);
                legacy.Remove("fps");
                legacy.Remove("composer");
                legacy.Remove("topbar");
                legacy.Remove("toolsOpacity");
                call(legacy, true);
                var invalidRate = new Map(apply);
                invalidRate["fps"] = 48;
                call(invalidRate, false);
                call(new Map(apply) { { "fit", "contain" }, { "still", false }, { "focusOnly", true } }, true);
                call(valid, false); // Former project is no longer active.
                valid["id"] = next;
                valid["blur"] = 0;
                call(valid, true);
                call(mode, true);
                disabled = seq - 1;
                call(valid, false); // The desktop remembers this ID but the profile is disabled.
                call(mode, true);
                stopped = seq - 1;
                call(valid, false); // Desktop stopped the instance.
                call(new { nonce, action = "status", target, pageLayer = true }, false);
                call(new { nonce, action = "apply", target, id, fit = "cover", still = false, focusOnly = true }, true);
                saved = seq - 1;
                call(valid, false); // Saving a selection must not start a session.
                return wire.ToString();
            }))
            {
                McpServer.Serve(target, input, output, (host, request) =>
                {
                    calls.Add(request);
                    if (request.ContainsKey("composer") && (int)request["composer"] == 12)
                        return new Map { { "ok", false }, { "message", "无效的插件指令。" } };
                    if ((string)request["action"] == "status" && (string)request["target"] == target)
                    {
                        ++status;
                        if (status == 2) return new Map { { "ok", true }, { "enabled", false },
                            { "pageLayer", true }, { "active", next }, { "fps", 48 } };
                        if (status > 2) return new Map { { "ok", true }, { "pagePending", true }, { "fps", 60 }, { "composer", 19 },
                            { "topbar", 3 }, { "toolsOpacity", 55 } };
                    }
                    if (status > 2 && (string)request["action"] == "apply")
                    {
                        var settings = new Preferences();
                        settings.Profiles[host].PageOnly = true;
                        return PluginCatalog.Query(host, request, settings, new Library());
                    }
                    var reply = new Map { { "ok", true }, { "enabled", true }, { "pageLayer", true },
                        { "active", request.ContainsKey("id") ? request["id"] : id } };
                    foreach (string key in new[] { "fps", "composer", "topbar", "toolsOpacity" })
                    {
                        if (request.ContainsKey(key)) reply[key] = request[key];
                        if ((string)request["target"] == "terminal") reply[key] = 60;
                    }
                    if (request.ContainsKey("bubble")) reply["bubble"] = 77;
                    if (!codex) reply["toolsOpacity"] = 60; // A stale reply must not expose a Codex-only field.
                    return reply;
                });
                var replies = Replies(output);
                Check(replies.Length == seq && calls.Count == 13 + rates.Length + (codex ? 2 : 0) &&
                    calls.All(c => !c.ContainsKey("pageLayer") && !c.ContainsKey("nonce")),
                    "only desktop-authorized calls dispatched");
                Check(!calls[2].ContainsKey("fps") &&
                    calls.Where(c => c.ContainsKey("fps")).Select(c => (int)c["fps"]).SequenceEqual(rates.Concat(new[] { 60, 60 })),
                    "legacy requests retain their shape and valid caps reach the desktop unchanged");
                foreach (var r in replies)
                    Check(rejected.Contains((int)r["id"]) ? Error(r) == -32602 : r.ContainsKey("result"),
                        "five settings must travel together, unmixed, on the active project of this host");
                Func<int, Map> data = index => (Map)((Map)Result(replies[index])["_meta"])["lumapane"];
                var profile = data(4);
                var terminal = data(5);
                Check(!terminal.ContainsKey("pageLayer") && !terminal.ContainsKey("shade") && !terminal.ContainsKey("fps") &&
                    !terminal.ContainsKey("composer") && !terminal.ContainsKey("topbar") && !terminal.ContainsKey("toolsOpacity"),
                    "a terminal view receives no layer data and leaves its desktop view intact");
                Check((bool)profile["pageLayer"] && (int)profile["shade"] == 28 && (int)profile["area"] == 18 &&
                    (int)profile["sidebar"] == 56 && (int)profile["bubble"] == 54 && (int)profile["blur"] == 3 &&
                    (int)profile["fps"] == 30 && (int)profile["composer"] == 54 && (int)profile["topbar"] == 38,
                    "surface defaults for an authorized instance");
                if (codex)
                {
                    Check((int)profile["toolsOpacity"] == 56 && (int)data(toolsStart)["toolsOpacity"] == 0 &&
                        (int)data(toolsStart + 1)["toolsOpacity"] == 100, "Codex tools opacity defaults and endpoints");
                    Check(calls.Where(c => c.ContainsKey("toolsOpacity")).Select(c => (int)c["toolsOpacity"])
                        .SequenceEqual(new[] { 0, 100, 42, 42 }), "tools values forwarded on surface and apply");
                }
                else Check(!profile.ContainsKey("toolsOpacity") && !calls.Any(c => c.ContainsKey("toolsOpacity")),
                    "Antigravity does not receive or write Codex tools opacity");
                for (int i = 0; i < rates.Length; ++i)
                    Check((int)data(rateStart + i)["fps"] == rates[i], "panel receives selected cap");
                Check((int)data(rateStart)["composer"] == 77 && (int)data(rateStart)["topbar"] == 38,
                    "older desktop replies share bubble with composer");
                Check((int)data(controls)["composer"] == 0 && (int)data(controls)["topbar"] == 38 &&
                    (int)data(controls + 1)["composer"] == 77 && (int)data(controls + 1)["topbar"] == 100 &&
                    (int)data(controls + 2)["composer"] == 100 && (int)data(controls + 2)["topbar"] == 0,
                    "independent composer and top bar controls");
                Check((bool)Result(replies[unsupported])["isError"] && !(bool)data(unsupported)["ok"] &&
                    ((string)data(unsupported)["message"]).Contains("更新并重启 LumaPane") &&
                    !Json.Serialize(Result(replies[unsupported])["content"]).Contains("更新并重启") &&
                    calls.Count(c => c.ContainsKey("composer") && (int)c["composer"] == 12) == 1,
                    "older desktop rejection stays private and is never retried");
                Check(calls.Any(c => (string)c["action"] == "apply" && !c.ContainsKey("composer") &&
                    !c.ContainsKey("topbar") && !c.ContainsKey("fps") && !c.ContainsKey("toolsOpacity")) &&
                    calls.Any(c => (string)c["action"] == "apply" && c.ContainsKey("composer") &&
                    (int)c["composer"] == 81 && (int)c["topbar"] == 7 && (int)c["fps"] == 60),
                    "legacy and independent layer values forwarded on apply");
                Check((int)data(disabled)["fps"] == 30 && !data(stopped).ContainsKey("fps") &&
                    !data(stopped).ContainsKey("composer") && !data(stopped).ContainsKey("topbar") &&
                    !data(stopped).ContainsKey("toolsOpacity"),
                    "invalid caps fall back while authorized, stale caps disappear when the session ends");
                Check((bool)data(stopped)["pagePending"] && (bool)data(saved)["pagePending"] &&
                    !data(saved).ContainsKey("pageLayer") && !data(saved).ContainsKey("fps") &&
                    calls.Last().Count == 6 && calls.Last().ContainsKey("fit") && calls.Last().ContainsKey("focusOnly") &&
                    !Json.Serialize(Result(replies[saved])["content"]).Contains("pagePending"),
                    "disconnected picker can save only the selection and playback options, keeping state private");
            }
        }

        private static Map AppearanceStatus(string host, string id, string mode, bool zones)
        {
            // A synthetic catalog with no engine path or preview files exercises
            // the same status shape the panel receives after each live edit.
            var settings = new Preferences();
            settings.Profiles[host] = new Profile { Enabled = true, Project = "sample", TextColor = "#a1B2c3",
                Footer = 31, BaseMode = mode == "base",
                BaseAllowed = mode == "base", BaseRegions = mode == "base" && zones,
                OverlayRegions = mode == "overlay" && zones, PageLayer = mode == "surface" };
            var library = new Library();
            library.Items.Add(new Wallpaper { Project = "sample", Revision = id });
            return PluginCatalog.Query(host, new Map { { "action", "status" }, { "target", host } }, settings, library);
        }

        private static void AppearanceEdits(string host)
        {
            string id = new string('a', 64), other = new string('b', 64), nonce = null;
            var service = new List<Map>();
            var expected = new List<Map>();
            var calls = new List<Map>();
            var invalid = new HashSet<int>();
            var visible = new HashSet<int>();
            int seq = 2, expired = 0, old = 0, failed = 0;
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0) return Setup(host == "codex", host != "codex") +
                    Request(2, "resources/read", new { uri = McpServer.Uri });
                if (step != 1) return null;
                var page = (Map)((object[])Result(Replies(output)[1])["contents"])[0];
                nonce = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                var wire = new StringBuilder();
                Action<Map, Map, bool> send = (args, reply, show) =>
                {
                    var arguments = new Map(args) { { "nonce", nonce } };
                    wire.Append(Request(++seq, "tools/call", new { name = "lumapane_view", arguments }));
                    if (reply == null) invalid.Add(seq);
                    else { service.Add(reply); expected.Add(args); }
                    if (show) visible.Add(seq);
                };
                Action<Map> reject = args => send(args, null, false);
                Func<string, string, object, Map> edit = (mode, field, value) => new Map {
                    { "action", "appearance" }, { "target", host }, { "id", id },
                    { "appearanceMode", mode }, { "field", field }, { "value", value } };
                var read = new Map { { "action", "status" }, { "target", host } };
                var terminal = new Map { { "action", "status" }, { "target", "terminal" } };
                var overlay = AppearanceStatus(host, id, "overlay", false);
                var split = AppearanceStatus(host, id, "overlay", true);
                var color = edit("overlay", "textColor", "#a1B2c3");
                reject(color); // No project or capability observed yet.
                send(terminal, split, false);
                send(new Map { { "action", "status" } }, split, false);
                reject(color);
                send(read, new Map { { "ok", true }, { "enabled", true }, { "active", id } }, false);
                reject(color); // Older desktop.
                send(read, overlay, true);
                reject(edit("overlay", "footer", 12));
                reject(edit("overlay", "inputWidth", 50));
                send(color, overlay, true);
                send(edit("overlay", "main", 0), overlay, true);
                send(edit("overlay", "zones", true), split, true);
                send(terminal, overlay, false); // An independent view cannot revoke desktop state.
                send(edit("overlay", "footer", 85), split, true);
                var stale = new Map(color) { { "nonce", new string('x', 64) } };
                wire.Append(Request(++seq, "tools/call", new { name = "lumapane_view", arguments = stale }));
                expired = seq;
                foreach (string key in color.Keys)
                {
                    var missing = new Map(color);
                    missing.Remove(key);
                    reject(missing);
                }
                foreach (var change in new Map { { "id", other }, { "target", "terminal" }, { "action", "apply" },
                    { "appearanceMode", "base" }, { "field", "baseAllowed" } })
                {
                    var wrong = new Map(color);
                    wrong[change.Key] = change.Value;
                    reject(wrong);
                }
                var cross = new Map(color);
                cross["target"] = host == "codex" ? "antigravity" : "codex";
                reject(cross);
                foreach (string key in new[] { "appearance", "value", "field", "appearanceMode", "footer", "textColor" })
                    reject(new Map(read) { { key, true } });
                foreach (string key in new[] { "baseMode", "pageLayer", "textColor", "strength", "shade" })
                    reject(new Map(color) { { key, true } });
                foreach (object bad in new object[] { null, true, 1, "#abc", "#fff00000", "#112233\n", "red", new Map() })
                    reject(edit("overlay", "textColor", bad));
                foreach (object bad in new object[] { null, false, "12", 1.5, -1, 86 }) reject(edit("overlay", "footer", bad));
                reject(edit("overlay", "zones", 1));
                reject(edit("overlay", "inputWidth", 19));
                reject(edit("overlay", "styles", "body{}"));
                send(edit("overlay", "inputWidth", 20), split, true);

                var underlay = AppearanceStatus(host, id, "base", true);
                var baseEdit = edit("base", "tools", 100);
                send(read, underlay, true);
                reject(color);
                send(baseEdit, underlay, true);
                foreach (var change in new Map { { "baseAllowed", false }, { "baseMode", false }, { "baseRegions", false },
                    { "regionSide", 15 }, { "regionTop", null }, { "regionBottom", "54" }, { "enabled", false },
                    { "active", "bad" }, { "ok", false }, { "target", "terminal" }, { "pageLayer", true } })
                {
                    var wrong = new Map(underlay);
                    wrong[change.Key] = change.Value;
                    send(read, wrong, false);
                    reject(baseEdit);
                }
                send(read, AppearanceStatus(host, other, "base", true), true);
                reject(baseEdit);
                var surface = AppearanceStatus(host, id, "surface", false);
                var footer = edit("surface", "footer", 100);
                send(read, surface, true);
                reject(baseEdit);
                reject(edit("surface", "zones", true));
                reject(edit("surface", "inputWidth", 20));
                send(footer, surface, true);
                send(edit("surface", "textColor", ""), surface, true);
                send(read, new Map(surface) { { "pagePending", true } }, false);
                reject(footer);
                foreach (var change in new Map { { "version", 2 }, { "mode", "base" }, { "textColor", "red" },
                    { "footer", 101 }, { "unexpected", true } })
                {
                    var wrong = AppearanceStatus(host, id, "surface", false);
                    ((Map)wrong["appearance"])[change.Key] = change.Value;
                    send(read, wrong, false);
                    reject(footer);
                }
                var partial = AppearanceStatus(host, id, "surface", false);
                ((Map)partial["appearance"]).Remove("footer");
                send(read, partial, false);
                reject(footer);
                send(read, surface, true);
                send(footer, AppearanceStatus(host, other, "surface", false), false);
                reject(footer);
                send(read, surface, true);
                send(footer, new Map { { "ok", false }, { "message", "无效的插件指令。" } }, false);
                old = seq;
                reject(footer);
                send(read, surface, true);
                send(footer, new Map(), false);
                failed = seq;
                reject(footer);
                return wire.ToString();
            }))
            {
                McpServer.Serve(host, input, output, (client, request) =>
                {
                    calls.Add(request);
                    var reply = service[calls.Count - 1];
                    if (reply.Count == 0) throw new IOException("PRIVATE_MARKER");
                    return new Map(reply);
                });
                var frames = Replies(output);
                Check(frames.Length == seq && Json.Serialize(calls) == Json.Serialize(expected),
                    "only exact, nonce-free appearance edits reach the observed host and project");
                foreach (var frame in frames.Skip(2))
                {
                    int n = (int)frame["id"];
                    if (invalid.Contains(n)) { Check(Error(frame) == -32602, "appearance rejected " + n); continue; }
                    var result = Result(frame);
                    string content = Json.Serialize(result["content"]);
                    Check(!result.ContainsKey("structuredContent") && !Json.Serialize(result).Contains(nonce) &&
                        !content.Contains(id) && !content.Contains("A1B2C3") && !content.Contains("更新并重启"),
                        "appearance data confined to panel metadata " + n);
                    if (n == expired || n == failed)
                    {
                        Check((bool)result["isError"] && !result.ContainsKey("_meta"), "expired or disconnected " + n);
                        continue;
                    }
                    var data = (Map)((Map)result["_meta"])["lumapane"];
                    Check(data.ContainsKey("appearance") == visible.Contains(n), "valid host snapshot only " + n);
                    if (n == old) Check((bool)result["isError"] && ((string)data["message"]).Contains("更新并重启"),
                        "older desktop receives one request and returns private upgrade guidance");
                }
            }
        }

        private static void TextClient(string host, string setup = null)
        {
            string wire = (setup ?? Setup(false, false)) + Request(2, "tools/list", new { }) +
                Request(3, "resources/list", new { }) +
                Request(4, "resources/read", new { uri = McpServer.Uri }) +
                Request(5, "tools/call", new { name = "lumapane_view", arguments = new { action = "status" } }) +
                Request(6, "tools/call", new { name = "open_lumapane", arguments = new { } }) +
                Request(7, "tools/call", new { name = "open_lumapane", arguments = new { action = "clear" } });
            using (var input = new MemoryStream(Utf8.GetBytes(wire)))
            using (var output = new MemoryStream())
            {
                var calls = new List<Map>();
                McpServer.Serve(host, input, output, (h, request) =>
                {
                    calls.Add(request);
                    return new Map { { "ok", true }, { "message", "HIDDEN" } };
                });
                var r = Replies(output);
                Check(((object[])Result(r[1])["tools"]).Length == 1 &&
                      ((object[])Result(r[2])["resources"]).Length == 0, "no helper on text-only client");
                PublicTool((Map)((object[])Result(r[1])["tools"])[0]);
                Check(Error(r[3]) == -32002 && Error(r[4]) == -32602 && Error(r[6]) == -32602,
                    "no panel access or arguments to public tool");
                TextGuidance(host, Result(r[5]));
                Check(calls.Count == 0 && !Json.Serialize(r).Contains("HIDDEN"),
                    "a missing iframe capability must never launch the desktop picker");
            }
        }

        private static void Modern(string host)
        {
            const string version = "io.modelcontextprotocol/protocolVersion";
            const string info = "io.modelcontextprotocol/clientInfo";
            const string caps = "io.modelcontextprotocol/clientCapabilities";
            const string protocol = "2026-07-28";
            const string mime = "text/html;profile=mcp-app";
            Func<string, Map> standard = type => new Map { { version, protocol }, { caps, new {
                extensions = new Map { { "io.modelcontextprotocol/ui", new { mimeTypes = new[] { "text/plain", type } } } }
            } } };
            // The Codex desktop bridge may omit the extension map. Only the
            // exact two-field bridge identity qualifies for that exception.
            var bridge = new { name = "codex-mcp-client", title = "Codex", version = "1" };
            var desktop = new Map { { version, protocol } };
            if (host == "codex") desktop[info] = bridge;
            else desktop[caps] = new {
                extensions = new Map {
                    { "io.modelcontextprotocol/ui", new { mimeTypes = new[] { mime } } },
                    { "com.google.antigravity/ui", new { entrypoints = new[] { "aux_pane", "global", "file" },
                        tabKeys = new[] { "resourceUri" } } }
                }
            };
            var plain = new Map { { version, protocol }, { caps, new Map() } };
            var missing = new Map { { version, protocol } };
            var nameOnly = new Map(missing) { { info, new { name = bridge.name, version = "1" } } };
            var titleOnly = new Map(missing) { { info, new { name = "plain", title = bridge.title, version = "1" } } };
            var unsupported = standard("text/html;profile=other");
            unsupported[info] = bridge;
            var calls = new List<Map>();
            string token = null, project = new string('d', 64);
            using (var output = new MemoryStream())
            using (var input = new Script(step =>
            {
                if (step == 0)
                    return Request(1, "server/discover", new { _meta = desktop }) +
                        Request(2, "tools/list", new { _meta = desktop }) +
                        Request(3, "resources/list", new { _meta = desktop }) +
                        Request(4, "tools/call", new { _meta = desktop, name = "open_lumapane", arguments = new { } }) +
                        Request(5, "resources/read", new { _meta = desktop, uri = McpServer.Uri });
                if (step != 1) return null;
                var replies = Replies(output);
                Check(replies.Length == 5 && calls.Count == 0 &&
                    replies.All(r => (string)Result(r)["resultType"] == "complete") &&
                    ((object[])Result(replies[0])["supportedVersions"]).Contains(protocol),
                    "discovery through resource read is side-effect free");
                PanelTools((object[])Result(replies[1])["tools"]);
                var resource = (Map)((object[])Result(replies[2])["resources"]).Single();
                var page = (Map)((object[])Result(replies[4])["contents"]).Single();
                Check(!(bool)Result(replies[3])["isError"] && (string)resource["uri"] == McpServer.Uri &&
                    (string)page["uri"] == McpServer.Uri && (string)resource["mimeType"] == mime &&
                    (string)page["mimeType"] == mime, "tool, catalog and page agree on the MCP Apps resource");
                token = Regex.Match((string)page["text"], @"\b[0-9a-f]{64}\b").Value;
                Check(token.Length == 64 && !Json.Serialize(replies.Take(4).ToArray()).Contains(token),
                    "modern panel token is confined to the HTML resource");
                Func<int, Map, string, string> query = (id, meta, nonce) => Request(id, "tools/call", new {
                    _meta = meta, name = "lumapane_view", arguments = new { nonce, action = "status", target = host }
                });
                var edit = new { nonce = token, action = "appearance", target = host, id = project,
                    appearanceMode = "overlay", field = "textColor", value = "#A1B2C3" };
                return query(6, desktop, token) +
                    query(7, desktop, new string('0', 64)) +
                    Request(8, "tools/list", new { _meta = plain }) +
                    Request(9, "resources/list", new { _meta = plain }) +
                    Request(10, "resources/read", new { _meta = missing, uri = McpServer.Uri }) +
                    query(11, missing, token) + query(12, plain, token) +
                    query(13, nameOnly, token) + query(14, titleOnly, token) + query(15, unsupported, token) +
                    Request(16, "tools/call", new { _meta = plain, name = "open_lumapane", arguments = new { } }) +
                    Request(17, "tools/list", new { _meta = standard("text/html; profile=mcp-app") }) +
                    Request(18, "tools/list", new { _meta = standard("text/html; profile=\"mcp-app\"") }) +
                    query(19, standard("text/html; profile=\"mcp-app\""), token) +
                    Request(20, "tools/list", new { _meta = new Map { { version, "2099-01-01" } } }) +
                    Request(21, "tools/call", new { _meta = desktop, name = "lumapane_view",
                        arguments = new { nonce = token, action = "audio", target = host, muted = false } }) +
                    Request(22, "tools/call", new { _meta = missing, name = "lumapane_view",
                        arguments = new { nonce = token, action = "audio", target = host, muted = true } }) +
                    Request(23, "tools/call", new { _meta = plain, name = "lumapane_view",
                        arguments = new { nonce = token, action = "quality", target = "terminal", resolution = 1280 } }) +
                    Request(24, "tools/call", new { _meta = desktop, name = "lumapane_view",
                        arguments = new { nonce = token, action = "quality", target = "terminal", resolution = 3840 } }) +
                    Request(25, "tools/call", new { _meta = missing, name = "lumapane_view", arguments = edit }) +
                    Request(26, "tools/call", new { _meta = desktop, name = "lumapane_view", arguments = edit });
            }))
            {
                int exit = McpServer.Serve(host, input, output, (app, request) =>
                {
                    calls.Add(request);
                    var status = AppearanceStatus(host, project, "overlay", true);
                    status["message"] = "PRIVATE_MARKER";
                    return status;
                });
                var frames = Replies(output);
                Check(exit == 0 && frames.Length == 26 && calls.Count == 5 &&
                    calls.Take(2).All(c => c.Count == 2 && (string)c["action"] == "status" && (string)c["target"] == host),
                    "only app calls with a current capability and token reach the resident");
                Check(Error(frames[21]) == -32602 && Error(frames[22]) == -32602 &&
                    (string)calls[2]["action"] == "audio" && (string)calls[2]["target"] == host && !(bool)calls[2]["muted"] &&
                    (string)calls[3]["action"] == "quality" && (string)calls[3]["target"] == "terminal" &&
                    (int)calls[3]["resolution"] == 3840, "a valid nonce alone cannot authorize modern playback edits");
                Check(Error(frames[24]) == -32602 && (string)calls[4]["action"] == "appearance" &&
                    calls[4].Count == 6 && (string)calls[4]["id"] == project && !calls[4].ContainsKey("nonce"),
                    "modern appearance edits require fresh UI capabilities too");
                Check((bool)Result(frames[6])["isError"] && ((object[])Result(frames[7])["tools"]).Length == 1 &&
                    ((object[])Result(frames[8])["resources"]).Length == 0 && Error(frames[9]) == -32002 &&
                    frames.Skip(10).Take(5).All(r => Error(r) == -32602) && Error(frames[19]) == -32022,
                    "missing, mismatched or unsupported capabilities cannot inherit a prior desktop session");
                TextGuidance(host, Result(frames[15]));
                PanelTools((object[])Result(frames[16])["tools"]);
                PanelTools((object[])Result(frames[17])["tools"]);
                foreach (int index in new[] { 5, 18, 20, 23, 25 })
                {
                    var result = Result(frames[index]);
                    Check((string)result["resultType"] == "complete" && !(bool)result["isError"] &&
                        !result.ContainsKey("structuredContent") && !Json.Serialize(result["content"]).Contains("PRIVATE_MARKER") &&
                        !Json.Serialize(result).Contains(token) && ((Map)result["_meta"]).ContainsKey("lumapane"),
                        "modern tool results keep local data private");
                }
            }
        }

        private static void Framing()
        {
            string notification = "{\"jsonrpc\":\"2.0\",\"method\":\"tools/call\",\"params\":{\"name\":\"open_lumapane\"}}\n";
            string wire = Setup(false, false) + notification + new string('x', McpServer.InputLimit + 10) + "\n" +
                "{\"id\":2,\"id\":3}\n{bad:0}\n[1,]\n\"\\ud800\"\n" +
                new string('[', 60) + new string(']', 60) + "\n" + Request(8, "method/not-supported", new { });
            using (var input = new MemoryStream())
            using (var output = new MemoryStream())
            {
                int calls = 0;
                input.WriteByte(255);
                input.WriteByte(10);
                var truncated = Request(10, "tools/call", new { name = "open_lumapane", arguments = new { } }).TrimEnd('\n');
                byte[] data = Utf8.GetBytes(wire + Request(9, "ping", new { }) + truncated);
                input.Write(data, 0, data.Length);
                input.Position = 0;
                McpServer.Serve("codex", input, output, (h, r) => { ++calls; return null; });
                var replies = Replies(output);
                Check(calls == 0 && replies.Length == 10, "notifications and truncated frames never invoke tools");
                Check(Error(replies[0]) == -32700 && replies.Skip(2).Take(6).All(r => Error(r) == -32700) &&
                      Error(replies[8]) == -32601 && (int)replies[9]["id"] == 9, "malformed input recovery");
            }
        }

        // Stage two is created only after reading the resource in stage one,
        // exactly like a client that must acquire the per-process panel token.
        private sealed class Script : MemoryStream
        {
            private readonly Func<int, string> next;
            private int step;
            internal Script(Func<int, string> factory) { next = factory; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (Position == Length)
                {
                    string frame = next(step++);
                    if (frame == null) return 0;
                    byte[] bytes = Utf8.GetBytes(frame);
                    SetLength(0);
                    Write(bytes, 0, bytes.Length);
                    Position = 0;
                }
                return base.Read(buffer, offset, Math.Min(17, count));
            }
        }
    }
}
