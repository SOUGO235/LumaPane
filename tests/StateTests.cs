using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LumaPane.Tests
{
    internal static class StateTests
    {
        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("State: " + message);
        }

        internal static void Run()
        {
            CheckCommands();
            var parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = "lp-state-" + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(parent + "\\", name));
            if (Directory.Exists(root)) throw new IOException("Unexpected temporary fixture collision.");
            Directory.CreateDirectory(root);
            try
            {
                RoundTrip(Path.Combine(root, "壁纸 1.json"));
                OpacitySettings(Path.Combine(root, "opacity.json"));
                DockSettings(Path.Combine(root, "dock.json"));
                PrivacyAndThemeSettings(Path.Combine(root, "privacy.json"));
                BaseSettings(Path.Combine(root, "base.json"));
                BaseRecovery(Path.Combine(root, "base-recovery.json"));
                PageSettings(Path.Combine(root, "layers.json"));
                PageFrameRates(Path.Combine(root, "fps.json"));
                RegionSettings(Path.Combine(root, "regions.json"));
                AppearanceTests.RoundTrip(Path.Combine(root, "appearance.json"));
                TextConsentTests.Run(Path.Combine(root, "ink.json"));
                RegionVisibility();
                RevocationProtection(Path.Combine(root, "revocation.json"));
                RepeatedDenials(Path.Combine(root, "repeated.json"));
                Recovery(Path.Combine(root, "recover.json"));
                Concurrent(Path.Combine(root, "concurrent.json"));
                Require(!Directory.EnumerateFiles(root, "*.tmp").Any(), "temporary write leaked");
            }
            finally
            {
                if (Directory.Exists(root) && Path.GetDirectoryName(root).TrimEnd('\\') == parent &&
                    Path.GetFileName(root) == name && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }

        private static Preferences Load(string path, bool warn)
        {
            string message;
            var prefs = Preferences.Load(path, out message);
            Require(warn == !String.IsNullOrEmpty(message), "unexpected recovery warning");
            return prefs;
        }

        private static Preferences Version(int id)
        {
            var value = new Preferences { EnginePath = "test-" + id, Paused = id % 2 == 0 };
            foreach (var profile in value.Profiles.Values)
            {
                profile.Project = "夜空 🌓 " + id;
                profile.Enabled = true;
                profile.Strength = 22;
                profile.FocusOnly = true;
                profile.Still = true;
                profile.Fit = "contain";
            }
            return value;
        }

        private static void RoundTrip(string path)
        {
            var empty = Load(path, false);
            Require(!File.Exists(path) && empty.Profiles.Count == 5 && empty.SelectedApp == "codex" &&
                empty.SleepWhenHidden && empty.AutoBalance && empty.CloseToTray && !empty.Paused && empty.Resolution == 1920,
                "defaults or read side effects");
            Require(empty.Profiles.All(x => x.Value.Strength == (x.Key == "claude" ? 36 : 18)) &&
                empty.Profiles.Values.All(v => !v.Enabled && !v.FocusOnly &&
                !v.Still && v.Fit == "cover" && v.Project == ""), "profile defaults");
            Require(empty.Profiles.Values.All(BaseDefaults), "base mode defaults");
            Require(empty.Profiles.Values.All(LayerDefaults), "layer defaults");
            var prefs = Version(2);
            prefs.Resolution = 2560;
            prefs.SelectedApp = "claude";
            prefs.CloseToTray = false;
            prefs.SleepWhenHidden = false;
            prefs.AutoBalance = false;
            prefs.Roots = new List<string> { "first", "FIRST", "", null, " " };
            prefs.Favorites = new List<string> { "第二", "a", "A", "第二", null };
            prefs.Save(path);
            Require(!File.Exists(path + ".bak"), "unexpected first-save backup");
            var again = Load(path, false);
            Require(again.EnginePath == "test-2" && again.Paused && again.SelectedApp == "claude" &&
                !again.CloseToTray && !again.SleepWhenHidden && !again.AutoBalance && again.Resolution == 2560, "general settings");
            Require(again.Profiles.Values.All(v => v.Enabled && v.Project == "夜空 🌓 2" &&
                v.Strength == 22 && v.Fit == "contain" && v.FocusOnly && v.Still), "profile round trip");
            Require(again.Roots.SequenceEqual(new[] { "first" }) &&
                again.Favorites.SequenceEqual(new[] { "第二", "a" }), "list cleanup and stable order");

            File.WriteAllText(path, @"{""SelectedApp"":null,""Resolution"":-1,""Roots"":null,""Favorites"":null,
                ""EnginePath"":null,""Profiles"":{""codex"":{""Project"":null,""Enabled"":true,""Fit"":null,
                ""Strength"":-4},""claude"":null,""antigravity"":{""Strength"":200},""unrelated"":{}}}",
                new UTF8Encoding(true));
            again = Load(path, false);
            Require(again.Profiles.Count == 5 && again.Profiles.Values.All(p => p != null) &&
                !again.Profiles.ContainsKey("unrelated") && again.EnginePath == "" && again.SelectedApp == "codex" &&
                again.Resolution == 1920 && again.Roots.Count == 0 && again.Favorites.Count == 0, "null normalization");
            Require(!again.Profiles["codex"].Enabled && again.Profiles["codex"].Project == "" &&
                again.Profiles["codex"].Strength == 0 && again.Profiles["codex"].Fit == "cover" &&
                again.Profiles["claude"].Strength == 36 && again.Profiles["antigravity"].Strength == 85, "profile limits");
            again.Profiles = null;
            again.Favorites = Enumerable.Range(0, 4010).Select(v => "f" + v).ToList();
            again.Roots = Enumerable.Range(0, 40).Select(v => "r" + v).ToList();
            again.Normalize();
            Require(again.Profiles.Count == 5 && again.Favorites.Count == 4000 && again.Roots.Count == 32, "list limits");
        }

        private static void OpacitySettings(string path)
        {
            foreach (int raw in Enumerable.Range(0, 86).Concat(new[] { Int32.MinValue, Int32.MaxValue }))
            {
                var profile = new Profile { Project = "fixture", Enabled = true, Strength = raw };
                profile.Normalize();
                int expected = raw == Int32.MinValue ? 0 : raw == Int32.MaxValue ? 85 : raw;
                Require(profile.Strength == expected && profile.Enabled && profile.Project == "fixture",
                    "opacity normalization or selection lost at " + raw);
            }

            foreach (string profiles in new[] { "null", "{}", @"{""claude"":null}", @"{""claude"":{},""codex"":{}}" })
            {
                File.WriteAllText(path, @"{""Profiles"":" + profiles + "}");
                var defaults = Load(path, false);
                Require(defaults.Profiles.Count == 5 && defaults.Profiles.All(p =>
                    p.Value.Strength == (p.Key == "claude" ? 36 : 18)), "missing opacity defaults for " + profiles);
            }

            // A saved Claude value of 18 was the previous default and is still an explicit choice.
            File.WriteAllText(path, @"{""SelectedApp"":""claude"",""Profiles"":{
                ""codex"":{""Strength"":2},""claude"":{""Strength"":18,""Project"":""fixture"",""Enabled"":true},
                ""antigravity"":{""Strength"":65},""terminal"":{""Strength"":31}}}");
            var saved = Load(path, false);
            Require(saved.Profiles.Values.All(BaseDefaults), "legacy settings must not opt into base mode");
            Require(saved.Profiles.Values.All(LayerDefaults), "legacy profiles must not opt into page mode");
            saved.Save(path);
            saved = Load(path, false);
            Require(saved.SelectedApp == "claude" && saved.Profiles["claude"].Strength == 18 &&
                saved.Profiles["codex"].Strength == 2 && saved.Profiles["antigravity"].Strength == 65 &&
                saved.Profiles["terminal"].Strength == 31, "legacy opacity changed after a save");

            saved.Profiles["claude"].Strength = 0;
            saved.Profiles["codex"].Strength = 85;
            saved.Profiles["antigravity"].Strength = 37;
            saved.Profiles["terminal"].Strength = 1;
            saved.Save(path);
            var restored = Load(path, false);
            Require(restored.Profiles["claude"].Enabled && restored.Profiles["claude"].Project == "fixture",
                "hiding a wallpaper removed the selection");
            Commands.Change(restored, 110);
            Commands.Change(restored, 120);
            Commands.Change(restored, 145);
            Require(restored.Profiles["claude"].Strength == 0 && restored.Profiles["codex"].Strength == 85 &&
                restored.Profiles["antigravity"].Strength == 37 && restored.Profiles["terminal"].Strength == 1,
                "per-target opacity after reload, pause, resume and clear");
            File.WriteAllText(path, "{");
            Require(Load(path, true).Profiles["claude"].Strength == 18, "backup changed legacy Claude opacity");
        }

        private static void DockSettings(string path)
        {
            var fresh = Load(path, false);
            Require(fresh.DockButton, "dock button default enabled");
            Require(fresh.Profiles["antigravity"].DockOffset == 206 &&
                fresh.Profiles["codex"].DockOffset == 156 &&
                fresh.Profiles["claude"].DockOffset == 156 &&
                fresh.Profiles["terminal"].DockOffset == 156, "default dock offsets");

            // Legacy JSON omitting DockButton and DockOffset keeps defaults.
            File.WriteAllText(path, @"{""SelectedApp"":""antigravity"",""Profiles"":{""codex"":{""Strength"":18},""antigravity"":{""DockOffset"":999},""claude"":{""DockOffset"":10}}}");
            var legacy = Load(path, false);
            Require(legacy.DockButton, "legacy missing DockButton defaults true");
            Require(legacy.Profiles["codex"].DockOffset == 156 &&
                legacy.Profiles["antigravity"].DockOffset == 640 &&
                legacy.Profiles["claude"].DockOffset == 48, "dock offset clamping");

            legacy.DockButton = false;
            legacy.Profiles["codex"].DockOffset = 240;
            legacy.Save(path);
            var reloaded = Load(path, false);
            Require(!reloaded.DockButton && reloaded.Profiles["codex"].DockOffset == 240, "dock settings persistence");
        }

        private static void PrivacyAndThemeSettings(string path)
        {
            var fresh = Load(path, false);
            Require(fresh.DrawerTheme == "auto" && !fresh.Muted && fresh.BossKey && !fresh.MeetingGuard, "defaults");

            File.WriteAllText(path, @"{""DrawerTheme"":""sepia"",""Muted"":true,""BossKey"":false,""MeetingGuard"":true}");
            var loaded = Load(path, false);
            Require(loaded.DrawerTheme == "auto" && loaded.Muted && !loaded.BossKey && loaded.MeetingGuard, "normalize and load");
            Require(loaded.Volume == -1, "old installations keep their existing mixer levels");

            loaded.DrawerTheme = "dark";
            loaded.Volume = 41;
            loaded.Resolution = 3840;
            loaded.Save(path);
            var again = Load(path, false);
            Require(again.DrawerTheme == "dark" && again.Muted && !again.BossKey && again.MeetingGuard, "round trip");
            Require(again.Volume == 41 && again.Resolution == 3840, "muted volume and 4K survive restart");
            foreach (int value in new[] { -2,0,101,Int32.MaxValue })
            {
                again.Volume = value;
                again.Normalize();
                Require(again.Volume == -1, "invalid saved gain must not boost the mixer");
            }
        }

        private static bool BaseDefaults(Profile p)
        {
            return !p.BaseAllowed && !p.BaseMode && !p.UseBase && p.PanelOpacity == 20 && !p.DarkBase && !p.LightBoost;
        }

        private static void BaseSettings(string path)
        {
            foreach (int raw in Enumerable.Range(-1, 103).Concat(new[] { Int32.MinValue, Int32.MaxValue }))
            {
                var profile = new Profile { BaseAllowed = true, BaseMode = true, PanelOpacity = raw, Strength = 0 };
                profile.Normalize();
                int expected = raw < 0 ? 0 : raw > 100 ? 100 : raw;
                Require(profile.PanelOpacity == expected && profile.UseBase && profile.Hidden == (expected == 100),
                    "base panel opacity or visibility at " + raw);
                profile.BaseAllowed = false;
                Require(!profile.UseBase && profile.Hidden, "revocation did not revert to overlay opacity");
                profile.Normalize();
                Require(!profile.BaseMode, "mode persisted without permission");
            }

            var settings = Version(1);
            var codex = settings.Profiles["codex"];
            codex.BaseAllowed = codex.BaseMode = codex.DarkBase = true;
            codex.PanelOpacity = 0;
            codex.Strength = 0;
            var claude = settings.Profiles["claude"];
            claude.BaseAllowed = claude.LightBoost = true;
            claude.PanelOpacity = 100;
            settings.Profiles["antigravity"].BaseMode = true;
            settings.Profiles["terminal"].BaseAllowed = settings.Profiles["terminal"].BaseMode = true;
            settings.Save(path);
            var restored = Load(path, false).Profiles;
            codex = restored["codex"];
            claude = restored["claude"];
            Require(codex.BaseAllowed && codex.BaseMode && codex.UseBase && codex.DarkBase && !codex.LightBoost &&
                codex.PanelOpacity == 0 && codex.Strength == 0 && !codex.Hidden, "active base settings round trip");
            Require(claude.BaseAllowed && !claude.BaseMode && !claude.UseBase && !claude.DarkBase && claude.LightBoost &&
                claude.PanelOpacity == 100 && !claude.Hidden, "base permission independent of mode");
            Require(BaseDefaults(restored["antigravity"]), "unauthorized base request accepted");
            Require(BaseDefaults(restored["terminal"]), "terminal retained base permission");

            File.WriteAllText(path, @"{""Profiles"":{
                ""codex"":{""PanelOpacity"":-1},""claude"":{""PanelOpacity"":101,""BaseMode"":true,""BaseAllowed"":true},
                ""terminal"":{""BaseAllowed"":true,""BaseMode"":true}}}");
            restored = Load(path, false).Profiles;
            Require(restored["codex"].PanelOpacity == 0 && restored["claude"].PanelOpacity == 100 &&
                restored["claude"].UseBase && restored["claude"].Hidden, "panel limits on read");
            Require(BaseDefaults(restored["terminal"]), "terminal permission accepted from JSON");
        }

        private static void BaseRecovery(string path)
        {
            // The backup predates revocation, including permission granted to an inactive profile.
            var granted = Version(1);
            foreach (var pair in granted.Profiles.Where(p => p.Key != "terminal"))
            {
                pair.Value.BaseAllowed = true;
                pair.Value.BaseMode = pair.Key != "claude";
                pair.Value.PanelOpacity = 47;
                pair.Value.DarkBase = pair.Value.LightBoost = true;
            }
            granted.Save(path);
            var active = Load(path, false);
            Require(active.Profiles.Values.Count(p => p.BaseAllowed) == 4 &&
                active.Profiles.Values.Count(p => p.UseBase) == 3, "invalid permission fixture");
            byte[] previous = File.ReadAllBytes(path);
            Version(2).Save(path);
            foreach (bool missing in new[] { false, true })
            {
                if (missing) File.Delete(path);
                else File.WriteAllText(path, "{");
                string warning;
                var recovered = Preferences.Load(path, out warning);
                Require(warning != null && warning.Contains("授权"), "missing reauthorization warning");
                Require(recovered.EnginePath == "test-1" && recovered.Profiles.Where(p => p.Key != "terminal")
                    .All(p => p.Value.PanelOpacity == 47 && p.Value.DarkBase && p.Value.LightBoost && p.Value.Enabled),
                    "recovery discarded non-permission settings");
                Require(recovered.Profiles.Values.All(p => !p.BaseAllowed && !p.BaseMode && !p.UseBase),
                    "stale permission restored after " + (missing ? "missing" : "damaged") + " primary");
                recovered.Save(path);
                Require(Load(path, false).Profiles.Values.All(p => !p.BaseAllowed && !p.BaseMode) &&
                    previous.SequenceEqual(File.ReadAllBytes(path + ".bak")), "recovery resave changed permission or backup");
            }
        }

        private static bool LayerDefaults(Profile p)
        {
            return !p.PageOnly && !p.PageLayer && p.Shade == 28 && p.Area == 18 && p.Sidebar == 56 &&
                p.Bubble == 54 && p.Blur == 3 && p.Softness == 3 && p.PageFps == 30 &&
                p.Composer == 54 && p.Topbar == 38 && !p.BaseRegions && p.RegionSide == 56 &&
                p.RegionTop == 38 && p.RegionBottom == 54 && p.SidePercent == 24 &&
                p.TopPercent == 8 && p.BottomPercent == 18;
        }

        private static void RegionSettings(string path)
        {
            var fresh = new Preferences();
            fresh.Profiles["codex"].Bubble = 5;
            Require(fresh.Profiles["codex"].ToolsOpacity == 56, "new tools pane default");
            fresh.Profiles["codex"].ToolsOpacity=83;
            fresh.Profiles["claude"].ToolsOpacity=-1;
            fresh.Profiles["antigravity"].ToolsOpacity=102;
            Require(fresh.Profiles["codex"].Composer == 54, "new composer follows bubble");
            fresh.Normalize();
            fresh.Save(path);
            Require(Load(path, false).Profiles["codex"].Composer == 54, "new composer changed on first save");
            var panels=Load(path,false).Profiles;
            Require(panels["codex"].ToolsOpacity==83 && panels["claude"].ToolsOpacity==0 &&
                panels["antigravity"].ToolsOpacity==100, "independent tools pane opacity and limits");

            File.WriteAllText(path, @"{""Profiles"":{
                ""codex"":{""Bubble"":19,""PanelOpacity"":93},""antigravity"":{""Composer"":0,""Bubble"":41},
                ""claude"":{""Bubble"":88,""Composer"":54},""terminal"":{""Bubble"":500}}}");
            var data = Load(path, false);
            var codex = data.Profiles["codex"];
            Require(codex.Composer == 19 && codex.PanelOpacity == 93 && !codex.BaseRegions && codex.BaseStrength == 7 &&
                data.Profiles["antigravity"].Composer == 0 && data.Profiles["claude"].Composer == 54 &&
                data.Profiles["terminal"].Composer == 100, "legacy composer migration or explicit override");
            codex.Bubble = 72;
            data.Normalize();
            data.Save(path);
            data = Load(path, false);
            Require(data.Profiles["codex"].Composer == 19 && data.Profiles["codex"].Bubble == 72,
                "composer migrated more than once");

            foreach (int raw in Enumerable.Range(-1, 103).Concat(new[] { Int32.MinValue, Int32.MaxValue }))
            {
                var p = new Profile { Composer = raw, Topbar = raw, RegionSide = raw, RegionTop = raw,
                    RegionBottom = raw, SidePercent = raw, TopPercent = raw, BottomPercent = raw };
                p.Normalize();
                int percent = Math.Max(0, Math.Min(100, raw));
                Require(p.Composer == percent && p.Topbar == percent && p.RegionSide == percent &&
                    p.RegionTop == percent && p.RegionBottom == percent && p.SidePercent == Math.Min(70, percent) &&
                    p.TopPercent == Math.Min(25, percent) && p.BottomPercent == Math.Min(45, percent),
                    "opacity or region limits at " + raw);
            }

            string[] apps = { "codex", "claude", "antigravity" };
            for (int i = 0; i < apps.Length; i++)
            {
                var p = data.Profiles[apps[i]];
                p.Composer = 11 + i;
                p.Topbar = 21 + i;
                p.RegionSide = 31 + i;
                p.RegionTop = 41 + i;
                p.RegionBottom = 51 + i;
                p.SidePercent = 61 + i;
                p.TopPercent = 4 + i;
                p.BottomPercent = 34 + i;
                p.BaseRegions = i != 1;
            }
            data.Save(path);
            var loaded = Load(path, false);
            for (int i = 0; i < apps.Length; i++)
            {
                var p = loaded.Profiles[apps[i]];
                Require(p.Composer == 11 + i && p.Topbar == 21 + i && p.RegionSide == 31 + i &&
                    p.RegionTop == 41 + i && p.RegionBottom == 51 + i && p.SidePercent == 61 + i &&
                    p.TopPercent == 4 + i && p.BottomPercent == 34 + i && p.BaseRegions == (i != 1) &&
                    !p.UseBase && !p.BaseAllowed && !p.PageLayer, "region settings for " + apps[i]);
            }
        }

        private static void RegionVisibility()
        {
            var p = new Profile { BaseAllowed = true, BaseMode = true, Strength = 0 };
            for (int opacity = 0; opacity <= 100; opacity++)
            {
                p.PanelOpacity = opacity;
                Require(p.BaseStrength == 100 - opacity && p.Hidden == (opacity == 100), "uniform base opacity");
            }
            p.BaseRegions = true;
            // Each bit is an area. The main panel is always present, even with all edge regions enabled.
            for (int edges = 0; edges < 32; edges++)
            for (int translucent = 0; translucent < 64; translucent++)
            {
                p.SidePercent = (edges & 1) == 0 ? 0 : 70;
                p.TopPercent = (edges & 2) == 0 ? 0 : 25;
                p.BottomPercent = (edges & 4) == 0 ? 0 : 45;
                p.FooterPercent = (edges & 8) == 0 ? 0 : 15;
                p.ToolsPercent = (edges & 16) == 0 ? 0 : 20;
                p.RegionSide = (translucent & 1) == 0 ? 100 : 99;
                p.RegionTop = (translucent & 2) == 0 ? 100 : 0;
                p.RegionBottom = (translucent & 4) == 0 ? 100 : 54;
                p.RegionFooter = (translucent & 8) == 0 ? 100 : 33;
                p.RegionTools = (translucent & 16) == 0 ? 100 : 1;
                p.PanelOpacity = (translucent & 32) == 0 ? 100 : 99;
                bool visible = ((edges | 32) & translucent) != 0;
                Require(p.BaseStrength == (visible ? 100 : 0) && p.Hidden == !visible,
                    "region visibility for " + edges + "/" + translucent);
                p.OverlaySide = 100 - p.RegionSide;
                p.OverlayTop = Math.Min(85, 100 - p.RegionTop);
                p.OverlayBottom = 100 - p.RegionBottom;
                p.OverlayFooter = 100 - p.RegionFooter;
                p.OverlayTools = Math.Min(85, 100 - p.RegionTools);
                p.Strength = 100 - p.PanelOpacity;
                p.OverlayRegions = true;
                Require(p.OverlayHidden == !visible, "overlay visibility for " + edges + "/" + translucent);
            }
            p.Strength = 0;
            p.OverlayRegions = false;
            p.BaseMode = false;
            Require(p.Hidden, "regions overrode zero overlay strength");
            p.BaseMode = p.PageOnly = true;
            p.Shade = 100;
            Require(p.Hidden && !p.UseBase, "regions overrode page shading");
        }

        private static void PageFrameRates(string path)
        {
            int[] allowed = { 15, 24, 30, 45, 60 };
            Require(new Profile().PageFps == 30, "default page frame rate");
            foreach (int raw in Enumerable.Range(-1, 123).Concat(new[] { Int32.MinValue, Int32.MaxValue }))
            {
                bool valid = allowed.Contains(raw);
                Require(Profile.ValidFps(raw) == valid, "page frame rate whitelist at " + raw);
                var profile = new Profile { PageFps = raw };
                profile.Normalize();
                Require(profile.PageFps == (valid ? raw : 30), "page frame rate normalization at " + raw);
            }
            File.WriteAllText(path, @"{""Profiles"":{""codex"":{""PageFps"":59,""Shade"":47},""antigravity"":{""Blur"":6}}}");
            var data = Load(path, false);
            Require(data.Profiles.Values.All(p => p.PageFps == 30) && data.Profiles["codex"].Shade == 47 &&
                data.Profiles["antigravity"].Blur == 6, "invalid or missing frame rate changed existing settings");
            for (int i = 0; i < allowed.Length; i++)
            {
                int other = allowed[(i + 1) % allowed.Length];
                data.Profiles["codex"].PageFps = allowed[i];
                data.Profiles["antigravity"].PageFps = other;
                data.Save(path);
                data = Load(path, false);
                Require(data.Profiles["codex"].PageFps == allowed[i] && data.Profiles["antigravity"].PageFps == other &&
                    data.Profiles.Values.All(p => !p.PageLayer), "independent page frame rates at " + allowed[i]);
            }
        }

        private static void PageSettings(string path)
        {
            File.WriteAllText(path, @"{""Profiles"":{
                ""codex"":{""Strength"":24,""BaseAllowed"":true,""BaseMode"":true,""PanelOpacity"":59},
                ""claude"":{""Strength"":18,""LightBoost"":true}}}");
            var old = Load(path, false);
            Require(old.Profiles.Values.All(LayerDefaults) && old.Profiles["codex"].UseBase &&
                old.Profiles["codex"].PanelOpacity == 59 && old.Profiles["codex"].Strength == 24 &&
                old.Profiles["claude"].Strength == 18 && old.Profiles["claude"].LightBoost, "pre-layer migration");

            foreach (int raw in Enumerable.Range(-1, 103).Concat(new[] { Int32.MinValue, Int32.MaxValue }))
            {
                var p = new Profile { PageOnly = true, BaseAllowed = true, BaseMode = true, PanelOpacity = 100,
                    Strength = 0, Shade = raw, Area = raw, Sidebar = raw, Bubble = raw, Blur = raw, Softness = raw };
                p.Normalize();
                int percent = Math.Max(0, Math.Min(100, raw));
                Require(p.Shade == percent && p.Area == percent && p.Sidebar == percent && p.Bubble == percent &&
                    p.Blur == Math.Min(16, percent) && p.Softness == Math.Min(12, percent), "layer limits at " + raw);
                Require(!p.UseBase && p.Hidden == (percent == 100), "waiting page inherited base visibility");
                p.PageOnly = false;
                p.PageLayer = true;
                Require(!p.UseBase && p.Hidden == (percent == 100), "active page inherited base visibility");
            }

            // Disconnected page preferences may survive a restart. A connection cannot come from JSON.
            File.WriteAllText(path, @"{""Profiles"":{
                ""codex"":{""PageLayer"":true,""PageOnly"":true,""Shade"":-4,""Sidebar"":200,""Blur"":30},
                ""antigravity"":{""pageLayer"":true,""Area"":-1,""Bubble"":105,""Softness"":99},
                ""claude"":{""PageLayer"":true,""PageOnly"":true},""terminal"":{""PageOnly"":true}}}");
            var data = Load(path, false);
            var codex = data.Profiles["codex"];
            var ag = data.Profiles["antigravity"];
            Require(data.Profiles.Values.All(p => !p.PageLayer) && codex.PageOnly && !ag.PageOnly &&
                !data.Profiles["claude"].PageOnly && !data.Profiles["terminal"].PageOnly, "page session imported");
            Require(codex.Shade == 0 && codex.Sidebar == 100 && codex.Blur == 16 &&
                ag.Area == 0 && ag.Bubble == 100 && ag.Softness == 12, "layer limits on read");
            foreach (var p in data.Profiles.Values) p.PageOnly = p.PageLayer = true;
            data.Normalize();
            Require(codex.PageLayer && ag.PageLayer && data.Profiles.Where(p => p.Key == "claude" || p.Key == "terminal")
                .All(p => !p.Value.PageLayer && !p.Value.PageOnly), "page support by client");
            codex.Shade = 37;
            codex.Area = 28;
            codex.Softness = 0;
            ag.Blur = 14;
            ag.Sidebar = 19;
            data.Profiles["claude"].Softness = 8;
            data.Save(path);
            Require(File.ReadAllText(path).IndexOf("\"PageLayer\"", StringComparison.OrdinalIgnoreCase) < 0 &&
                codex.PageLayer && ag.PageLayer, "save persisted or disconnected a live page");
            var loaded = Load(path, false).Profiles;
            Require(loaded.Values.All(p => !p.PageLayer && !p.UseBase) && loaded["codex"].PageOnly &&
                loaded["antigravity"].PageOnly && !loaded["claude"].PageOnly && !loaded["terminal"].PageOnly,
                "page preference and runtime state conflated after reload");
            Require(loaded["codex"].Shade == 37 && loaded["codex"].Area == 28 && loaded["codex"].Sidebar == 100 &&
                loaded["codex"].Blur == 16 && loaded["codex"].Softness == 0 && loaded["antigravity"].Area == 0 &&
                loaded["antigravity"].Bubble == 100 && loaded["antigravity"].Blur == 14 &&
                loaded["antigravity"].Sidebar == 19 && loaded["antigravity"].Softness == 12 &&
                loaded["claude"].Softness == 8, "independent layer and base values");
            File.WriteAllText(path, "{");
            var backup = Load(path, true);
            Require(backup.Profiles["codex"].PageOnly && backup.Profiles.Values.All(p => !p.PageLayer && !p.UseBase),
                "backup brought a page session back online");
        }

        private static void RevocationProtection(string path)
        {
            var settings = Version(1);
            foreach (string id in new[] { "claude", "codex", "antigravity" })
                settings.Profiles[id].BaseAllowed = settings.Profiles[id].BaseMode = true;
            settings.Save(path);
            var stale = Load(path, false);
            string marker = path + ".codex.revoked";
            settings.RevokeBase("codex");
            Require(!settings.Profiles["codex"].UseBase && settings.BaseRevocationPending &&
                settings.BaseRevocationAtRisk, "revocation must take effect before saving");
            bool failed = false;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { settings.Save(path); }
                catch (IOException) { failed = true; }
            }
            Require(failed && settings.BaseRevocationPending && !settings.BaseRevocationAtRisk &&
                File.Exists(marker), "locked primary lost revocation");
            byte[] first = File.ReadAllBytes(marker);
            stale.Save(path);
            var observed = Load(path, false);
            var delayed = Load(path, false);
            Require(first.Length == 16 && first.SequenceEqual(File.ReadAllBytes(marker)) &&
                !observed.Profiles["codex"].BaseAllowed && !observed.Profiles["codex"].BaseMode &&
                observed.Profiles["claude"].UseBase && observed.Profiles["antigravity"].UseBase,
                "stale writer bypassed the per-client denial");

            // Only a new grant from a process that observed this denial can lift it.
            observed.Profiles["codex"].BaseAllowed = true;
            failed = false;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { observed.Save(path); }
                catch (IOException) { failed = true; }
            }
            Require(failed && !observed.Profiles["codex"].BaseAllowed && first.SequenceEqual(File.ReadAllBytes(marker)) &&
                !Load(path, false).Profiles["codex"].BaseAllowed, "failed grant removed the denial");
            observed.Save(path);
            Require(File.Exists(marker) && !Load(path,false).Profiles["codex"].UseBase,
                "a later unrelated save must not retry the failed grant");
            // A failed disk write requires a new affirmative action.
            observed.Profiles["codex"].BaseAllowed = true;
            observed.Save(path);
            var latest = Load(path, false);
            Require(!File.Exists(marker) && latest.Profiles["codex"].BaseAllowed && !latest.Profiles["codex"].BaseMode,
                "fresh grant failed or activated capture");
            latest.RevokeBase("codex");
            latest.Save(path);
            byte[] second = File.ReadAllBytes(marker);
            Require(!first.SequenceEqual(second) && !latest.BaseRevocationPending && !latest.BaseRevocationAtRisk,
                "new denial did not receive a fresh version");
            delayed.Profiles["codex"].BaseAllowed = true;
            failed = false;
            try { delayed.Save(path); }
            catch (InvalidDataException) { failed = true; }
            string warning;
            Require(failed && !delayed.Profiles["codex"].BaseAllowed && second.SequenceEqual(File.ReadAllBytes(marker)) &&
                !Preferences.Load(path, out warning).Profiles["codex"].BaseAllowed, "earlier grant overrode a newer revocation");
            stale.Save(path);
            var retry = Load(path, false);
            retry.Profiles["codex"].BaseAllowed = true;
            failed = false;
            using (File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { retry.Save(path); }
                catch (IOException) { failed = true; }
            }
            Require(failed && !retry.Profiles["codex"].BaseAllowed &&
                !Preferences.Load(path, out warning).Profiles["codex"].BaseAllowed && second.SequenceEqual(File.ReadAllBytes(marker)),
                "undeletable denial allowed reauthorization");
            retry.Save(path);
            Require(!Load(path, false).Profiles["codex"].BaseAllowed && File.Exists(marker),
                "unrelated save retried grant after marker release");
            using (File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Require(!Load(path, true).Profiles["codex"].BaseAllowed, "locked denial restored a grant");
                retry.Profiles["codex"].BaseAllowed = true;
                failed = false;
                try { retry.Save(path); }
                catch (InvalidDataException) { failed = true; }
                Require(failed && !retry.Profiles["codex"].BaseAllowed, "unreadable denial allowed reauthorization");
            }
            Require(!Load(path, false).Profiles["codex"].BaseAllowed && second.SequenceEqual(File.ReadAllBytes(marker)),
                "denial changed after read failure");
            File.WriteAllBytes(marker, new byte[] { 1, 2, 3 });
            Require(!Load(path, true).Profiles["codex"].BaseAllowed, "damaged denial restored a grant");
        }

        private static void RepeatedDenials(string path)
        {
            var first = Version(1);
            first.Profiles["codex"].BaseAllowed = first.Profiles["codex"].BaseMode = true;
            first.Save(path);
            var background = Load(path, false);
            var stale = Load(path, false);
            var marker = path + ".codex.revoked";
            Require(!background.ObserveDenial("codex"), "valid consent dropped");
            first.RevokeBase("codex");
            first.Save(path);
            Require(background.ObserveDenial("codex") && !background.Profiles["codex"].UseBase &&
                !background.ObserveDenial("codex"), "poll did not stop capture exactly once");
            var seen = File.ReadAllBytes(marker);
            var pending = Load(path, false);
            stale.RevokeBase("codex");
            bool blocked = false;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { stale.Save(path); } catch (IOException) { blocked = true; }
            }
            var newer = File.ReadAllBytes(marker);
            Require(blocked && !stale.BaseRevocationAtRisk && !seen.SequenceEqual(newer),
                "a second revocation reused a previous marker");
            pending.Profiles["codex"].BaseAllowed = true;
            bool rejected = false;
            try { pending.Save(path); } catch (InvalidDataException) { rejected = true; }
            Require(rejected && !pending.Profiles["codex"].BaseAllowed &&
                newer.SequenceEqual(File.ReadAllBytes(marker)), "stale reauthorization accepted");
            stale.Save(path);
            Require(!stale.BaseRevocationPending && newer.SequenceEqual(File.ReadAllBytes(marker)) &&
                !Load(path, false).Profiles["codex"].BaseAllowed, "retry replaced the current denial");
        }

        private static void Recovery(string path)
        {
            string backup = path + ".bak";
            Version(1).Save(path);
            byte[] good = File.ReadAllBytes(path);
            Version(2).Save(path);
            Require(good.SequenceEqual(File.ReadAllBytes(backup)), "backup must contain previous version");
            foreach (string bad in new[] { "", "null", "[1]", "{\"Profiles\":", "{\"Resolution\":\"no\"}" })
            {
                File.WriteAllText(path, bad);
                Require(Load(path, true).EnginePath == "test-1", "malformed primary fallback");
                Version(3).Save(path);
                Require(Load(path, false).EnginePath == "test-3" && good.SequenceEqual(File.ReadAllBytes(backup)),
                    "save after corruption destroyed good backup");
            }
            var invalid = Encoding.UTF8.GetBytes("{\"EnginePath\":\"x\"}");
            invalid[invalid.Length - 3] = 0xFF;
            File.WriteAllBytes(path, invalid);
            Require(Load(path, true).EnginePath == "test-1", "invalid UTF-8 fallback");
            File.WriteAllBytes(path, new byte[2 * 1024 * 1024 + 1]);
            Require(Load(path, true).EnginePath == "test-1", "oversized primary fallback");
            File.Delete(path);
            Require(Load(path, true).EnginePath == "test-1", "missing primary fallback");
            Version(4).Save(path);
            Require(good.SequenceEqual(File.ReadAllBytes(backup)), "missing primary damaged backup");

            bool rejected = false;
            var tooLarge = new Preferences { EnginePath = new string('甲', 750000) };
            try { tooLarge.Save(path); }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected && Load(path, false).EnginePath == "test-4" &&
                good.SequenceEqual(File.ReadAllBytes(backup)), "oversized Unicode save not refused safely");
            rejected = false;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Require(Load(path, true).EnginePath == "test-1", "locked fallback");
                try { Version(5).Save(path); }
                catch (IOException) { rejected = true; }
            }
            Require(rejected && Load(path, false).EnginePath == "test-4" &&
                good.SequenceEqual(File.ReadAllBytes(backup)), "lock violated or data lost");
            File.WriteAllText(path, "!");
            File.WriteAllText(backup, "!");
            Require(Load(path, true).SelectedApp == "codex", "both files corrupted");
        }

        private static void Concurrent(string path)
        {
            Version(0).Save(path);
            Parallel.For(1, 25, new ParallelOptions { MaxDegreeOfParallelism = 4 }, id =>
            {
                Version(id).Save(path);
                var read = Load(path, false);
                Require(read.EnginePath.StartsWith("test-", StringComparison.Ordinal), "interleaved read");
                string suffix = read.EnginePath.Substring(5);
                Require(read.Profiles.Values.All(p => p.Project == "夜空 🌓 " + suffix), "partial profile");
            });
            Require(Load(path, false).EnginePath != Load(path + ".bak", false).EnginePath,
                "serialized writers did not preserve two different versions");
        }

        private static void CheckCommands()
        {
            Require(Commands.Parse(new string[0]) == 100 && Commands.Parse(new[] { "--pause" }) == 110 &&
                Commands.Parse(new[] { "--resume" }) == 120 && Commands.Parse(new[] { "--clear", "all" }) == 145,
                "global actions");
            Require(Commands.Parse(new[] { "--exit" }) == 150 && Commands.Parse(new[] { "--exit", "all" }) == -1, "exit");
            var pending = Version(1);
            Commands.Change(pending, 150);
            Require(pending.Profiles.Values.All(p => p.Enabled), "exit preserves selections");
            var allowed = new HashSet<int> { 100, 110, 120, 130, 131, 132, 133, 134, 140, 141, 142, 143, 144, 145, 150 };
            for (int i = -1; i <= 255; i++) Require(Commands.Valid(i) == allowed.Contains(i), "request whitelist");
            foreach (var bad in new[] { null, new string[] { null }, new[] { "" }, new[] { "--pause", "codex" },
                new[] { "--resume", "" }, new[] { "--app", null }, new[] { "--app", "all" }, new[] { "--app" },
                new[] { "--clear" }, new[] { "--clear", "all", "extra" }, new[] { "open", "codex" },
                new[] { "--app", "Codex" }, new[] { "--app", "codex " }, new[] { "--clear", @"C:\file.exe" } })
                Require(Commands.Parse(bad) == -1, "accepted unsupported command");
            for (int i = 0; i < Preferences.Apps.Length; ++i)
            {
                string id = Preferences.Apps[i];
                int select = Commands.Parse(new[] { "--app", id });
                int clear = Commands.Parse(new[] { "--clear", id });
                Require(select == 130 + i && clear == 140 + i, "app identifiers");
                var prefs = Version(1);
                Commands.Change(prefs, select);
                Require(prefs.SelectedApp == id, "select app");
                Commands.Change(prefs, 110);
                Require(prefs.Paused, "pause");
                Commands.Change(prefs, 120);
                Require(!prefs.Paused, "resume");
                Commands.Change(prefs, clear);
                Require(!prefs.Profiles[id].Enabled && prefs.Profiles[id].Project == "" &&
                    prefs.Profiles[id].Strength == 22 && prefs.Profiles.Values.Count(p => p.Enabled) == 4,
                    "clear scope");
                Commands.Change(prefs, 145);
                Require(prefs.Profiles.Values.All(p => !p.Enabled && p.Project == ""), "clear all");
            }
            var missing = new Preferences { Profiles = null };
            Commands.Change(missing, 145);
            Require(missing.Profiles.Count == 5, "missing profiles during clear");
            bool rejected = false;
            try { Commands.Change(missing, 146); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "unmapped request executed");
        }
    }
}
