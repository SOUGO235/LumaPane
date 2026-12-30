using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LumaPane
{
    // One process per local stdio connection. Only protocol frames go to stdout.
    internal static class McpServer
    {
        internal const string Uri = "ui://lumapane/picker.html";
        internal const int InputLimit = 256 * 1024;
        private const string Mime = "text/html;profile=mcp-app";
        private const string Modern = "2026-07-28";
        private const string Prefix = "io.modelcontextprotocol/";
        private const string Open = "open_lumapane", View = "lumapane_view";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string[] Actions = { "library", "apply", "opacity", "lighting", "base", "surface", "appearance",
            "audio", "quality", "clear", "pause", "resume", "open", "status", "favorite" };
        private static readonly string[] Kinds = { "all", "desktop", "scene", "web", "video", "preset", "star" };
        private static readonly string[] Fits = { "cover", "contain", "stretch" };
        private static readonly string[] RegionKeys = { "regionSide", "regionTop", "regionBottom" };
        private static readonly string[] RegionBounds = { "sidePercent", "topPercent", "bottomPercent" };
        private static readonly string[] SurfaceKeys = { "shade", "area", "sidebar", "bubble", "blur",
            "fps", "composer", "topbar", "toolsOpacity" };
        private static readonly int[] SurfaceDefaults = { 28, 18, 56, 54, 3, 30, 54, 38, 56 };
        private static readonly string[] AppearanceFields = { "textColor", "zones", "main", "side", "top", "input",
            "footer", "tools", "sidePercent", "topPercent", "inputPercent", "footerPercent", "inputWidth", "toolsPercent" };
        private static readonly string[] SurfaceAppearanceFields = { "textColor", "footer" };

        private static string[] AppearanceEdits()
        {
            var fields = new List<string>(AppearanceFields);
            fields.AddRange(Appearance.ReadingFields);
            fields.Add("readingPreset");
            return fields.ToArray();
        }

        internal static int Run(string host)
        {
            try
            {
                return Serve(host, Console.OpenStandardInput(), Console.OpenStandardOutput(), PluginApi.Invoke);
            }
            catch (IOException) { return 0; } // Parent closed the stdio pipe.
            catch (Exception) { return 1; }  // Never print private exception text to an MCP host.
        }

        // Keep both transport and application calls injectable for fully isolated tests.
        internal static int Serve(string host, Stream input, Stream output, Func<string, Map, Map> invoke)
        {
            if (host != "codex" && host != "antigravity" && host != "deepseek") return 2;
            var session = new Session(host, invoke);
            byte[] block = new byte[8192], line = new byte[InputLimit];
            int n = 0, count;
            bool tooLarge = false;
            while ((count = input.Read(block, 0, block.Length)) != 0)
            {
                for (int i = 0; i < count; ++i)
                {
                    byte b = block[i];
                    if (b == 10)
                    {
                        if (n != 0) session.Frame(output, line, n, tooLarge);
                        n = 0;
                        tooLarge = false;
                    }
                    else if (n < line.Length) line[n++] = b;
                    else tooLarge = true; // Discard through the next newline without growing memory.
                }
            }
            // A partial frame at EOF must never activate an operation.
            return 0;
        }

        private sealed class Session
        {
            private readonly string host, nonce;
            private readonly Func<string, Map, Map> invoke;
            private readonly JavaScriptSerializer serializer = new JavaScriptSerializer {
                MaxJsonLength = 8 * 1024 * 1024, RecursionLimit = 48
            };
            private bool initialized, legacyUi;
            private string panelHtml;
            private bool pageLayer;
            private string surfaceProject;
            private string appearanceProject, appearanceMode;
            private bool appearanceZones;

            internal Session(string app, Func<string, Map, Map> handler)
            {
                host = app;
                invoke = handler;
                var random = new byte[32];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
                nonce = BitConverter.ToString(random).Replace("-", "").ToLowerInvariant();
            }

            internal void Frame(Stream output, byte[] bytes, int count, bool tooLarge)
            {
                object id = null;
                string encoded;
                try
                {
                    if (tooLarge) throw new Fault(-32700, "Message exceeds the input limit.");
                    int start = count >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
                    string text = Utf8.GetString(bytes, start, count - start);
                    if (String.IsNullOrWhiteSpace(text)) return;
                    var request = new Reader(text).Parse() as Map;
                    if (request == null || Str(request, "jsonrpc") != "2.0" || Str(request, "method") == null)
                        throw new Fault(-32600, "Invalid request.");
                    object raw;
                    // Notifications have no id. Never dispatch a tool as a notification.
                    if (!request.TryGetValue("id", out raw)) return;
                    if (!(raw is int || raw is long || (raw is string && ((string)raw).Length <= 256)))
                        throw new Fault(-32600, "Invalid request id.");
                    id = raw;
                    var args = ObjectOrEmpty(request, "params");
                    Map result = Dispatch(Str(request, "method"), args);
                    encoded = serializer.Serialize(new { jsonrpc = "2.0", id, result });
                }
                catch (Fault f)
                {
                    var error = new Map { { "code", f.Code }, { "message", f.Message } };
                    if (f.Details != null) error["data"] = f.Details;
                    encoded = serializer.Serialize(new { jsonrpc = "2.0", id, error });
                }
                catch (DecoderFallbackException) { encoded = Error(id, -32700, "Invalid UTF-8."); }
                catch (FormatException) { encoded = Error(id, -32700, "Invalid JSON."); }
                catch (Exception) { encoded = Error(id, -32603, "LumaPane could not complete the request."); }
                byte[] data = Utf8.GetBytes(encoded + "\n");
                output.Write(data, 0, data.Length);
                output.Flush();
            }

            private string Error(object id, int code, string message)
            {
                return serializer.Serialize(new { jsonrpc = "2.0", id, error = new { code, message } });
            }

            private static bool PanelMime(object item)
            {
                // MCP Apps uses a MIME profile. Hosts may quote the value or
                // add optional whitespace when serializing the parameter.
                string text = item as string;
                if (text == Mime) return true;
                if (text == null || text.Length > 256 || text.Contains("\r") || text.Contains("\n")) return false;
                string[] parts = text.Split(';');
                if (parts.Length != 2 || !String.Equals(parts[0].Trim(), "text/html", StringComparison.OrdinalIgnoreCase))
                    return false;
                int sep = parts[1].IndexOf('=');
                if (sep < 0 || !String.Equals(parts[1].Substring(0, sep).Trim(), "profile", StringComparison.OrdinalIgnoreCase))
                    return false;
                string profile = parts[1].Substring(sep + 1).Trim();
                return profile == "mcp-app" || profile == "\"mcp-app\"";
            }

            private bool HasUi(Map capabilities, Map client)
            {
                var extensions = Get(capabilities, "extensions") as Map;
                var app = Get(extensions, Prefix + "ui") as Map;
                if (app != null && app.ContainsKey("mimeTypes"))
                {
                    // Respect an explicit list even when the bridge would otherwise
                    // qualify for the backwards-compatible checks below.
                    var types = app["mimeTypes"] as object[];
                    return types != null && Array.Exists(types, PanelMime);
                }
                // Current Codex app-server omits MCP Apps capabilities from
                // global and thread connections. Restrict this compatibility
                // exception to the observed bridge, not all stdio clients.
                if (host == "codex" && Str(client, "name") == "codex-mcp-client" &&
                    Str(client, "title") == "Codex") return true;
                return app != null ||
                    (host == "antigravity" && Get(extensions, "com.google.antigravity/ui") is Map) ||
                    (host == "codex" && Get(extensions, "openai/ui") is Map);
            }

            private Map Dispatch(string method, Map args)
            {
                var info = new { name = "lumapane", title = "LumaPane", version = "0.2.6" };
                var capabilities = new { tools = new { listChanged = false },
                    resources = new { listChanged = false, subscribe = false } };
                if (method == "initialize")
                {
                    var protocol = Str(args, "protocolVersion");
                    if (protocol != "2025-06-18" && protocol != "2025-03-26" && protocol != "2024-11-05")
                        protocol = "2025-11-25";
                    legacyUi = HasUi(ObjectOrEmpty(args, "capabilities"), Get(args, "clientInfo") as Map);
                    initialized = true;
                    return new Map { { "protocolVersion", protocol }, { "capabilities", capabilities }, { "serverInfo", info } };
                }

                // MCP 2026-07-28 negotiates capabilities per request. Do not carry
                // UI access across modern requests that omit those capabilities.
                var meta = Get(args, "_meta") as Map;
                string version = Str(meta, Prefix + "protocolVersion");
                bool modern = version != null || method == "server/discover";
                if (modern && version != null && version != Modern)
                    throw new Fault(-32022, "Unsupported protocol version.",
                        new { supported = new[] { Modern }, requested = version.Length <= 32 ? version : "" });
                if (method == "server/discover")
                    return new Map {
                        { "resultType", "complete" }, { "supportedVersions", new[] { Modern } },
                        { "capabilities", capabilities }, { "_meta", new Map { { Prefix + "serverInfo", info } } },
                        { "ttlMs", 0 }, { "cacheScope", "private" }
                    };
                if (!modern && !initialized && method != "ping")
                    throw new Fault(-32002, "Initialize the server first.");
                bool ui = modern ? HasUi(Get(meta, Prefix + "clientCapabilities") as Map,
                    Get(meta, Prefix + "clientInfo") as Map) : legacyUi;
                var result = new Map();
                switch (method)
                {
                    case "ping": break;
                    case "tools/list":
                        result["tools"] = ui ? new object[] { EntryTool(true), ViewTool() } : new object[] { EntryTool(false) };
                        break;
                    case "tools/call":
                        result = Call(args, ui);
                        break;
                    case "resources/list":
                        result["resources"] = ui ? new object[] {
                            new { uri = Uri, name = "LumaPane", mimeType = Mime, description = "Local wallpaper controls" }
                        } : new object[0];
                        break;
                    case "resources/read":
                        if (!ui || Str(args, "uri") != Uri) throw new Fault(-32002, "Unknown resource.");
                        result["contents"] = new object[] { Resource() };
                        break;
                    case "resources/templates/list": result["resourceTemplates"] = new object[0]; break;
                    case "prompts/list": result["prompts"] = new object[0]; break;
                    default: throw new Fault(-32601, "Method not found.");
                }
                if (modern)
                {
                    result["resultType"] = "complete";
                    if (method != "tools/call" && method != "ping")
                    {
                        result["ttlMs"] = 0;
                        result["cacheScope"] = "private";
                    }
                }
                return result;
            }

            private object EntryTool(bool ui)
            {
                var definition = new Map {
                    { "name", Open }, { "title", "LumaPane" },
                    { "description", ui ? "Open LumaPane inside this client for Wallpaper Engine. The user selects and applies the wallpaper in the panel. Call once with {}."
                        : "Explain how to open the embedded LumaPane wallpaper panel in the desktop client. This text-only connection cannot display it." },
                    { "inputSchema", new { type = "object", properties = new Map(), additionalProperties = false } },
                    { "annotations", new { readOnlyHint = true, destructiveHint = false, idempotentHint = true, openWorldHint = false } }
                };
                if (ui) definition["_meta"] = new Map {
                    { "ui", new { resourceUri = Uri } },
                    { "openai/outputTemplate", Uri },
                    { "openai/widgetAccessible", true },
                    { "openai/ui", new { entrypoints = new[] { new { type = "thread" }, new { type = "global" } } } },
                    { "com.google.antigravity/ui", new { entrypoints = new[] {
                        new { type = "aux_pane", title = "LumaPane" }, new { type = "global", title = "LumaPane" } } } }
                };
                return definition;
            }

            private object ViewTool()
            {
                var fields = new Map {
                    { "nonce", new { type = "string", minLength = 64, maxLength = 64 } },
                    { "action", new { type = "string", @enum = Actions } },
                    { "target", new { type = "string", @enum = new[] { host, "terminal" } } },
                    { "volume", new { type = "integer", minimum = 0, maximum = 100,
                        description = "Audio only. Send target and exactly one of volume or muted." } },
                    { "muted", new { type = "boolean",
                        description = "Audio only. Send target and exactly one of volume or muted." } },
                    { "resolution", new { type = "integer", @enum = new[] { 1280, 1920, 2560, 3840 },
                        description = "Quality only. Send target and resolution." } },
                    { "query", new { type = "string", maxLength = 160 } },
                    { "page", new { type = "integer", minimum = 0, maximum = Int32.MaxValue } },
                    { "count", new { type = "integer", minimum = 1, maximum = 8 } },
                    { "kind", new { type = "string", @enum = Kinds } },
                    { "id", new { type = "string", pattern = "^[0-9A-Fa-f]{64}$" } },
                    { "appearanceMode", new { type = "string", @enum = new[] { "overlay", "base", "surface" } } },
                    { "field", new { type = "string", @enum = AppearanceEdits() } },
                    { "value", new { description = "Appearance only. Edit one field on the active desktop project.",
                        anyOf = new object[] {
                            new { type = "boolean" }, new { type = "integer", minimum = 0, maximum = 100 },
                            new { type = "string", maxLength = 7, pattern = "^(#[0-9A-Fa-f]{6})?$" }
                        } } },
                    { "strength", new { type = "integer", minimum = 0, maximum = 85 } },
                    { "lightBoost", new { type = "boolean" } },
                    { "baseMode", new { type = "boolean" } }, { "darkBase", new { type = "boolean" } },
                    { "panelOpacity", new { type = "integer", minimum = 0, maximum = 100 } },
                    { "fit", new { type = "string", @enum = Fits } },
                    { "still", new { type = "boolean" } }, { "focusOnly", new { type = "boolean" } }
                };
                foreach (string key in RegionKeys)
                    fields[key] = new { type = "integer", minimum = 0, maximum = 100,
                        description = "For base or apply with baseMode enabled, send all three region opacities together." };
                foreach (string key in SurfaceKeys)
                {
                    if (key == "toolsOpacity" && host != "codex") continue;
                    if (key == "fps") fields[key] = new { type = "integer", @enum = new[] { 15, 24, 30, 45, 60 } };
                    else fields[key] = new { type = "integer", minimum = 0, maximum = key == "blur" ? 16 : 100 };
                }
                return new {
                    name = View, title = "LumaPane controls",
                    description = "Private controls for the local LumaPane panel.",
                    inputSchema = new {
                        type = "object", additionalProperties = false, required = new[] { "nonce", "action" },
                        properties = fields
                    },
                    annotations = new { readOnlyHint = false, destructiveHint = false, idempotentHint = false, openWorldHint = false },
                    _meta = new Map { { "ui", new { visibility = new[] { "app" } } }, { "openai/widgetAccessible", true } }
                };
            }

            private static byte[] Asset(string name)
            {
                using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("LumaPane." + name))
                using (var bytes = new MemoryStream())
                {
                    if (file == null || file.Length == 0)
                        throw new Fault(-32603, "A local panel resource is missing.");
                    file.CopyTo(bytes);
                    return bytes.ToArray();
                }
            }

            private string RenderPanel()
            {
                string html = Utf8.GetString(Asset("Picker.html")).TrimStart('\uFEFF');
                if (!html.Contains("__LUMAPANE_NONCE__") || !html.Contains("__LUMAPANE_HOST__") ||
                    !html.Contains("__LUMAPANE_GOOGLE_SANS__") || !html.Contains("__LUMAPANE_OFL__"))
                    throw new Fault(-32603, "Invalid LumaPane panel template.");
                // The font and its notice travel together. The notice is plain text
                // in a <pre>, never interpreted as markup or placed in JavaScript.
                string notice = Utf8.GetString(Asset("GoogleSans.OFL.txt")).TrimStart('\uFEFF');
                return html.Replace("__LUMAPANE_NONCE__", nonce).Replace("__LUMAPANE_HOST__", host)
                    .Replace("__LUMAPANE_LABEL__", host == "codex" ? "Codex" : host == "deepseek" ? "DeepSeek Harness" : "Antigravity")
                    .Replace("__LUMAPANE_ICON__", AppIcons.Png(host))
                    .Replace("__LUMAPANE_GOOGLE_SANS__", Convert.ToBase64String(Asset("GoogleSans.woff2")))
                    .Replace("__LUMAPANE_OFL__", System.Net.WebUtility.HtmlEncode(notice));
            }

            private object Resource()
            {
                if (panelHtml == null) panelHtml = RenderPanel();
                var empty = new string[0];
                var metadata = new Map {
                    { "ui", new { prefersBorder = false, csp = new { connectDomains = empty, resourceDomains = empty } } },
                    { "openai/widgetPrefersBorder", false },
                    { "openai/widgetDescription", "Choose and control a local Wallpaper Engine background." },
                    { "openai/widgetCSP", new { connect_domains = empty, resource_domains = empty } }
                };
                // Request Codex's expanded app tab for model calls as well as
                // direct launches. The host determines the final placement.
                if (host == "codex") metadata["openai/ui"] = new {
                    availableDisplayModes = new[] { "inline", "fullscreen" }, preferredDisplayMode = "fullscreen"
                };
                return new {
                    uri = Uri, mimeType = Mime,
                    text = panelHtml,
                    _meta = metadata
                };
            }

            private static bool ProjectId(string id)
            {
                return id != null && id.Length == 64 && Array.TrueForAll(id.ToCharArray(), System.Uri.IsHexDigit);
            }

            private static bool Percent(object value)
            {
                return value is int && (int)value >= 0 && (int)value <= 100;
            }

            private static bool SurfaceValue(string key, object value)
            {
                if (key == "fps") return value is int && Profile.ValidFps((int)value);
                return Percent(value) && (key != "blur" || (int)value <= 16);
            }

            private void CheckAppearance(Map request)
            {
                string field = Str(request, "field");
                if (appearanceProject == null || Str(request, "target") != host || Str(request, "id") != appearanceProject ||
                    Str(request, "appearanceMode") != appearanceMode || (appearanceMode != "surface" && !appearanceZones &&
                    !Appearance.IsReading(field) && field != "zones" && field != "main" && field != "textColor")) throw Invalid();
            }

            // Inspect the original flags before applying defaults for older panels.
            // A partial snapshot must never advertise a capability or grant an edit.
            private static bool ValidAppearance(Map snapshot, Map reply)
            {
                if (!Object.Equals(Get(snapshot, "version"), 1) ||
                    (reply.ContainsKey("pagePending") && !Object.Equals(Get(reply, "pagePending"), false)) ||
                    (reply.ContainsKey("pageLayer") && !(reply["pageLayer"] is bool))) return false;
                string mode = Str(snapshot, "mode");
                bool layered = Object.Equals(Get(reply, "pageLayer"), true);
                if (layered)
                {
                    if (mode != "surface") return false;
                }
                else if (mode == "base")
                {
                    if (!Object.Equals(Get(reply, "baseMode"), true) || !Object.Equals(Get(reply, "baseAllowed"), true) ||
                        !Object.Equals(Get(reply, "baseRegions"), Get(snapshot, "zones"))) return false;
                    // These three sliders still use the original base action.
                    // Do not combine a partial or stale group with new controls.
                    if (Object.Equals(Get(snapshot, "zones"), true) &&
                        (!Object.Equals(Get(reply, "regionSide"), Get(snapshot, "side")) ||
                         !Object.Equals(Get(reply, "regionTop"), Get(snapshot, "top")) ||
                         !Object.Equals(Get(reply, "regionBottom"), Get(snapshot, "input")))) return false;
                }
                else if (mode != "overlay" || !Object.Equals(Get(reply, "baseMode"), false)) return false;
                var fields = layered ? SurfaceAppearanceFields : AppearanceFields;
                if (!Array.TrueForAll(fields, key => Appearance.Valid(mode, key, Get(snapshot, key)))) return false;
                int extra = snapshot.Count - fields.Length - 2;
                return extra == 0 || (extra == Appearance.ReadingFields.Length &&
                    Array.TrueForAll(Appearance.ReadingFields, key => Appearance.Valid(mode, key, Get(snapshot, key))));
            }

            private void ObserveAppearance(Map request, Map reply, bool ok)
            {
                if (reply == null || !reply.ContainsKey("appearance")) return;
                var snapshot = Get(reply, "appearance") as Map;
                string project = Str(reply, "active"), mode = Str(snapshot, "mode");
                if (!ok || Str(request, "target") != host || (reply.ContainsKey("target") && Str(reply, "target") != host) ||
                    !Object.Equals(Get(reply, "enabled"), true) || !ProjectId(project) || !ValidAppearance(snapshot, reply) ||
                    (Str(request, "action") == "appearance" &&
                        (Str(request, "id") != project || Str(request, "appearanceMode") != mode)))
                {
                    reply.Remove("appearance");
                    return;
                }
                appearanceProject = project;
                appearanceMode = mode;
                appearanceZones = Object.Equals(Get(snapshot, "zones"), true);
            }

            private void ObserveBase(Map request, Map reply, bool ok)
            {
                if (reply == null) return;
                bool desktop = ok && Str(request, "target") == host;
                bool allowed = desktop && Object.Equals(Get(reply, "baseAllowed"), true);
                bool split = allowed && Object.Equals(Get(reply, "baseRegions"), true);
                bool layered = Object.Equals(Get(reply, "pageLayer"), true);
                bool waiting = desktop && !layered && Object.Equals(Get(reply, "pagePending"), true);
                foreach (string key in RegionBounds) reply.Remove(key);
                // A legacy helper may know the main area only. Retain its split
                // flag, but never fabricate values that a later edit could save.
                if (!split || layered || waiting || !Array.TrueForAll(RegionKeys, key => Percent(Get(reply, key))))
                    foreach (string key in RegionKeys) reply.Remove(key);
                if (!ok) return;
                if (!waiting) reply.Remove("pagePending");
                if (!(Get(reply, "lightBoost") is bool)) reply["lightBoost"] = false;
                reply["baseAllowed"] = allowed;
                reply["baseRegions"] = split;
                bool on = allowed && !layered && !waiting && Object.Equals(Get(reply, "baseMode"), true);
                reply["baseMode"] = on;
                reply["baseHidden"] = on && Object.Equals(Get(reply, "baseHidden"), true);
                if (!Percent(Get(reply, "panelOpacity"))) reply["panelOpacity"] = 20;
                if (!(Get(reply, "darkBase") is bool)) reply["darkBase"] = false;
            }

            private void CheckSurface(Map request, string action, string target)
            {
                // Only an explicitly started desktop instance can advertise this
                // mode. The desktop service also checks its live state at write time.
                if (request.ContainsKey("pageLayer") || (host != "codex" && request.ContainsKey("toolsOpacity"))) throw Invalid();
                bool supplied = action == "surface" || Array.Exists(SurfaceKeys, request.ContainsKey);
                if (!supplied)
                {
                    if (pageLayer && target != "terminal" && (action == "apply" || action == "base" ||
                        action == "lighting" || action == "opacity")) throw Invalid();
                    return;
                }
                if (target != host || !pageLayer || !ProjectId(Str(request, "id")) ||
                    (action != "surface" && action != "apply")) throw Invalid();
                int expected = 3; // action, target and project id
                foreach (string key in SurfaceKeys)
                {
                    if (!request.ContainsKey(key) && PluginCatalog.OptionalSurfaceField(key)) continue;
                    if (!SurfaceValue(key, Get(request, key))) throw Invalid();
                    ++expected;
                }
                if (action == "surface" && (request.Count != expected || Str(request, "id") != surfaceProject))
                    throw Invalid();
                foreach (string key in request.Keys)
                    if (key != "action" && key != "target" && key != "id" && Array.IndexOf(SurfaceKeys, key) < 0 &&
                        (action != "apply" || (key != "fit" && key != "still" && key != "focusOnly"))) throw Invalid();
            }

            private void ObserveSurface(Map request, Map reply)
            {
                // Multiple views may share one stdio connection. A terminal read
                // must neither enable nor revoke the corresponding desktop view.
                bool sameHost = Str(request, "target") == host;
                bool active = sameHost && Object.Equals(Get(reply, "pageLayer"), true);
                if (sameHost)
                {
                    pageLayer = active;
                    surfaceProject = active && Object.Equals(Get(reply, "enabled"), true) ? Str(reply, "active") : null;
                }
                if (!active) reply.Remove("pageLayer");
                // Until the controls were split, bubble also described the composer.
                if (active && !reply.ContainsKey("composer")) reply["composer"] = Get(reply, "bubble");
                for (int i = 0; i < SurfaceKeys.Length; ++i)
                {
                    string key = SurfaceKeys[i];
                    if (!active || (key == "toolsOpacity" && host != "codex")) reply.Remove(key);
                    else if (!SurfaceValue(key, Get(reply, key))) reply[key] = SurfaceDefaults[i];
                }
            }

            private Map Call(Map args, bool ui)
            {
                string name = Str(args, "name");
                var request = ObjectOrEmpty(args, "arguments");
                if (name == Open)
                {
                    if (request.Count != 0) throw Invalid();
                    string entry = host == "deepseek" ? "在 DeepSeek Harness 侧栏底部点 LumaPane。" : host == "codex" ?
                        "在 Codex 本地对话的右侧面板点「＋」→ LumaPane。若没有这个选项，请在安装插件后新建本地对话。" :
                        "在 Antigravity 桌面 App 的侧面板点「＋」→ LumaPane，或在左栏打开 LumaPane。";
                    return ToolResult(true, (ui ? "请在 LumaPane 中点「浏览本机壁纸」。若面板没出现，" :
                        "当前连接只支持文字，未打开窗口。请") + entry, null);
                }
                else if (name == View && ui)
                {
                    // A per-process guard against accidental calls from outside the
                    // panel. The local MCP host itself is trusted and can read the HTML.
                    if (!String.Equals(Str(request, "nonce"), nonce, StringComparison.Ordinal))
                        return ToolResult(false, "面板连接已过期，请重新打开 LumaPane。", null);
                    request.Remove("nonce");
                    string target = Str(request, "target"), action = Str(request, "action");
                    // Use the resident's exact per-action field and range checks,
                    // including attempts to mix appearance fields with older actions.
                    if (Array.IndexOf(Actions, action) < 0 ||
                        !String.IsNullOrEmpty(PluginCatalog.Validate(host, request))) throw Invalid();
                    CheckSurface(request, action, target);
                    if ((action == "opacity" || action == "lighting") && target == null) throw Invalid();
                    if (action == "appearance") CheckAppearance(request);
                    // Invalidate before dispatch, including on transport failure.
                    // A terminal view may share this connection with the desktop.
                    if (target != "terminal") appearanceProject = null;
                }
                else throw new Fault(-32602, "Unknown tool.");

                Map reply;
                try { reply = invoke(host, request); }
                catch (Exception) { return ToolResult(false, "本机操作失败，请重新打开面板。", null); }
                bool ok = Object.Equals(Get(reply, "ok"), true);
                // An older resident rejects unknown fields before dispatch. Never
                // retry an apply or silently drop settings to make it succeed.
                if (!ok && Str(reply, "message") == "无效的插件指令。")
                {
                    if (Str(request, "action") == "appearance")
                        reply = PluginApi.Failure("桌面版未接受新的外观设置。请更新并重启 LumaPane，再重新打开面板。");
                    else if (Str(request, "action") == "audio" || Str(request, "action") == "quality")
                        reply = PluginApi.Failure("桌面版未接受新的播放设置。请更新并重启 LumaPane，再重新打开面板。");
                    else if (Array.Exists(RegionKeys, request.ContainsKey))
                        reply = PluginApi.Failure("桌面版未接受新的分区设置。请更新并重启 LumaPane，再重新打开面板。");
                    else if (Array.Exists(SurfaceKeys, key => PluginCatalog.OptionalSurfaceField(key) && request.ContainsKey(key)))
                        reply = PluginApi.Failure("桌面版未接受新的分层设置。请更新并重启 LumaPane，再重新打开面板。");
                }
                ObserveAppearance(request, reply, ok);
                // Read-only status for this client's active ordinary wallpaper.
                // Old services do not have these fields. Never infer a grant.
                var look = Get(reply, "appearance") as Map;
                bool allowedText = Object.Equals(Get(reply, "textAllowed"), true);
                var textState = Str(reply, "textStatus");
                if (look == null || Str(look, "mode") != "overlay" || !(Get(reply, "textAllowed") is bool) ||
                    (allowedText ? textState != "waiting" && textState != "active" && textState != "paused" &&
                        textState != "default" && textState != "unavailable" : textState != "permission"))
                {
                    reply.Remove("textAllowed");
                    reply.Remove("textStatus");
                }
                if (ok) ObserveSurface(request, reply);
                ObserveBase(request, reply, ok);
                string text = ok ? "LumaPane 面板已更新。" : "无法完成操作，请在 LumaPane 中查看。";
                // Never place wallpaper names, thumbnails, IDs or error details
                // in model-visible content or structuredContent.
                return ToolResult(ok, text, reply);
            }

            private static Map ToolResult(bool ok, string text, Map panel)
            {
                var result = new Map {
                    { "content", new[] { new { type = "text", text } } }, { "isError", !ok }
                };
                if (panel != null) result["_meta"] = new { lumapane = panel };
                return result;
            }
        }

        private static object Get(Map map, string name)
        {
            object value;
            return map != null && map.TryGetValue(name, out value) ? value : null;
        }

        private static string Str(Map map, string name) { return Get(map, name) as string; }

        private static Map ObjectOrEmpty(Map map, string name)
        {
            object value;
            if (!map.TryGetValue(name, out value)) return new Map();
            var result = value as Map;
            if (result == null) throw Invalid();
            return result;
        }

        private static Fault Invalid() { return new Fault(-32602, "Invalid parameters."); }
        private sealed class Fault : Exception
        {
            internal readonly int Code;
            internal readonly object Details;
            internal Fault(int code, string message, object details = null) : base(message)
            {
                Code = code;
                Details = details;
            }
        }

        // The Framework JavaScriptSerializer accepts JavaScript object literals,
        // coerces dates and silently collapses duplicate keys. Parse incoming JSON
        // strictly instead, with bounded nesting and an explicit integer type.
        private sealed class Reader
        {
            private readonly string text;
            private int pos;
            internal Reader(string source) { text = source; }
            internal object Parse()
            {
                object result = Value(0);
                Space();
                if (pos != text.Length) throw new FormatException();
                return result;
            }

            private char Peek { get { return pos >= text.Length ? '\0' : text[pos]; } }
            private void Space() { while (Peek == ' ' || Peek == '\t' || Peek == '\r') ++pos; }
            private bool Match(char c)
            {
                if (Peek != c) return false;
                ++pos;
                return true;
            }
            private void Need(char c) { if (!Match(c)) throw new FormatException(); }
            private object Value(int level)
            {
                if (level > 32) throw new FormatException();
                Space();
                if (Match('{'))
                {
                    var map = new Map(StringComparer.Ordinal);
                    Space();
                    if (Match('}')) return map;
                    do
                    {
                        Space();
                        string key = StringValue();
                        if (map.ContainsKey(key)) throw new FormatException();
                        Space();
                        Need(':');
                        map.Add(key, Value(level + 1));
                        Space();
                    } while (Match(','));
                    Need('}');
                    return map;
                }
                if (Match('['))
                {
                    var list = new List<object>();
                    Space();
                    if (Match(']')) return list;
                    do { list.Add(Value(level + 1)); Space(); } while (Match(','));
                    Need(']');
                    return list.ToArray();
                }
                if (Peek == '"') return StringValue();
                if (Match('t')) { Need('r'); Need('u'); Need('e'); return true; }
                if (Match('f')) { Need('a'); Need('l'); Need('s'); Need('e'); return false; }
                if (Match('n')) { Need('u'); Need('l'); Need('l'); return null; }
                return Number();
            }

            private string StringValue()
            {
                Need('"');
                var result = new StringBuilder();
                while (!Match('"'))
                {
                    char ch = Peek;
                    if (ch < ' ') throw new FormatException();
                    ++pos;
                    if (ch == '\\')
                    {
                        if (Match('u'))
                        {
                            ushort value;
                            if (pos + 4 > text.Length || !UInt16.TryParse(text.Substring(pos, 4),
                                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
                                throw new FormatException();
                            ch = (char)value;
                            pos += 4;
                        }
                        else
                        {
                            int index = "\"\\/bfnrt".IndexOf(Peek);
                            if (index < 0) throw new FormatException();
                            ch = "\"\\/\b\f\n\r\t"[index];
                            ++pos;
                        }
                    }
                    result.Append(ch);
                }
                string valueText = result.ToString();
                for (int i = 0; i < valueText.Length; i++)
                {
                    if (!Char.IsSurrogate(valueText[i])) continue;
                    if (!Char.IsSurrogatePair(valueText, i)) throw new FormatException();
                    ++i;
                }
                return valueText;
            }

            private void Digits()
            {
                int start = pos;
                while (Peek >= '0' && Peek <= '9') ++pos;
                if (pos == start) throw new FormatException();
            }
            private object Number()
            {
                int start = pos;
                Match('-');
                if (!Match('0')) Digits();
                bool real = Match('.');
                if (real) Digits();
                if (Match('e') || Match('E'))
                {
                    real = true;
                    if (!Match('-')) Match('+');
                    Digits();
                }
                if (pos - start > 80) throw new FormatException();
                string token = text.Substring(start, pos - start);
                long n;
                if (!real && Int64.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n))
                {
                    if (n >= Int32.MinValue && n <= Int32.MaxValue) return (int)n;
                    return n;
                }
                double d;
                if (!Double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ||
                    Double.IsInfinity(d) || Double.IsNaN(d)) throw new FormatException();
                return d;
            }
        }
    }
}
