using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Data = System.Collections.Generic.Dictionary<string, object>;

namespace LumaPane.Tests
{
    // Temporary projects only. No real profile, renderer, client or control channel.
    internal static class PluginCatalogTests
    {
        private const string Private = "PrivateFolder_71359";
        private static readonly string Id = new string('A', 64);

        private static void Check(bool ok, string text)
        {
            if (!ok) throw new InvalidOperationException("Plugin catalog: " + text);
        }

        private static Data Request(string action, params object[] fields)
        {
            var data = new Data { { "action", action } };
            for (int i = 0; i < fields.Length; i += 2) data[(string)fields[i]] = fields[i + 1];
            return data;
        }

        private static void Validation()
        {
            foreach (string host in new[] { "codex", "claude", "antigravity" })
            {
                foreach (string action in new[] { "library", "status", "clear", "pause", "resume", "open", "apply", "favorite", "opacity" })
                {
                    var req = Request(action);
                    if (action == "opacity") req["strength"] = 0;
                    if (action == "apply" || action == "favorite" || action == "opacity")
                    {
                        Check(PluginCatalog.Validate(host, req).Length > 0, "missing id");
                        req["id"] = Id;
                    }
                    Check(PluginCatalog.Validate(host, req) == "", "default host " + action);
                    foreach (object option in new object[] { false, true, 0, "true", null })
                    {
                        req["thumbnails"] = option;
                        bool allowed = host == "claude" && action == "library" && option is bool;
                        Check((PluginCatalog.Validate(host, req) == "") == allowed, "thumbnail option scope");
                    }
                    req.Remove("thumbnails");
                    foreach (string target in new[] { host, "terminal" })
                    {
                        req["target"] = target;
                        Check(PluginCatalog.Validate(host, req) == "", "own host or terminal " + action);
                    }
                    foreach (string other in new[] { null, "all", "Codex", "codex", "claude", "antigravity", "terminal " })
                    {
                        if (other == host) continue;
                        req["target"] = other;
                        Check(PluginCatalog.Validate(host, req).Length > 0, "cross-client " + action);
                    }
                }
            }
            foreach (string host in new[] { null, "terminal", "codex ", "claude-code", "all", "" })
                Check(PluginCatalog.Validate(host, Request("status")).Length > 0, "unknown host");
            foreach (string fit in new[] { "cover", "contain", "stretch" })
                Check(PluginCatalog.Validate("claude", Request("apply", "id", Id, "fit", fit,
                    "strength", 65, "focusOnly", true, "still", false)) == "", "valid fit");
            foreach (string action in new[] { "opacity", "apply" })
            {
                foreach (int strength in new[] { 0, 1, 65, 66, 85 })
                    Check(PluginCatalog.Validate("claude", Request(action, "id", Id.ToLowerInvariant(),
                        "strength", strength)) == "", "valid strength");
                foreach (object strength in new object[] { -1, 86, 1L, 2.0, "5", true, null })
                    Check(PluginCatalog.Validate("antigravity", Request(action, "id", Id, "strength", strength)) != "",
                        "invalid strength or type");
            }
            foreach (string kind in new[] { "all", "web", "video", "scene", "preset", "desktop", "star" })
                Check(PluginCatalog.Validate("codex", Request("library", "query", new string('海', 160),
                    "kind", kind, "count", 1, "page", 0)) == "", "valid filter");
            Check(PluginCatalog.Validate("claude", Request("lighting", "id", Id, "target", "claude", "lightBoost", true)) == "", "light boost enabled");
            Check(PluginCatalog.Validate("antigravity", Request("lighting", "id", Id, "target", "terminal", "lightBoost", false)) == "", "light boost disabled");
            Check(PluginCatalog.Validate("codex", Request("apply", "id", Id, "lightBoost", true)) == "", "light boost at apply");
            foreach (var invalid in new[] {
                Request("lighting", "target", "codex", "id", Id),
                Request("lighting", "target", "codex", "lightBoost", true),
                Request("lighting", "id", Id, "lightBoost", false),
                Request("lighting", "target", "claude", "id", Id, "lightBoost", true),
                Request("lighting", "target", "codex", "id", Id, "lightBoost", "true"),
                Request("lighting", "target", "codex", "id", Id, "lightBoost", false, "strength", 36),
                Request("opacity", "id", Id, "strength", 32, "lightBoost", false),
                Request("apply", "id", Id, "lightBoost", 1),
                null, new Data(), Request("OPEN"), Request("exec"), Request("status", "Target", "codex"),
                Request("open", "project", Private), Request("clear", "id", Id), Request("pause", "still", true),
                Request("status", "page", 0), Request("favorite", "id", Id, "fit", "cover"),
                Request("apply", "id", Id, "fit", "none"), Request("opacity", "id", Id),
                Request("opacity", "id", new string('x', 64), "strength", 30),
                Request("opacity", "id", new string('A', 63), "strength", 30),
                Request("opacity", "id", Id, "strength", 35, "still", true),
                Request("opacity", "id", Id, "strength", 35, "focusOnly", false),
                Request("opacity", "id", Id, "strength", 35, "fit", "cover"),
                Request("opacity", "id", Id, "strength", 35, "page", 0),
                Request("apply", "id", Id, "still", "true"), Request("apply", "id", Id, "focusOnly", 1),
                Request("apply", "id", new string('F', 63)), Request("apply", "id", new string('Z', 64)),
                Request("favorite", "id", Private), Request("library", "count", 0), Request("library", "count", 9),
                Request("library", "page", -1), Request("library", "page", 1L), Request("library", "count", "2"),
                Request("library", "kind", "application"), Request("library", "query", new string('z', 161)),
                Request("library", "query", "line\nbreak"), Request("library", "query", "\uDC01"),
                Request("library", "query", new Data()), Request("library", "query", null)
            })
            {
                string reason = PluginCatalog.Validate("codex", invalid);
                Check(!String.IsNullOrEmpty(reason) && !reason.Contains(Private), "rejected request with safe message");
                var reply = PluginCatalog.Query("codex", invalid, new Preferences(), new Library());
                Check(!(bool)reply["ok"] && !reply.ContainsKey("items"), "invalid request returned no data");
            }
        }

