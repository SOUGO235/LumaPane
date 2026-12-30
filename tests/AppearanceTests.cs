using System;
using System.IO;
using System.Linq;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LumaPane.Tests
{
    internal static class AppearanceTests
    {
        private static readonly string Id = new string('c', 64);
        private static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Appearance: " + what);
        }

        internal static void RoundTrip(string path)
        {
            File.WriteAllText(path, @"{""Profiles"":{
                ""codex"":{""BaseRegions"":true,""BottomPercent"":23,""RegionBottom"":67,""Bubble"":37},
                ""antigravity"":{""BaseRegions"":true,""BottomPercent"":2,""RegionBottom"":8,""TextColor"":""#1122ee""},
                ""claude"":{""BaseRegions"":true,""BottomPercent"":0,""TextColor"":""#123456;""},
                ""terminal"":{""BaseMode"":true,""BaseAllowed"":true,""OverlayRegions"":true,""LeftFade"":80,""BottomFade"":70,
                    ""Borderless"":true,""AutoText"":true,""TextColor"":""#1133FF""}}}");
            string warning;
            var settings = Preferences.Load(path, out warning);
            Check(String.IsNullOrEmpty(warning), "legacy load");
            var c = settings.Profiles["codex"];
            var a = settings.Profiles["antigravity"];
            var d = settings.Profiles["claude"];
            var terminal = settings.Profiles["terminal"];
            Check(c.BottomPercent == 19 && c.FooterPercent == 4 && c.RegionFooter == 67 &&
                c.RegionBottom == 67 && c.Composer == 37 && c.Footer == 0, "keep old tinted area and bubble");
            Check(a.BottomPercent == 0 && a.FooterPercent == 2 && a.RegionFooter == 8 &&
                a.TextColor == "#1122EE", "short bottom strip");
            Check(d.BottomPercent == 0 && d.FooterPercent == 0 && d.TextColor == "", "disabled bottom stays off");
            Check(!terminal.UseBase && !terminal.OverlayRegions && !terminal.HasFade && !terminal.AutoText && !terminal.Borderless && terminal.TextColor == "", "terminal isolation");
            Check(c.ProtectText && !c.Borderless && !c.HasFade && !settings.Profiles["deepseek"].ProtectText,
                "migration keeps direct DeepSeek labels, does not grant borderless access");
            Appearance.Set(c, "overlay", "leftFade", 93);
            Appearance.Set(c, "overlay", "bottomFade", 100);
            Appearance.Set(c, "overlay", "protectText", false);
            c.Borderless = true;
            c.Strength = 29;
            Appearance.Set(c, "overlay", "zones", true);
            foreach (string key in new[] { "side", "top", "input", "footer", "tools" })
                Check((int)Appearance.Get(c, "overlay", key) == 29, "inherit on first split " + key);
            Appearance.Set(c, "overlay", "footer", 0);
            Appearance.Set(c, "overlay", "tools", 52);
            Appearance.Set(c, "overlay", "inputWidth", 41);
            Appearance.Set(c, "overlay", "sidePercent", 70);
            Appearance.Set(c, "overlay", "toolsPercent", 45);
            Appearance.Set(c, "overlay", "textColor", "#def910");
            Appearance.Set(c, "overlay", "zones", false);
            c.RegionFooter = 17;
            c.Footer = 96;
            c.RegionTools = 45;
            c.Strength = 65;
            settings.Save(path);
            var loaded = Preferences.Load(path, out warning);
            c = loaded.Profiles["codex"];
            Check(c.LeftFade == 93 && c.BottomFade == 100 && !c.ProtectText && c.Borderless &&
                !c.TextAllowed && !c.UseInk && !loaded.Profiles["claude"].Borderless, "reading preferences round trip");
            Check(!c.BaseAllowed && !c.PageOnly && !c.PageLayer && !c.OverlayRegions &&
                c.TextColor == "#DEF910" && loaded.Profiles["antigravity"].TextColor == "#1122EE" &&
                loaded.Profiles["claude"].TextColor == "", "independent values without authorization");
            Appearance.Set(c, "overlay", "zones", true);
            Check(c.OverlayFooter == 0 && c.OverlayTools == 52 && c.OverlayBottom == 29 && c.Strength == 65 &&
                c.ToolsPercent == 20 && c.InputWidth == 41 && c.BottomPercent == 19 &&
                c.RegionFooter == 17 && c.RegionTools == 45 && c.Footer == 96 && c.RegionBottom == 67,
                "explicit values survive reload and subsequent split");
            c.TextColor = "red";
            c.ToolsPercent = -1; c.FooterPercent = 50; c.InputWidth = 4;
            c.RegionFooter = -3; c.OverlayTools = 101; c.Footer = 102;
            c.BottomFade = -1; c.LeftFade = 150;
            c.Normalize();
            Check(c.LeftFade == 100 && c.BottomFade == 0, "clamp gradients");
            Check(c.TextColor == "" && c.ToolsPercent == 0 && c.FooterPercent == 15 &&
                c.InputWidth == 20 && c.RegionFooter == 0 && c.OverlayTools == 85 &&
                c.Footer == 100, "invalid settings clamped");
        }

        private static Map Edit(string target, string mode, string field, object value)
        {
            return new Map { {"action", "appearance"}, {"target", target}, {"id", Id},
                {"appearanceMode", mode}, {"field", field}, {"value", value} };
        }

        internal static void Run()
        {
            foreach (var host in Preferences.DesktopApps) Host(host);
            foreach (string mode in new[] { "overlay", "base", "surface" })
            {
                Check(!Appearance.Valid(mode,"borderless",true) && !Appearance.Valid(mode,"readingPreset",false) &&
                    !Appearance.Valid(mode,"leftFade",101) && !Appearance.Valid(mode,"bottomFade",-1) &&
                    !Appearance.Valid(mode,"protectText",1) && Appearance.Valid(mode,"protectText",false) &&
                    Appearance.Valid(mode,"leftFade",0) && Appearance.Valid(mode,"bottomFade",100), "reading field types");
                if (mode == "surface") { Check(!Appearance.Valid(mode,"readingPreset",true), "no fake page split"); continue; }
                var style = new Profile { Enabled = true, Strength = 39, TextColor = "#FEF5BA", PanelOpacity = 31 };
                style.BaseMode = style.BaseAllowed = mode == "base";
                Appearance.Set(style, mode, "readingPreset", true);
                Check(style.Strength == 39 && style.PanelOpacity == 31 && style.TextColor == "#FEF5BA" &&
                    (style.UseBase ? style.BaseRegions && style.RegionBottom > 31 : style.OverlayRegions && style.OverlaySide < 39)
                    && style.LeftFade > 0 && style.BottomFade > 0 && style.ToolsPercent > 0 && !style.TextAllowed &&
                    !style.Borderless && !style.PageLayer, "preset visibility, profile and authorization");
            }
            foreach (string key in new[] { "main", "side", "top", "input", "footer", "tools" })
                foreach (var mode in new[] { "overlay", "base", "surface" })
                {
                    bool allowed = mode != "surface" || key == "footer";
                    int max = mode == "overlay" ? 85 : 100;
                    foreach (int value in new[] { -1, 0, max, max + 1 })
                        Check(Appearance.Valid(mode, key, value) == (allowed && value >= 0 && value <= max),
                            "strict range " + mode + "/" + key);
                }
            foreach (var pair in new Map { {"inputWidth", 100}, {"sidePercent", 70}, {"topPercent", 25},
                {"inputPercent", 45}, {"footerPercent", 15}, {"toolsPercent", 45} })
            {
                int max = (int)pair.Value, min = pair.Key == "inputWidth" ? 20 : 0;
                foreach (string mode in new[] { "overlay", "base" })
                    Check(Appearance.Valid(mode, pair.Key, min) && Appearance.Valid(mode, pair.Key, max) &&
                        !Appearance.Valid(mode, pair.Key, min - 1) && !Appearance.Valid(mode, pair.Key, max + 1) &&
                        !Appearance.Valid(mode, pair.Key, true) && !Appearance.Valid(mode, pair.Key, 21.0) &&
                        !Appearance.Valid("surface", pair.Key, max), "geometry bounds " + pair.Key);
            }
        }

        private static void Host(string host)
        {
            Func<Map,bool> valid = req => PluginCatalog.Validate(host, req) == "";
            var settings = new Preferences();
            var p = settings.Profiles[host];
            var lib = new Library();
            var current = new Wallpaper { Project = "chosen", Revision = Id };
            lib.Items.Add(current);
            Func<Map> status = () => PluginCatalog.Query(host, new Map { {"action", "status"} }, settings, lib);
            var color = Edit(host, "overlay", "textColor", "#bbaa00");
            foreach (var name in new[] { "textAllowed", "textStatus", "TextGrants" })
                Check(!valid(new Map(color) { { name, true } }) && !valid(Edit(host,"overlay",name,true)),
                    "read-only text permission " + name);
            Check(valid(color) && !status().ContainsKey("appearance"), "inactive status");
            foreach (string key in color.Keys)
            {
                var copy = new Map(color);
                copy.Remove(key);
                Check(!valid(copy), "required key " + key);
            }
            foreach (var bad in new object[] { null, 0, true, new Map(), "", new string('0', 65), "123" })
            {
                var copy = new Map(color);
                copy["id"] = bad;
                Check(!valid(copy), "revision");
            }
            foreach (var bad in new object[] { null, "123456", "#abc", "#123456AA", "#ff0033\n", "#00 Ｆf0",
                " #000000", "red", "#00ABCD;", "var(--any)", "#12345g", new Map(), false, 123456 })
                Check(!valid(Edit(host, "overlay", "textColor", bad)), "reject malformed colors");
            Check(!valid(new Map(color) { {"baseAllowed", true} }) && !valid(Edit("terminal","overlay","zones",true)) &&
                !valid(Edit(host == "codex" ? "claude" : "codex","overlay","zones",true)) &&
                !valid(Edit(host,"unexpected","textColor","#000000")) && !valid(Edit(host,"base","zones",1)) &&
                !valid(Edit(host,"base","baseAllowed",true)) && !valid(Edit(host,"base","footer","55")) &&
                !valid(Edit(host,"base","footer",55.0)), "target, type and privilege boundaries");
            p.Enabled = true;
            p.Project = current.Project;
            var changed = new Wallpaper { Project = current.Project, Revision = new string('a',64) };
            var other = new Wallpaper { Project = "switched", Revision = Id };
            Check(PluginApi.CurrentSelection(p,current,current,Id) &&
                !PluginApi.CurrentSelection(p,current,changed,Id) && !PluginApi.CurrentSelection(p,other,current,Id) &&
                !PluginApi.CurrentSelection(p,current,other,Id) && !PluginApi.CurrentSelection(p,current,null,Id),
                "reject delayed events after project or revision changes");
            p.Enabled = false;
            Check(!PluginApi.CurrentSelection(p,current,current,Id), "cleared target");
            p.Enabled = true;
            Check(PluginApi.AppearanceError(p,false,color) == "" &&
                PluginApi.AppearanceError(p,false,Edit(host,"overlay","footer",0)) != "" &&
                PluginApi.AppearanceError(p,false,Edit(host,"base","zones",true)) != "", "mode and split gating");
            var before = status();
            Appearance.Set(p,"overlay","textColor","#bbaa00");
            Check(!(bool)before["textAllowed"] && (string)status()["textStatus"] == "permission" &&
                !p.UseInk && !status().ContainsKey("TextGrants"), "ordinary status without permission");
            p.TextAllowed = true;
            Check(p.UseInk && (bool)status()["textAllowed"] && (string)status()["textStatus"] == "waiting",
                "permission is not proof that a frame is visible");
            p.TextAllowed = false;
            Check(p.TextColor == "#BBAA00" && !p.BaseAllowed && !p.PageLayer && !p.PageOnly && !p.UseBase,
                "preselection never grants access");
            Appearance.Set(p,"overlay","zones",true);
            Appearance.Set(p,"overlay","footer",9);
            p.BaseAllowed = p.BaseMode = true;
            Check(PluginApi.AppearanceError(p,false,color) != "" && p.BaseStrength == 100, "stale overlay");
            Appearance.Set(p,"base","zones",true);
            Appearance.Set(p,"base","footer",88);
            Appearance.Set(p,"base","tools",71);
            Check(p.RegionFooter == 88 && p.OverlayFooter == 9 && p.RegionBottom == 54, "mode isolation");
            var live = status();
            before["items"] = "page";
            PluginApi.MergeLiveStatus(before, live);
            Check(!before.ContainsKey("textAllowed") && !before.ContainsKey("textStatus"), "no stale ink in other modes");
            Check((string)before["items"] == "page" && (bool)before["baseAllowed"] &&
                (int)((Map)before["appearance"])["footer"] == 88, "current settings and local pagination");
            var stale = new Map(live);
            stale["active"] = changed.Revision;
            PluginApi.MergeLiveStatus(before, stale);
            Check(!before.ContainsKey("appearance"), "mismatched live ID");
            var legacy = status();
            PluginApi.MergeLiveStatus(legacy, new Map { {"ok", true} });
            Check(!legacy.ContainsKey("appearance") && !legacy.ContainsKey("overlayHidden"), "legacy resident");
            p.BaseAllowed = p.BaseMode = false;
            Check(PluginApi.AppearanceError(p,false,Edit(host,"base","footer",42)) != "", "revoked permission");
            PluginApi.MergeLiveStatus(live,status());
            Check(!(bool)live["baseAllowed"] && !live.ContainsKey("regionSide") &&
                (string)((Map)live["appearance"])["mode"] == "overlay", "wipe stale authorization");
            var page = Edit(host,"surface","textColor","");
            Check(valid(page) == (host == "codex" || host == "antigravity"), "surface host");
            if (host == "codex" || host == "antigravity")
            {
                p.PageOnly = true;
                Check(!status().ContainsKey("appearance") && PluginApi.AppearanceError(p,false,page) != "" &&
                    PluginApi.AppearanceError(p,true,page) != "", "pending page");
                p.PageLayer = true;
                Check(PluginApi.AppearanceError(p,true,page) == "" && PluginApi.AppearanceError(p,false,page) != "" &&
                    PluginApi.AppearanceError(p,true,color) != "", "disconnected page");
                Appearance.Set(p,"surface","footer",11);
                Appearance.Set(p,"surface","textColor","");
                var snapshot = (Map)status()["appearance"];
                Check(snapshot.Count == 7 && (int)snapshot["footer"] == 11 && (string)snapshot["textColor"] == "" &&
                    p.Composer == 54 && p.RegionFooter == 88 && p.OverlayFooter == 9, "page footer and reset");
            }
        }
    }
}