        internal static void Run()
        {
            Validation();
            PlaybackOptions();
            BaseOptions();
            SurfaceOptions();
            Cache();
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = Private + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(temp + "\\", name));
            Directory.CreateDirectory(root);
            try { QueryFixtures(root); }
            finally
            {
                if (Directory.Exists(root) && Path.GetDirectoryName(root).TrimEnd('\\') == temp &&
                    Path.GetFileName(root) == name && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }

        private static void PlaybackOptions()
        {
            foreach (string host in new[] { "codex", "antigravity", "claude" })
            {
                foreach (string target in new[] { host, "terminal" })
                {
                    foreach (int volume in Enumerable.Range(0, 101))
                        Check(PluginCatalog.Validate(host, Request("audio", "target", target, "volume", volume)) == "",
                            "valid playback volume " + target);
                    foreach (bool muted in new[] { false, true })
                        Check(PluginCatalog.Validate(host, Request("audio", "target", target, "muted", muted)) == "",
                            "mute and unmute " + target);
                    foreach (int width in new[] { 1280, 1920, 2560, 3840 })
                        Check(PluginCatalog.Validate(host, Request("quality", "target", target, "resolution", width)) == "",
                            "supported playback resolution " + target);
                }
                foreach (var field in new Data { { "volume", 0 }, { "muted", false }, { "resolution", 1920 } })
                {
                    string action = field.Key == "resolution" ? "quality" : "audio";
                    var request = Request(action, field.Key, field.Value);
                    Check(PluginCatalog.Validate(host, request) != "", "playback requires explicit target");
                    foreach (object target in new object[] { null, "", 0, "terminal ", "codex", "antigravity", "claude" })
                        if (!Object.Equals(target, host))
                            Check(PluginCatalog.Validate(host, new Data(request) { { "target", target } }) != "",
                                "no cross-client playback changes");
                    request["target"] = host;
                    foreach (string key in new[] { "id", "muted", "volume", "resolution", "baseMode", "shade", "fit",
                        "fps", "playbackSupported", "audioStatus", "nonce", "unknown" })
                        if (key != field.Key)
                            Check(PluginCatalog.Validate(host, new Data(request) { { key, key == "id" ? Id : null } }) != "",
                                "no extra playback field " + key);
                    request["action"] = action == "audio" ? "quality" : "audio";
                    Check(PluginCatalog.Validate(host, request) != "", "playback option bound to correct action");
                    foreach (var other in new[] { Request("status"), Request("library"), Request("apply", "id", Id),
                        Request("pause"), Request("resume"), Request("favorite", "id", Id), Request("clear"), Request("open"),
                        Request("opacity", "id", Id, "strength", 10), Request("lighting", "id", Id, "target", host, "lightBoost", true),
                        Request("base", "target", host, "id", Id, "baseMode", true, "panelOpacity", 20, "darkBase", false) })
                        Check(PluginCatalog.Validate(host, new Data(other) { { field.Key, field.Value } }) != "",
                            "no playback fields on " + other["action"]);
                }
                foreach (string action in new[] { "audio", "quality" })
                    Check(PluginCatalog.Validate(host, Request(action, "target", host)) != "", "missing playback setting");
                foreach (object volume in new object[] { null, -1, 101, false, "0", 0L, 50.0, 0.1m })
                    Check(PluginCatalog.Validate(host, Request("audio", "target", host, "volume", volume)) != "", "strict volume");
                foreach (object muted in new object[] { null, 0, 1, "false", "true", 1.0 })
                    Check(PluginCatalog.Validate(host, Request("audio", "target", host, "muted", muted)) != "", "strict mute");
                foreach (object width in new object[] { null, 0, 1080, 1440, 2048, 3841, true, "1920", 1280L, 2560.0 })
                    Check(PluginCatalog.Validate(host, Request("quality", "target", host, "resolution", width)) != "",
                        "strict playback resolution");
            }
        }

        private static void BaseOptions()
        {
            foreach (var host in new[] { "codex", "antigravity", "claude" })
            foreach (var action in new[] { "base", "apply" })
            {
                var valid = Request(action, "target", host, "id", Id, "baseMode", true, "panelOpacity", 0, "darkBase", false);
                Check(PluginCatalog.Validate(host, valid) == "", "desktop base options");
                RegionOptions(host, valid);
                foreach (string key in new[] { "baseRegions", "regionSide", "regionTop", "regionBottom",
                    "sidePercent", "topPercent", "bottomPercent" })
                    Check(PluginCatalog.Validate(host, new Data(valid) { { key, key == "baseRegions" ? (object)true : 20 } }) != "",
                        "reject a geometry change or incomplete group " + key);
                valid["baseMode"] = false;
                valid["darkBase"] = true;
                valid["panelOpacity"] = 100;
                Check(PluginCatalog.Validate(host, valid) == "", "desktop base options off");
                foreach (string key in new[] { "target", "id", "baseMode", "panelOpacity", "darkBase" })
                {
                    var partial = new Data(valid);
                    partial.Remove(key);
                    Check((PluginCatalog.Validate(host, partial) == "") == (action == "apply" && key == "target"),
                        "required base field " + key);
                }
                foreach (var target in new[] { "terminal", host == "codex" ? "claude" : "codex" })
                {
                    var invalid = new Data(valid);
                    invalid["target"] = target;
                    Check(PluginCatalog.Validate(host, invalid) != "", "base target isolation");
                }
                foreach (object value in new object[] { -1, 101, 20.0, 1L, true, "0", null })
                {
                    var invalid = new Data(valid);
                    invalid["panelOpacity"] = value;
                    Check(PluginCatalog.Validate(host, invalid) != "", "strict panel opacity");
                }
                foreach (var key in new[] { "baseMode", "darkBase", "baseAllowed", "id" })
                {
                    var invalid = new Data(valid);
                    invalid[key] = key == "baseAllowed" ? (object)true : "false";
                    Check(PluginCatalog.Validate(host, invalid) != "", "invalid or read-only base field " + key);
                }
                foreach (var pair in new Data { { "lightBoost", true }, { "still", false }, { "focusOnly", true },
                    { "strength", 45 }, { "fit", "cover" } })
                {
                    var request = new Data(valid) { { pair.Key, pair.Value } };
                    Check((PluginCatalog.Validate(host, request) == "") == (action == "apply"), "apply-only option " + pair.Key);
                }
            }
            foreach (var key in new[] { "baseMode", "panelOpacity", "darkBase" })
                Check(PluginCatalog.Validate("codex", Request("apply", "id", Id, key, key == "panelOpacity" ? (object)20 : false)) != "",
                    "single field rejected on apply");
            Check(PluginCatalog.Validate("codex", Request("base", "target", "codex", "id", Id)) != "", "base requires full group");
            Check(PluginCatalog.Validate("codex", Request("status", "baseAllowed", false)) != "", "permission is read-only");
            Check(PluginCatalog.Validate("codex", Request("status", "baseRegions", false)) != "", "regions are read-only");
            var regions = new Profile { BaseMode = true, BaseAllowed = true, PanelOpacity = 100, BaseRegions = true,
                SidePercent = 25, RegionSide = 20, RegionTop = 100, RegionBottom = 100 };
            Check(PluginApi.BaseMessage(regions).Contains("主区底色不透明度 100%") &&
                !PluginApi.BaseMessage(regions).Contains("已显示原界面"), "an opaque main area can still have visible regions");
            regions.RegionSide = 100;
            Check(!regions.Hidden, "visible footer independent of input");
            regions.RegionFooter = 100;
            Check(PluginApi.BaseMessage(regions).Contains("已显示原界面"), "all regions opaque");
            Check(PluginCatalog.Validate("codex", Request("library", "baseMode", true, "panelOpacity", 10, "darkBase", false)) != "",
                "base group forbidden on library");
        }

        private static void RegionOptions(string host, Data basic)
        {
            string[] fields = { "regionSide", "regionTop", "regionBottom" };
            var request = new Data(basic) { { "regionSide", 0 }, { "regionTop", 100 }, { "regionBottom", 33 } };
            Check(PluginCatalog.Validate(host, request) == "", "full region group");
            foreach (string key in fields.Concat(new[] { "target", "id", "darkBase", "baseMode", "panelOpacity" }))
            {
                var partial = new Data(request);
                partial.Remove(key);
                Check(PluginCatalog.Validate(host, partial) != "", "missing region input " + key);
            }
            foreach (string key in fields)
            foreach (object value in new object[] { -1, 101, "23", 42.0, true, null })
            {
                var invalid = new Data(request);
                invalid[key] = value;
                Check(PluginCatalog.Validate(host, invalid) != "", "invalid region opacity " + key);
            }
            foreach (string key in new[] { "baseRegions", "baseAllowed", "fastBase", "sidePercent", "topPercent", "bottomPercent" })
                Check(PluginCatalog.Validate(host, new Data(request) { { key, 1 } }) != "", "no external region permissions or geometry");
            foreach (var pair in new Data { { "target", "terminal" }, { "baseMode", false }, { "action", "status" } })
            {
                var invalid = new Data(request);
                invalid[pair.Key] = pair.Value;
                Check(PluginCatalog.Validate(host, invalid) != "", "region scope " + pair.Key);
            }

            var prefs = new Preferences();
            var p = prefs.Profiles[host];
            var lib = new Library();
            Func<Data> status = () => PluginCatalog.Query(host, Request("status", "target", host), prefs, lib);
            foreach (var grant in new[] { false, true })
            foreach (var split in new[] { true, false })
            {
                p.BaseAllowed = grant;
                p.BaseRegions = split;
                if (grant && split) continue;
                var reply = status();
                Check(!fields.Any(reply.ContainsKey) && PluginApi.AppearanceError(p, false, request).Length != 0,
                    "regions require an explicit grant and local mode");
                bool denied = false;
                try { PluginApi.SetBaseLook(p, request); }
                catch (InvalidOperationException) { denied = true; }
                Check(denied && !p.BaseMode && p.RegionSide == 56 && p.PanelOpacity == 20,
                    "revocation is checked before mutating a profile");
            }
            p.BaseAllowed = p.BaseRegions = true;
            p.SidePercent = 30;
            Check(fields.All(status().ContainsKey) && PluginApi.AppearanceError(p, false, request).Length == 0,
                "advertise region controls when authorized");
            PluginApi.SetBaseLook(p, request);
            Check(p.UseBase && p.PanelOpacity == 0 && p.RegionSide == 0 && p.RegionTop == 100 &&
                p.RegionBottom == 33 && p.SidePercent == 30 && !p.FastBase, "independent settings, same geometry");
            foreach (string key in fields) Check((int)status()[key] == (int)request[key], "region echo " + key);
            var legacy = new Data(basic);
            legacy["panelOpacity"] = 100;
            PluginApi.SetBaseLook(p, legacy);
            Check(!p.Hidden && p.PanelOpacity == 100 && p.RegionSide == 0 && p.RegionTop == 100 &&
                p.RegionBottom == 33, "legacy main-area update preserves regions");
            var opaque = new Data(legacy) { { "regionSide", 100 }, { "regionTop", 100 }, { "regionBottom", 100 } };
            PluginApi.SetBaseLook(p, opaque);
            Check(!p.Hidden && !(bool)status()["baseHidden"], "legacy opaque group preserves independent footer");
            Appearance.Set(p, "base", "footer", 100);
            Check(p.Hidden && (bool)status()["baseHidden"], "opaque group releases the source");
            var bad = new Data(request);
            bad["regionBottom"] = 101;
            bool refused = false;
            try { PluginApi.SetBaseLook(p, bad); }
            catch (ArgumentException) { refused = true; }
            Check(refused && p.Hidden && p.PanelOpacity == 100, "invalid update has no partial effect");
            p.PageOnly = host != "claude";
            if (p.PageOnly) Check(!fields.Any(status().ContainsKey) && PluginApi.AppearanceError(p, false, request).Length != 0,
                "no base updates while waiting for layers");
        }

        private static void SurfaceOptions()
        {
            SurfaceClient("codex", "antigravity");
            SurfaceClient("antigravity", "codex");
        }

        private static void SurfaceClient(string host, string other)
        {
            bool codex = host == "codex";
            string[] fields = { "shade", "area", "sidebar", "bubble", "blur" };
            foreach (string action in new[] { "surface", "apply" })
            {
                var valid = Request(action, "target", host, "id", Id, "shade", 0, "area", 100,
                    "sidebar", 56, "bubble", 54, "blur", 16);
                Check(PluginCatalog.Validate(host, valid) == "", host + " surface options");
                var saved = new Profile { PageFps = 45, Composer = 87, Topbar = 67, ToolsOpacity = 32 };
                PluginApi.SetLook(saved, valid);
                Check(saved.PageFps == 45 && saved.Blur == 16 && saved.Composer == 54 && saved.Topbar == 67 &&
                    saved.ToolsOpacity == 32, "legacy settings couple bubble and composer and preserve omitted controls");
                foreach (bool withComposer in new[] { false, true })
                foreach (bool withTopbar in new[] { false, true })
                foreach (bool withFps in new[] { false, true })
                foreach (bool withTools in new[] { false, true })
                {
                    var options = new Data(valid);
                    options["bubble"] = 76;
                    if (withComposer) options["composer"] = 0;
                    if (withTopbar) options["topbar"] = 100;
                    if (withFps) options["fps"] = 24;
                    if (withTools) options["toolsOpacity"] = 29;
                    if (withTools && !codex)
                    {
                        Check(PluginCatalog.Validate(host, options) != "", "only Codex has a tools panel");
                        continue;
                    }
                    Check(PluginCatalog.Validate(host, options) == "", "independent optional controls");
                    var prior = new Profile { PageFps = 45, Composer = 33, Topbar = 67, ToolsOpacity = 32 };
                    PluginApi.SetLook(prior, options);
                    Check(prior.Bubble == 76 && prior.Composer == (withComposer ? 0 : 76) && prior.ToolsOpacity == (withTools ? 29 : 32) &&
                        prior.Topbar == (withTopbar ? 100 : 67) && prior.PageFps == (withFps ? 24 : 45),
                        "only supplied controls override legacy behavior");
                }
                foreach (int fps in new[] { 15, 24, 30, 45, 60 })
                {
                    var capped = new Data(valid) { { "fps", fps } };
                    Check(PluginCatalog.Validate(host, capped) == "", "supported frame cap");
                    PluginApi.SetLook(saved, capped);
                    Check(saved.PageFps == fps, "frame cap applied");
                }
                foreach (object fps in new object[] { -1, 0, 14, 16, 25, 46, 59, 61, 120, Int32.MaxValue,
                    "30", true, 30.0, 30L, null })
                {
                    var bad = new Data(valid) { { "fps", fps } };
                    Check(PluginCatalog.Validate(host, bad) != "", "unsupported frame cap or type");
                    bool refused = false;
                    bad["shade"] = 32;
                    try { PluginApi.SetLook(saved, bad); }
                    catch (ArgumentException) { refused = true; }
                    Check(refused && saved.PageFps == 60 && saved.Shade == 0, "invalid frame cap cannot partially update appearance");
                }
                Check(PluginCatalog.Validate(host, Request(action, "target", host, "id", Id, "fps", 60)) != "",
                    "frame cap alone cannot bypass surface settings");
                valid["fps"] = 60;
                valid["composer"] = 70;
                valid["topbar"] = 12;
                if (codex) valid["toolsOpacity"] = 90;
                foreach (var key in fields.Concat(new[] { "target", "id" }))
                {
                    var partial = new Data(valid);
                    partial.Remove(key);
                    Check(PluginCatalog.Validate(host, partial) != "", "surface requires " + key);
                }
                foreach (var key in fields.Concat(new[] { "composer", "topbar", "toolsOpacity" }))
                {
                    int max = key == "blur" ? 16 : 100;
                    foreach (object value in new object[] { 0, max, -1, max + 1, "2", true, 1.0, 1L, null })
                    {
                        var test = new Data(valid);
                        test[key] = value;
                        bool ok = value is int && ((int)value == 0 || (int)value == max);
                        Check((PluginCatalog.Validate(host, test) == "") == (ok && (key != "toolsOpacity" || codex)),
                            "surface scope, range and type " + key);
                        if (!ok && (key == "composer" || key == "topbar" || key == "toolsOpacity"))
                        {
                            bool refused = false;
                            test["shade"] = 13;
                            try { PluginApi.SetLook(saved, test); }
                            catch (ArgumentException) { refused = true; }
                            Check(refused && saved.Shade == 0 && saved.Composer == 54 && saved.Topbar == 67 && saved.ToolsOpacity == 32,
                                "invalid optional opacity cannot partially update appearance");
                        }
                    }
                }
                foreach (string target in new[] { "terminal", "claude", other })
                {
                    var test = new Data(valid);
                    test["target"] = target;
                    Check(PluginCatalog.Validate(host, test) != "" && PluginCatalog.Validate("claude", test) != "",
                        "surface target isolation");
                }
                foreach (bool enabled in new[] { false, true })
                {
                    Check(PluginCatalog.Validate(host, new Data(valid) { { "pageLayer", enabled } }) != "",
                        "page layer cannot be toggled remotely");
                    Check(PluginCatalog.Validate(host, new Data(valid) { { "strength", enabled ? 85 : 0 } }) != "" &&
                        PluginCatalog.Validate(host, new Data(valid) { { "lightBoost", enabled } }) != "",
                        "surface cannot modify overlay opacity or light boost");
                    Check(PluginCatalog.Validate(host, new Data(valid) {
                        { "baseMode", enabled }, { "panelOpacity", 20 }, { "darkBase", false }
                    }) != "", "surface and base cannot be combined");
                }
                Check((PluginCatalog.Validate(host, new Data(valid) {
                    { "fit", "cover" }, { "still", false }, { "focusOnly", true }
                }) == "") == (action == "apply"), "surface accepts playback options only at apply");
                valid["id"] = new string('G', 64);
                Check(PluginCatalog.Validate(host, valid) != "", "surface id");
            }
            Check(PluginCatalog.Validate(host, Request("surface", "id", Id, "target", host)) != "", "empty surface");
            Check(PluginCatalog.Validate(host, Request("library", "shade", 28)) != "", "surface scope");
            foreach (string action in new[] { "library", "status", "clear", "open", "pause", "resume", "favorite" })
            foreach (string key in new[] { "fps", "composer", "topbar", "toolsOpacity" })
            {
                var bad = Request(action, "target", host, key, 45);
                if (action == "favorite") bad["id"] = Id;
                Check(PluginCatalog.Validate(host, bad) != "", "optional control scope " + action);
            }
            var settings = new Preferences();
            var lib = new Library();
            var keys = fields.Concat(new[] { "pageLayer", "fps", "composer", "topbar" }).ToArray();
            settings.Profiles[other].PageLayer = true;
            settings.Profiles[other].Shade = 77;
            settings.Profiles[other].PageFps = 24;
            var ordinary = PluginCatalog.Query(host, Request("status"), settings, lib);
            Check((bool)ordinary["ok"] && !keys.Any(ordinary.ContainsKey) && !ordinary.ContainsKey("toolsOpacity") &&
                !ordinary.ContainsKey("pagePending"),
                "other session cannot enable page layer");
            var profile = settings.Profiles[host];
            profile.PageOnly = true;
            profile.PageLayer = true;
            foreach (var app in new[] { "claude", "terminal" })
            {
                settings.Profiles[app].PageOnly = true;
                var status = PluginCatalog.Query(app == "terminal" ? host : app, Request("status", "target", app), settings, lib);
                Check(!status.ContainsKey("pagePending"), "waiting belongs to the host desktop only");
                settings.Profiles[app].PageLayer = true;
                status = PluginCatalog.Query(app == "terminal" ? host : app, Request("status", "target", app), settings, lib);
                Check((bool)status["ok"] && !keys.Any(status.ContainsKey) && !status.ContainsKey("toolsOpacity"),
                    "surface fields unavailable on Claude and terminals");
            }
            var statusOn = PluginCatalog.Query(host, Request("status"), settings, lib);
            Check(!statusOn.ContainsKey("pagePending") && statusOn.Count == ordinary.Count + keys.Length + (codex ? 1 : 0) &&
                (codex ? (int)statusOn["toolsOpacity"] == 56 : !statusOn.ContainsKey("toolsOpacity")) &&
                (bool)statusOn["pageLayer"] && (int)statusOn["shade"] == 28 &&
                (int)statusOn["area"] == 18 && (int)statusOn["sidebar"] == 56 && (int)statusOn["bubble"] == 54 &&
                (int)statusOn["composer"] == 54 && (int)statusOn["topbar"] == 38 &&
                (int)statusOn["blur"] == 3 && (int)statusOn["fps"] == 30, "page layer defaults");
            profile.PageFps = 45;
            profile.Composer = 84;
            profile.Topbar = 9;
            profile.ToolsOpacity = 32;
            profile.Enabled = true;
            profile.Project = Private;
            lib.Items.Add(new Wallpaper { Project = Private, Revision = Id });
            foreach (string action in new[] { "surface", "apply" })
            {
                var update = Request(action, "target", host, "id", Id, "shade", 0, "area", 35,
                    "sidebar", 45, "bubble", 100, "blur", 11, "fps", 60, "composer", 0, "topbar", 100);
                var reply = PluginCatalog.Query(host, update, settings, lib);
                Check((bool)reply["ok"] && (string)reply["active"] == Id && keys.All(reply.ContainsKey) &&
                    (codex ? (int)reply["toolsOpacity"] == 32 : !reply.ContainsKey("toolsOpacity")) &&
                    (int)reply["composer"] == 84 && (int)reply["topbar"] == 9 &&
                    (int)reply["shade"] == 28 && (int)reply["blur"] == 3 && (int)reply["fps"] == 45 && !reply.ContainsKey("items"),
                    "surface action reads actual active profile");
            }
            profile.Shade = -1;
            profile.Blur = 21;
            profile.PageFps = 48;
            profile.Composer = -1;
            profile.Topbar = 101;
            profile.ToolsOpacity = 102;
            var page = PluginCatalog.Query(host, Request("library"), settings, lib);
            Check(keys.All(page.ContainsKey) && (int)page["shade"] == 0 && (int)page["blur"] == 16 &&
                (codex ? (int)page["toolsOpacity"] == 100 : !page.ContainsKey("toolsOpacity")) && profile.ToolsOpacity == 102 &&
                (int)page["composer"] == 0 && (int)page["topbar"] == 100 && profile.Composer == -1 && profile.Topbar == 101 &&
                (int)page["fps"] == 30 && profile.PageFps == 48 && profile.Blur == 21, "surface projection is read-only and bounded");
            profile.PageLayer = false;
            var ended = PluginCatalog.Query(host, Request("library"), settings, lib);
            Check((bool)ended["pagePending"] && !keys.Any(ended.ContainsKey) && !ended.ContainsKey("toolsOpacity"),
                "surface values disappear after the desktop session ends");
            var save = Request("apply", "target", host, "id", Id, "fit", "contain", "still", false, "focusOnly", true);
            Check(PluginCatalog.Validate(host, save) == "" && PluginApi.AppearanceError(profile, false, save) == "" &&
                (bool)PluginCatalog.Query(host, save, settings, lib)["pagePending"] &&
                (bool)PluginCatalog.Query(host, Request("status"), settings, lib)["pagePending"],
                "disconnected page can save a selection without overlay or surface fields");
            Check(PluginCatalog.Validate(host, new Data(save) { { "pagePending", true } }) != "" &&
                PluginCatalog.Validate(host, Request("status", "pagePending", false)) != "",
                "waiting status cannot be requested or changed by the panel");
            var priorSurface = Request("surface", "target", host, "id", Id, "shade", 0, "area", 35,
                "sidebar", 45, "bubble", 100, "blur", 11, "fps", 60);
            Check(PluginApi.AppearanceError(profile, false, priorSurface) != "" &&
                PluginApi.AppearanceError(profile, true, priorSurface) == "", "stale surface writes require a live connection");
            foreach (var stale in new[] {
                Request("opacity", "target", host, "id", Id, "strength", 40),
                Request("lighting", "target", host, "id", Id, "lightBoost", true),
                Request("base", "target", host, "id", Id, "baseMode", false, "panelOpacity", 50, "darkBase", true),
                new Data(save) { { "strength", 40 }, { "lightBoost", false } }
            })
            {
                Check(PluginCatalog.Validate(host, stale) == "" &&
                    PluginApi.AppearanceError(profile, false, stale).Contains("改用兼容模式") &&
                    PluginApi.AppearanceError(profile, true, stale) != "" &&
                    PluginApi.AppearanceError(new Profile(), false, stale) == "",
                    "ordinary controls blocked for a disconnected or active page");
            }
            profile.PageOnly = false;
            Check(!PluginCatalog.Query(host, Request("status"), settings, lib).ContainsKey("pagePending"),
                "switching back to compatibility clears waiting status");
            var independent = PluginCatalog.Query(other, Request("status"), settings, lib);
            Check(keys.All(independent.ContainsKey) && (int)independent["shade"] == 77 &&
                (int)independent["fps"] == 24, "other session remains independent");
        }

        private static void Cache()
        {
            var cache = new PluginCatalog.PreviewCache();
            for (int i = 0; i < PluginCatalog.PreviewCache.Capacity; ++i)
                cache.Save(i.ToString(), "a", 0, "ok");
            Check(cache.Find("0", "a", 3) == "ok", "full-size thumbnail reusable");
            cache.Save("new", "a", 0, "ok");
            Check(cache.Find("0", "a", 2) == "ok" && cache.Find("1", "a", 2) == null, "LRU order");
            Check(cache.Find("0", "a", 1) == null, "smaller page budget");
            cache.Save("new", "a", 6, "small");
            Check(cache.Find("new", "a", 6) == "small" && cache.Find("new", "a", 7) == null, "scaled size budget");
            Check(cache.Find("new", "b", 6) == null && cache.Find("new", "a", 6) == null, "different bytes invalidate");
            cache.Save("huge", "a", 0, new string('x', 256 * 1024 + 1));
            Check(cache.Find("huge", "a", Int32.MaxValue) == null, "per-cover bound");
            const int chars = 200 * 1024;
            int entries = PluginCatalog.PreviewCache.MaxBytes / (2 * chars);
            for (int i = 0; i <= entries; ++i)
                cache.Save("large" + i, "a", 0, new string('x', chars));
            Check(cache.Find("large0", "a", chars) == null && cache.Find("large1", "a", chars) != null, "total byte bound");
        }

        private static byte[] Image(bool tiny)
        {
            int width = tiny ? 2 : 224, height = tiny ? 1 : 224;
            byte[] pixels = new byte[width * height * 4];
            if (tiny) pixels = new byte[] { 11, 108, 71, 255, 38, 68, 99, 0 };
            else new Random(529).NextBytes(pixels);
            var image = BitmapSource.Create(width, height, 144, 144, PixelFormats.Bgra32, null, pixels, width * 4);
            var metadata = new BitmapMetadata("png");
            metadata.SetQuery("/tEXt/{str=Comment}", Private);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image, null, metadata, null));
            using (var output = new MemoryStream())
            {
                encoder.Save(output);
                return output.ToArray();
            }
        }

        private static Wallpaper Fixture(string root, int index, string kind, string title, byte[] cover)
        {
            string directory = Directory.CreateDirectory(Path.Combine(root, (7100 + index).ToString())).FullName;
            string entry = kind == "web" ? "index.html" : kind == "scene" ? "scene.json" : "blocked.exe";
            string project = Path.Combine(directory, "project.json");
            File.WriteAllBytes(Path.Combine(directory, "cover.png"), cover);
            if (kind != "application") File.WriteAllText(Path.Combine(directory, entry), "{}");
            File.WriteAllText(project, new JavaScriptSerializer().Serialize(new {
                title = title, type = kind, file = entry, preview = "cover.png", description = root
            }));
            return Library.Inspect(project, "custom");
        }

        private static List<Data> Rows(Data result)
        {
            return (List<Data>)result["items"];
        }

        private static void QueryFixtures(string root)
        {
            var json = new JavaScriptSerializer();
            var settings = new Preferences { Paused = true };
            var library = new Library { Engine = Path.Combine(root, "fixture.exe") };
            byte[] noisy = Image(false), tiny = Image(true);
            Check(Encoding.ASCII.GetString(tiny).Contains(Private), "fixture contains metadata");
            for (int i = 0; i < 10; ++i)
                library.Items.Add(Fixture(root, i, "scene", "Ocean " + i + " " + new string('海', 254), noisy));
            var web = Fixture(root, 10, "web", root + @"\secret.txt", tiny);
            var blocked = Fixture(root, 11, "application", "blocked", tiny);
            blocked.Reason = "private " + root;
            library.Items.Add(web);
            library.Items.Add(blocked);
            library.Items.Add(new Wallpaper { Title = Private, Revision = Private });
            var current = library.Items[8];
            var colorsRequest = Request("palette","id",current.Revision,"target","claude");
            var colorsResult = PluginCatalog.Query("claude",colorsRequest,settings,library);
            Check((bool)colorsResult["ok"] && colorsResult.Count==2 && ((string[])colorsResult["colors"]).Length==240 &&
                ((string[])colorsResult["colors"]).All(c=>c.Length==7 && c[0]=='#' && c.Skip(1).All(Uri.IsHexDigit)) &&
                !json.Serialize(colorsResult).Contains(Private),"palette contains only RGB swatches");
            foreach (var bad in new[] {Request("palette"),Request("palette","id",current.Revision),
                Request("palette","id",current.Revision,"target","terminal"),
                Request("palette","id",current.Revision,"target","claude","path","bad")})
                Check(PluginCatalog.Validate("claude",bad)!="","invalid palette scope");
            Check(PluginCatalog.Validate("codex",colorsRequest)!="" && PluginCatalog.Validate("antigravity",colorsRequest)!="",
                "palette private to native mod");
            settings.Profiles["claude"].Enabled=true;
            Check(!(bool)PluginCatalog.Query("claude",colorsRequest,settings,library)["ok"],"prevent duplicate effects");
            settings.Profiles["claude"].Enabled=false;
            settings.Profiles["codex"] = new Profile {
                Project = current.Project, Enabled = true, Strength = 22, Fit = "stretch", FocusOnly = true, LightBoost = true,
                BaseAllowed = true, BaseMode = true, PanelOpacity = 47, DarkBase = true, BaseRegions = true
            };
            settings.Profiles["terminal"] = new Profile { Project = web.Project, Enabled = true, Still = true,
                BaseAllowed = true, BaseRegions = true };
            settings.Favorites.Add(library.Items[1].Project.ToUpperInvariant());
            settings.Favorites.Add(library.Items[5].Project);
            var saved = new Data { { Environment.UserName, new { general = new { wallpaperconfig = new {
                selectedwallpapers = new { primary = new { file = library.Items[7].Project } }
            } } } } };
            File.WriteAllText(Path.Combine(root, "config.json"), json.Serialize(saved));
            string original = json.Serialize(settings);
            Func<Data, Data> query = r => PluginCatalog.Query("codex", r, settings, library);
            var result = query(Request("status"));
            Check((bool)result["ok"] && !(bool)result["engine"] && (bool)result["paused"] && (bool)result["enabled"] &&
                (string)result["active"] == current.Revision && (int)result["strength"] == 22 && (string)result["fit"] == "stretch" &&
                !(bool)result["still"] && (bool)result["focusOnly"] && (bool)result["lightBoost"] && !result.ContainsKey("items"), "host status");
            CheckBase(result);
            result = query(Request("status", "target", "terminal"));
            Check((string)result["active"] == web.Revision && (bool)result["still"] && !(bool)result["baseAllowed"] &&
                !(bool)result["baseRegions"] && !(bool)result["baseHidden"] && (int)result["panelOpacity"] == 20, "terminal status");
            Check((string)PluginCatalog.Query("claude", Request("status"), settings, library)["active"] == "", "separate host profile");
            var savedClaude = settings.Profiles["claude"];
            var regions = new Profile { Enabled = true, Project = current.Project, BaseAllowed = true, BaseMode = true,
                BaseRegions = true, PanelOpacity = 100, RegionSide = 100, RegionTop = 100,
                RegionBottom = 100, RegionFooter = 100, RegionTools = 100 };
            settings.Profiles["claude"] = regions;
            var adjust = Request("base", "target", "claude", "id", current.Revision,
                "baseMode", true, "panelOpacity", 100, "darkBase", false);
            Check((bool)PluginCatalog.Query("claude", Request("status"), settings, library)["baseHidden"] &&
                (bool)PluginCatalog.Query("claude", adjust, settings, library)["baseHidden"] &&
                PluginCatalog.Validate("claude", new Data(adjust) { { "baseHidden", true } }) != "",
                "all opaque regions expose only a read-only hidden flag");
            regions.RegionTop = 99;
            Check(!(bool)PluginCatalog.Query("claude", adjust, settings, library)["baseHidden"],
                "one visible region keeps the base visible");
            regions.TopPercent = 0;
            Check((bool)PluginCatalog.Query("claude", adjust, settings, library)["baseHidden"],
                "empty regions do not count as visible");
            settings.Profiles["claude"] = savedClaude;
            foreach (int opacity in new[] { -1, 0, 20, 100, 101 })
            {
                settings.Profiles["codex"].BaseAllowed = false;
                settings.Profiles["codex"].PanelOpacity = opacity;
                result = query(Request("base", "target", "codex", "id", current.Revision,
                    "baseMode", false, "panelOpacity", 64, "darkBase", false));
                Check((bool)result["ok"] && !result.ContainsKey("items") && !(bool)result["baseAllowed"] &&
                    (bool)result["baseMode"] && (bool)result["darkBase"] &&
                    (int)result["panelOpacity"] == Math.Max(0, Math.Min(100, opacity)) &&
                    settings.Profiles["codex"].PanelOpacity == opacity, "base status independent of write permission");
            }
            settings.Profiles["codex"].BaseAllowed = true;
            settings.Profiles["codex"].PanelOpacity = 47;
            foreach (int strength in new[] { -1, 0, 1, 66, 85, 86 })
            {
                settings.Profiles["codex"].Strength = strength;
                result = query(Request("opacity", "id", current.Revision, "strength", 35));
                CheckBase(result);
                Check((bool)result["ok"] && !result.ContainsKey("items") &&
                    (int)result["strength"] == Math.Max(0, Math.Min(85, strength)) &&
                    settings.Profiles["codex"].Strength == strength, "read-only opacity status and range");
            }
            settings.Profiles["codex"].Strength = 22;
            foreach (var action in new[] { "apply", "favorite", "open", "clear", "pause", "resume", "lighting" })
            {
                var request = Request(action);
                if (action == "apply" || action == "favorite" || action == "lighting") request.Add("id", current.Revision);
                if (action == "lighting") { request["target"] = "codex"; request["lightBoost"] = false; }
                result = query(request);
                Check((bool)result["ok"] && !result.ContainsKey("items"), "read-only status after " + action);
                CheckBase(result);
            }

            // Round-trip the exact JSON request shape used by the native plugin adapter.
            var page = json.DeserializeObject(@"{""action"":""library"",""kind"":""scene"",""page"":0,""count"":8}") as Data;
            result = query(page);
            CheckBase(result);
            var rows = Rows(result);
            Check(rows.Count == 8 && (int)result["total"] == 10 && (int)result["pages"] == 2, "page bounds");
            Check((string)rows[0]["id"] == current.Revision && (bool)rows[1]["desktop"] &&
                (bool)rows[2]["favorite"] && (bool)rows[3]["favorite"], "active, desktop and favorites first");
            string response = json.Serialize(result);
            Check(Encoding.UTF8.GetByteCount(response) < 750 * 1024 && !response.Contains(Private), "response size and privacy");
            foreach (var row in rows)
            {
                Check(row.Count == 10 && (bool)row["hasCover"] && !row.ContainsKey("project") &&
                    !row.ContainsKey("preview"), "wire fields");
                CheckImage((string)row["png"], false);
            }
            var listOnly = PluginCatalog.Query("claude", Request("library", "thumbnails", false,
                "kind", "scene", "count", 8), settings, library);
            Check(!(bool)listOnly["baseAllowed"] && !listOnly.ContainsKey("brand") && Rows(listOnly).Count == 8 &&
                Rows(listOnly).All(row => (string)row["png"] == "" && (bool)row["hasCover"]),
                "Claude list-only response skips images, including cached ones");
            result = query(Request("library", "kind", "scene", "count", 8, "page", Int32.MaxValue));
            Check((int)result["page"] == 1 && Rows(result).Count == 2, "out-of-range page");
            Check(Rows(query(Request("library"))).Count == 6, "default page size");
            Check(Rows(query(Request("library", "kind", "star"))).Count == 2, "favorites");
            Check(Rows(query(Request("library", "kind", "desktop"))).Single()["desktop"].Equals(true), "desktop");
            Check(Rows(query(Request("library", "query", "oCEan 7101 场景"))).Single()["favorite"].Equals(true), "multiword search");
            result = query(Request("library", "kind", "video"));
            Check((int)result["total"] == 0 && (int)result["pages"] == 1 && Rows(result).Count == 0, "empty page");
            Check(Rows(query(Request("library", "query", Private))).Count == 0, "no path search");
            var app = Rows(query(Request("library", "query", "blocked"))).Single();
            Check(!(bool)app["canPlay"] && !json.Serialize(app).Contains(Private), "blocked reason does not leak paths");
            var html = Rows(query(Request("library", "kind", "web"))).Single();
            Check((bool)html["web"] && (bool)html["canPlay"] && !json.Serialize(html).Contains(Private), "web status and privacy");
            CheckImage((string)html["png"], true);
            var stamp = File.GetLastWriteTimeUtc(web.Preview);
            File.WriteAllBytes(web.Preview, new byte[tiny.Length]);
            File.SetLastWriteTimeUtc(web.Preview, stamp);
            Check(Library.Inspect(web.Project, web.Source).Revision == web.Revision, "unchanged size and timestamp");
            html = Rows(query(Request("library", "kind", "web"))).Single();
            Check((string)html["png"] == "", "do not serve a stale cover when metadata is preserved");
            File.WriteAllBytes(web.Preview, tiny);
            File.SetLastWriteTimeUtc(web.Preview, stamp);
            CheckImage((string)Rows(query(Request("library", "kind", "web"))).Single()["png"], true);
            File.AppendAllText(web.Project, " ");
            html = Rows(query(Request("library", "kind", "web"))).Single();
            Check((string)html["png"] == "", "changed files require rescan before preview");
            library.Items.Add(new Wallpaper { Kind = "web", Revision = Id, Title = "Missing", Preview = "" });
            listOnly = PluginCatalog.Query("claude", Request("library", "query", "Missing", "thumbnails", false),
                settings, library);
            Check(!(bool)Rows(listOnly).Single()["hasCover"], "missing cover reported separately");
            Check(json.Serialize(settings) == original, "query mutated preferences");
        }

        private static void CheckBase(Data result)
        {
            Check((bool)result["baseMode"] && (bool)result["baseAllowed"] && (bool)result["darkBase"] && !(bool)result["baseHidden"] &&
                (bool)result["baseRegions"] && (int)result["regionSide"] == 56 &&
                (int)result["regionTop"] == 38 && (int)result["regionBottom"] == 54 &&
                !new[] { "sidePercent", "topPercent", "bottomPercent", "fastBase" }.Any(result.ContainsKey) &&
                (int)result["panelOpacity"] == 47, "desktop base status");
        }

        private static void CheckImage(string raw, bool tiny)
        {
            Check(raw.StartsWith("iVBOR", StringComparison.Ordinal), "raw base64 PNG");
            byte[] image = Convert.FromBase64String(raw);
            Check(!Encoding.ASCII.GetString(image).Contains(Private) && !Encoding.Unicode.GetString(image).Contains(Private),
                "PNG metadata redaction");
            using (var stream = new MemoryStream(image))
            {
                var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapSource bitmap = decoder.Frames[0];
                Check(Math.Abs(bitmap.DpiX - 96) < 0.1 && Math.Abs(bitmap.DpiY - 96) < 0.1, "normalized DPI");
                if (!tiny)
                {
                    Check(bitmap.PixelWidth >= 96 && bitmap.PixelWidth <= 208 && bitmap.PixelWidth == bitmap.PixelHeight,
                        "noise thumbnail shape");
                    return;
                }
                Check(bitmap.PixelWidth == 2 && bitmap.PixelHeight == 1, "small preview not enlarged");
                if (bitmap.Format != PixelFormats.Bgra32)
                    bitmap = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                byte[] pixels = new byte[8];
                bitmap.CopyPixels(pixels, 8, 0);
                Check(pixels.SequenceEqual(new byte[] { 11, 108, 71, 255, 0, 0, 0, 0 }), "transparent pixels cleared");
            }
        }
    }
}
