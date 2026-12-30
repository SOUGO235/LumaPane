using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace LumaPane.Tests
{
    internal static class UiTests
    {
        private static void Require(bool ok, string scenario)
        {
            if (!ok) throw new InvalidOperationException("UI: " + scenario);
        }

        private static void Click(Button b)
        {
            Require(b.IsEnabled, "disabled button " + b.Name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void SetCheck(CheckBox box, bool value)
        {
            Require(box.IsEnabled, "disabled checkbox " + box.Name);
            box.IsChecked = value;
            box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        }

        private static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        internal static void Selection()
        {
            var items = new List<Wallpaper> {
                new Wallpaper { Project = @"D:\Library\123\project.json" },
                new Wallpaper { Project = @"C:\My wallpaper\Tree\project.json" }
            };
            var serializer = new JavaScriptSerializer();
            var config = serializer.Serialize(new {
                test = new { general = new { wallpaperconfig = new { selectedwallpapers = new {
                    primary = new { file = "D:/library/123/scene.pkg" },
                    other = new { file = "C:/My wallpaper/Tree/web/index.html" },
                    extraneous = new { file = "Z:/not-installed/project.json" }
                }}}},
                unrelated = new { general = new { wallpaperconfig = new { selectedwallpapers = new {
                    primary = new { file = "D:/library/123/scene.pkg" }
                }}}}
            });
            Require(DesktopSelection.Match(config, "test", items).SetEquals(items.Select(x => x.Project)), "desktop selection");
            Require(DesktopSelection.Match(config, "someone-else", items).Count == 0, "foreign users excluded");
            Require(DesktopSelection.Match(config, "unrelated", items).Count == 1, "one monitor");
        }

        private static void CheckOpacity(Window w, Preferences config, string id, int expected, string mode)
        {
            string scenario = id + " " + expected + "% " + mode;
            string name = Preferences.Names[Array.IndexOf(Preferences.Apps, id)];
            Require(config.SelectedApp == id && config.Profiles[id].Strength == expected &&
                ((TextBlock)w.FindName("AppName")).Text == name, "target or profile " + scenario);
            Require(((Slider)w.FindName("OpacityControl")).Value == expected &&
                ((TextBlock)w.FindName("Level")).Text == expected + "%", "opacity controls " + scenario);
            bool cover = mode == "封面";
            Require(((TextBlock)w.FindName("ModeText")).Text == mode &&
                ((Panel)w.FindName("Sample")).Visibility == (cover ? Visibility.Collapsed : Visibility.Visible) &&
                ((TextBlock)w.FindName("SampleBody")).Text.Contains(name), "preview mode " + scenario);
            Require(Math.Abs(((Border)w.FindName("DemoArt")).Opacity - (cover ? 1 : expected / 100.0)) < 1e-8,
                "wallpaper preview " + scenario);
            var hint = (TextBlock)w.FindName("HighStrength");
            Require(hint.Visibility == (expected == 0 || expected > 40 ? Visibility.Visible : Visibility.Collapsed),
                "opacity hint " + scenario);
            if (expected == 0) Require(hint.Text.Contains("隐藏"), "hidden wallpaper hint");
            Require(((TextBlock)w.FindName("Current")).Text.Contains("向右调高") == (expected == 0),
                "ordinary slider must restore visibility by increasing opacity");
            if (expected > 40) Require(hint.Text.Contains("可读性"), "readability hint");
        }

        private static void OpacityControls(Window w, Preferences config)
        {
            var slider = (Slider)w.FindName("OpacityControl");
            var mode = (Button)w.FindName("DemoMode");
            var gentle = (Button)w.FindName("Gentle");
            var standard = (Button)w.FindName("Standard");
            var vivid = (Button)w.FindName("Vivid");
            var rich = (Button)w.FindName("Rich");
            var apps = ((Panel)w.FindName("NavApps")).Children;
            var terminal = (Button)((Panel)w.FindName("NavTerminal")).Children[0];
            Require(slider.Minimum == 0 && slider.Maximum == 85 && slider.IsSnapToTickEnabled &&
                slider.TickFrequency == 1 && slider.SmallChange == 1 && slider.LargeChange == 5, "opacity range and steps");
            Require((string)gentle.Content == "轻柔 10%" && (string)standard.Content == "标准 18%" &&
                (string)vivid.Content == "醒目 36%" && (string)rich.Content == "浓郁 52%", "opacity preset labels");
            CheckOpacity(w, config, "codex", 18, "封面");
            Click(mode);
            CheckOpacity(w, config, "codex", 18, "浅色预览");
            Click(mode);
            CheckOpacity(w, config, "codex", 18, "深色预览");
            Click(mode);
            CheckOpacity(w, config, "codex", 18, "封面");

            // Selecting a matching preset must also leave the full-opacity cover preview.
            Click(standard);
            CheckOpacity(w, config, "codex", 18, "深色预览");
            Click(gentle);
            CheckOpacity(w, config, "codex", 10, "深色预览");
            Click(mode);
            CheckOpacity(w, config, "codex", 10, "封面");
            Click(gentle);
            CheckOpacity(w, config, "codex", 10, "深色预览");
            Click(vivid);
            CheckOpacity(w, config, "codex", 36, "深色预览");
            Click(rich);
            CheckOpacity(w, config, "codex", 52, "深色预览");
            Require(rich.FontWeight == FontWeights.SemiBold && vivid.FontWeight == FontWeights.Normal, "selected preset");
            for (int i = -1; i <= 86; i++)
            {
                slider.Value = i;
                CheckOpacity(w, config, "codex", Math.Max(0, Math.Min(85, i)), "深色预览");
            }

            Click(mode);
            Click((Button)apps[0]);
            CheckOpacity(w, config, "claude", 36, "封面");
            Click(vivid);
            CheckOpacity(w, config, "claude", 36, "浅色预览");
            Click(mode);
            Click(mode);
            CheckOpacity(w, config, "claude", 36, "封面");
            slider.Value = 0;
            CheckOpacity(w, config, "claude", 0, "浅色预览");
            Click((Button)apps[1]);
            CheckOpacity(w, config, "antigravity", 18, "浅色预览");
            slider.Value = 41;
            Click(terminal);
            CheckOpacity(w, config, "terminal", 18, "浅色预览");
            slider.Value = 1;
            Require(!config.Paused && config.Profiles.Values.All(p => !p.Enabled), "opacity edit applied a wallpaper");

            Click((Button)apps[2]);
            CheckOpacity(w, config, "codex", 85, "浅色预览");
            Click((Button)apps[0]);
            CheckOpacity(w, config, "claude", 0, "浅色预览");
            Click(standard);
            CheckOpacity(w, config, "claude", 18, "浅色预览");
            Click((Button)apps[1]);
            CheckOpacity(w, config, "antigravity", 41, "浅色预览");
            Click(standard);
            Click(terminal);
            CheckOpacity(w, config, "terminal", 1, "浅色预览");
            Click(standard);
            Click((Button)apps[0]);
            CheckOpacity(w, config, "claude", 18, "浅色预览");
            Click(vivid);
            CheckOpacity(w, config, "claude", 36, "浅色预览");
            Click((Button)apps[2]);
            Click(standard);
            CheckOpacity(w, config, "codex", 18, "浅色预览");
            var all = (Button)w.FindName("LightingAll");
            Click(all);
            Require(Preferences.Apps.Take(3).All(id => config.Profiles[id].LightBoost) &&
                !config.Profiles["terminal"].LightBoost && !config.Profiles.Values.Any(p => p.Enabled) &&
                config.Profiles["claude"].Strength == 36 && config.Profiles["codex"].Strength == 18, "lighting does not apply or sync wallpapers");
            Click(all);
            Require(!config.Profiles.Values.Any(p => p.LightBoost), "reset light boost");
        }

        private static void CheckBlur(Window w, int radius)
        {
            var art = (Border)w.FindName("DemoArt");
            var effect = art.Effect as BlurEffect;
            Require(radius == 0 ? art.Effect == null : effect != null && effect.Radius == radius,
                "wallpaper blur at " + radius + " px");
            Require(((Panel)w.FindName("Sample")).Effect == null, "text blurred with wallpaper");
        }

        private static void CheckPanel(Window w, Profile profile, int opacity, bool dark)
        {
            string scenario = opacity + "% " + (dark ? "dark" : "light");
            Require(profile.BaseAllowed && profile.BaseMode && profile.UseBase && profile.PanelOpacity == opacity &&
                profile.DarkBase == dark && profile.Hidden == (opacity == 100), "base profile " + scenario);
            Require(((CheckBox)w.FindName("BaseMode")).IsChecked == true &&
                ((CheckBox)w.FindName("DarkBase")).IsChecked == dark &&
                ((Slider)w.FindName("PanelOpacity")).Value == opacity &&
                ((TextBlock)w.FindName("PanelLevel")).Text == opacity + "%", "base controls " + scenario);
            Require(((TextBlock)w.FindName("PanelHint")).Text.Contains("释放") == (opacity == 100),
                "wallpaper release hint " + scenario);
            Require(((TextBlock)w.FindName("Current")).Text.Contains("向左调低界面底色") == (opacity == 100),
                "base slider must restore visibility by decreasing fill");
            var sample = (Panel)w.FindName("Sample");
            var art = (Border)w.FindName("DemoArt");
            Require(((TextBlock)w.FindName("ModeText")).Text == (dark ? "深色预览" : "浅色预览") &&
                sample.Visibility == Visibility.Visible && Panel.GetZIndex(sample) > Panel.GetZIndex(art) &&
                sample.Effect == null && art.Effect is System.Windows.Media.Effects.BlurEffect &&
                Math.Abs(art.Opacity - (100 - opacity) / 100.0) < 1e-8,
                "base preview layering and opacity " + scenario);
            CheckBlur(w, profile.Softness);
        }

        private static readonly string[] RegionNames =
            { "RegionSide", "RegionTop", "RegionBottom", "SidePercent", "TopPercent", "BottomPercent" };

        private static void CheckRegions(Window w, Profile p, int main, int[] values)
        {
            bool hidden = main == 100 && Enumerable.Range(0, 3).All(i => values[i] == 100 || values[i + 3] == 0);
            Require(p.UseBase && p.BaseRegions && p.PanelOpacity == main && p.Hidden == hidden &&
                new[] { p.RegionSide, p.RegionTop, p.RegionBottom, p.SidePercent, p.TopPercent, p.BottomPercent }
                    .SequenceEqual(values), "independent base regions");
            Require(((CheckBox)w.FindName("BaseRegions")).IsChecked == true &&
                ((Panel)w.FindName("RegionOptions")).IsVisible && ((TextBlock)w.FindName("PanelCaption")).Text == "主区底色不透明度" &&
                AutomationProperties.GetName((Slider)w.FindName("PanelOpacity")) == "主区底色不透明度" &&
                ((TextBlock)w.FindName("PanelLevel")).Text == main + "%" &&
                ((TextBlock)w.FindName("PanelHint")).Text.Contains("释放") == hidden, "base region readout");
            Require(((TextBlock)w.FindName("Current")).Text.Contains("向左调低主区") == hidden,
                "an opaque main panel must not imply that every other region is hidden");
            for (int i = 0; i < values.Length; i++)
                Require(((Slider)w.FindName(RegionNames[i])).Value == values[i] &&
                    ((TextBlock)w.FindName(RegionNames[i] + "Level")).Text == values[i] + "%", "region slider " + i);
            var demo = (Grid)w.FindName("RegionDemo");
            Require(demo.IsVisible && !((Grid)w.FindName("LayerDemo")).IsVisible &&
                ((Border)w.FindName("DemoArt")).Opacity == 1 && demo.ColumnDefinitions[0].Width.Value == values[3] &&
                demo.RowDefinitions[0].Height.Value == values[4] && demo.RowDefinitions[2].Height.Value == values[5] &&
                demo.RowDefinitions[1].Height.Value == 100 - values[4] - values[5] &&
                Grid.GetRowSpan((Border)w.FindName("RegionSideFill")) == 3, "region preview geometry");
            var fills = new[] { "RegionSideFill", "RegionTopFill", "RegionBottomFill", "RegionCenterFill" };
            for (int i = 0; i < fills.Length; i++)
                Require(Math.Abs(((Border)w.FindName(fills[i])).Opacity - (i == 3 ? main : values[i]) / 100.0) < 1e-8,
                    "region preview fill " + i);
            CheckBlur(w, p.Softness);
        }

        private static void RegionControls(Window w, Preferences config)
        {
            var p = config.Profiles["claude"];
            var apps = ((Panel)w.FindName("NavApps")).Children;
            var mode = (CheckBox)w.FindName("BaseMode");
            var split = (CheckBox)w.FindName("BaseRegions");
            var bounds = (Expander)w.FindName("RegionBounds");
            var sliders = RegionNames.Select(name => (Slider)w.FindName(name)).ToArray();
            int[] defaults = { 56, 38, 54, 24, 8, 18 }, limits = { 100, 100, 100, 70, 25, 45 };
            var current = (int[])defaults.Clone();
            Require(!p.BaseRegions && split.IsChecked == false && !bounds.IsVisible &&
                !((Grid)w.FindName("RegionDemo")).IsVisible, "regions should start off");
            SetCheck(split, true);
            CheckRegions(w, p, 45, defaults);
            Require(!bounds.IsExpanded, "manual edges opened by default");
            bounds.IsExpanded = true;
            for (int i = 0; i < sliders.Length; i++)
            {
                Require(sliders[i].Minimum == 0 && sliders[i].Maximum == limits[i] && sliders[i].IsSnapToTickEnabled &&
                    sliders[i].TickFrequency == 1 && !String.IsNullOrWhiteSpace(AutomationProperties.GetName(sliders[i])),
                    "region range " + i);
                foreach (int value in new[] { -1, limits[i] + 1, limits[i] / 2 })
                {
                    sliders[i].Value = value;
                    current[i] = Math.Max(0, Math.Min(limits[i], value));
                    CheckRegions(w, p, 45, current);
                }
            }
            Click((Button)w.FindName("Solid"));
            CheckRegions(w, p, 100, current);
            for (int i = 0; i < 3; i++) sliders[i].Value = current[i] = 100;
            CheckRegions(w, p, 100, current);
            for (int i = 0; i < 3; i++)
            {
                sliders[i].Value = current[i] = 0;
                CheckRegions(w, p, 100, current);
                sliders[i + 3].Value = current[i + 3] = 0;
                CheckRegions(w, p, 100, current);
                sliders[i + 3].Value = current[i + 3] = 1;
                CheckRegions(w, p, 100, current);
                sliders[i].Value = current[i] = 100;
            }
            sliders[0].Value = current[0] = 12;
            SetCheck(split, false);
            Require(!p.BaseRegions && !bounds.IsExpanded && !bounds.IsVisible &&
                ((TextBlock)w.FindName("PanelCaption")).Text == "界面底色不透明度", "region switch did not restore controls");
            CheckPanel(w, p, 100, true);
            SetCheck(split, true);
            CheckRegions(w, p, 100, current);
            Click((Button)w.FindName("DemoMode"));
            Require(!((Grid)w.FindName("RegionDemo")).IsVisible, "cover retained region masks");
            Click((Button)w.FindName("RegionReset"));
            CheckRegions(w, p, 20, defaults);
            Require(p.DarkBase && p.Softness == 7, "region reset changed desktop tone");
            sliders[0].Value = 37;
            SetCheck(mode, false);
            Require(p.BaseRegions && !((Grid)w.FindName("RegionDemo")).IsVisible && !split.IsVisible,
                "base toggle lost preferences or leaked a region preview");
            SetCheck(mode, true);
            for (int i = 1; i <= 2; i++)
            {
                var other = config.Profiles[i == 1 ? "antigravity" : "codex"];
                other.BaseAllowed = true;
                Click((Button)apps[i]);
                SetCheck(mode, true);
                Require(split.IsVisible && !other.BaseRegions, "regions leaked across clients");
                SetCheck(split, true);
                CheckRegions(w, other, 20, defaults);
                SetCheck(split, false);
                Click((Button)w.FindName("RevokeBase"));
            }
            Click((Button)apps[0]);
            current = (int[])defaults.Clone();
            current[0] = 37;
            CheckRegions(w, p, 20, current);
            SetCheck(split, false);
            Click((Button)w.FindName("SoftGlass"));
            CheckPanel(w, p, 45, true);
        }

        private static void BaseControls(Window w, Preferences config)
        {
            var apps = ((Panel)w.FindName("NavApps")).Children;
            var mode = (CheckBox)w.FindName("BaseMode");
            var dark = (CheckBox)w.FindName("DarkBase");
            var revoke = (Button)w.FindName("RevokeBase");
            var slider = (Slider)w.FindName("PanelOpacity");
            var row = (Panel)w.FindName("BaseRow");
            var options = (Panel)w.FindName("BaseOptions");
            var overlay = (Panel)w.FindName("OverlayOptions");
            var light = (Panel)w.FindName("LightRow");
            Require(row.Visibility == Visibility.Visible && mode.IsChecked == false &&
                options.Visibility == Visibility.Collapsed && revoke.Visibility == Visibility.Collapsed,
                "base mode must start off");

            // The isolated shell receives a synthetic grant. Never interact with the permission dialog.
            var claude = config.Profiles["claude"];
            claude.BaseAllowed = true;
            Click((Button)apps[0]);
            Require(config.SelectedApp == "claude" && revoke.Visibility == Visibility.Visible &&
                mode.IsChecked == false && overlay.Visibility == Visibility.Visible, "grant alone changed the mode");
            SetCheck(mode, true);
            Require(options.Visibility == Visibility.Visible && overlay.Visibility == Visibility.Collapsed &&
                light.Visibility == Visibility.Collapsed, "base and overlay controls overlap");
            var fast = (CheckBox)w.FindName("FastBase");
            Require(fast.IsVisible && !claude.FastBase && fast.IsChecked==false, "high rate should be opt-in");
            SetCheck(fast,true);
            Require(claude.FastBase && !config.Profiles["codex"].FastBase && claude.UseBase,
                "fast background must stay local to the authorized target");
            SetCheck(fast,false);
            Require(slider.Minimum == 0 && slider.Maximum == 100 && slider.IsSnapToTickEnabled &&
                slider.TickFrequency == 1 && slider.SmallChange == 1 && slider.LargeChange == 5, "panel range and steps");
            CheckPanel(w, claude, 20, false);
            var softness = (Slider)w.FindName("Softness");
            Require(softness.Minimum == 0 && softness.Maximum == 12 && softness.Value == 3 &&
                softness.IsSnapToTickEnabled && softness.TickFrequency == 1 &&
                softness.SmallChange == 1 && softness.LargeChange == 2, "desktop softness range and steps");
            for (int i = -1; i <= 13; i++)
            {
                softness.Value = i;
                int expected = Math.Max(0, Math.Min(12, i));
                Require(softness.Value == expected && claude.Softness == expected && claude.PanelOpacity == 20 &&
                    claude.Blur == 3 && ((TextBlock)w.FindName("SoftnessLevel")).Text == expected + " px",
                    "desktop softness changed unrelated values at " + i);
                CheckBlur(w, expected);
            }
            softness.Value = 7;

            var presets = new[] { "Bare", "ClearGlass", "SoftGlass", "Solid" }.Select(n => (Button)w.FindName(n)).ToArray();
            int[] levels = { 0, 20, 45, 100 };
            for (int i = 0; i < presets.Length; i++)
            {
                Click(presets[i]);
                CheckPanel(w, claude, levels[i], false);
                Require((string)presets[i].Content == levels[i] + "%" && presets[i].FontWeight == FontWeights.SemiBold &&
                    presets.Count(p => p.FontWeight == FontWeights.SemiBold) == 1, "base preset " + levels[i]);
            }
            for (int i = -1; i <= 101; i++)
            {
                slider.Value = i;
                CheckPanel(w, claude, Math.Max(0, Math.Min(100, i)), false);
            }
            SetCheck(dark, true);
            Click(presets[2]);
            CheckPanel(w, claude, 45, true);
            Click((Button)w.FindName("DemoMode"));
            Require(((TextBlock)w.FindName("ModeText")).Text == "封面", "base cover preview");
            CheckBlur(w, 0);
            Click(presets[2]);
            CheckPanel(w, claude, 45, true);

            RegionControls(w, config);
            Click((Button)apps[1]);
            Require(row.Visibility == Visibility.Visible && revoke.Visibility == Visibility.Collapsed &&
                options.Visibility == Visibility.Collapsed && mode.IsChecked == false && dark.IsChecked == false &&
                slider.Value == 20 && softness.Value == 3 && !config.Profiles["antigravity"].BaseAllowed,
                "base controls leaked across apps");
            Click((Button)((Panel)w.FindName("NavTerminal")).Children[0]);
            Require(config.SelectedApp == "terminal" && row.Visibility == Visibility.Collapsed &&
                options.Visibility == Visibility.Collapsed && overlay.Visibility == Visibility.Visible &&
                revoke.Visibility == Visibility.Collapsed && !config.Profiles["terminal"].BaseAllowed,
                "terminal offered base mode");
            // Even synthetic events on controls hidden by the terminal view must have no effect.
            SetCheck(mode, true);
            slider.Value = 70;
            softness.Value = 5;
            SetCheck((CheckBox)w.FindName("BaseRegions"), true);
            ((Slider)w.FindName("RegionTop")).Value = 92;
            Click(presets[0]);
            var terminal = config.Profiles["terminal"];
            Require(!terminal.BaseAllowed && !terminal.BaseMode && terminal.PanelOpacity == 20 && terminal.Softness == 3 &&
                !terminal.BaseRegions && terminal.RegionTop == 38,
                "hidden base controls affected the terminal");
            Click((Button)apps[0]);
            Require(softness.Value == 7 && claude.Softness == 7, "desktop softness lost when switching clients");
            CheckPanel(w, claude, 45, true);
            SetCheck(mode, false);
            Require(claude.BaseAllowed && !claude.BaseMode && revoke.Visibility == Visibility.Visible &&
                options.Visibility == Visibility.Collapsed && overlay.Visibility == Visibility.Visible &&
                light.Visibility == Visibility.Visible, "turning off revoked base permission");
            CheckOpacity(w, config, "claude", 36, "深色预览");
            SetCheck(mode, true);
            CheckPanel(w, claude, 45, true);
            SetCheck(dark, false);
            CheckPanel(w, claude, 45, false);
            Click(revoke);
            Require(!claude.BaseAllowed && !claude.BaseMode && mode.IsChecked == false &&
                revoke.Visibility == Visibility.Collapsed && options.Visibility == Visibility.Collapsed &&
                overlay.Visibility == Visibility.Visible && light.Visibility == Visibility.Visible &&
                ((Panel)w.FindName("Sample")).Effect == null, "revoke did not restore overlay controls");
            Require(config.BaseRevocationPending && claude.Softness == 7, "revocation changed desktop tuning");
            CheckBlur(w, 0);
            // The isolated shell declines new requests without showing the system dialog.
            SetCheck(mode, true);
            Require(!claude.BaseAllowed && !claude.BaseMode && mode.IsChecked == false &&
                options.Visibility == Visibility.Collapsed, "revoked grant silently reactivated");
            CheckOpacity(w, config, "claude", 36, "浅色预览");
            Click((Button)apps[2]);
            Require(config.Profiles.Values.All(p => !p.BaseAllowed && !p.BaseMode && !p.Enabled && !p.LightBoost),
                "base controls applied a wallpaper or left a grant");
            CheckOpacity(w, config, "codex", 18, "浅色预览");
        }

        private static void CheckLayers(Window w, Profile p, int[] values, bool light)
        {
            var levels = ((Panel)w.FindName("LayerLevels")).Children;
            Require(p.PageOnly && !p.UseBase && p.Hidden == (values[0] == 100) &&
                new[] { p.Shade, p.Area, p.Sidebar, p.ToolsOpacity, p.Topbar, p.Bubble, p.Composer, p.Blur }
                    .SequenceEqual(values), "page tuning");
            for (int i = 0; i < values.Length; i++)
            {
                var heading = (DockPanel)levels[2 * i];
                var slider = (Slider)levels[2 * i + 1];
                Require(slider.Value == values[i] && ((TextBlock)heading.Children[0]).Text ==
                    values[i] + (i == 7 ? " px" : "%"), "layer readout " + i);
            }
            var demo = (Grid)w.FindName("LayerDemo");
            var art = (Border)w.FindName("DemoArt");
            var sample = (Panel)w.FindName("Sample");
            Require(demo.Visibility == Visibility.Visible && Panel.GetZIndex(art) < Panel.GetZIndex(demo) &&
                Panel.GetZIndex(demo) < Panel.GetZIndex(sample) && sample.Visibility == Visibility.Visible &&
                ((TextBlock)w.FindName("ModeText")).Text == (light ? "浅色预览" : "深色预览"), "layer order");
            var side = (Border)w.FindName("LayerSide");
            Require(!side.IsAncestorOf((Border)w.FindName("LayerLine")), "sidebar controls faded with its background");
            var center = (Border)w.FindName("LayerCenter");
            var tools = (Border)w.FindName("LayerToolsFill");
            var top = (Border)w.FindName("LayerTopbar");
            var user = (Border)w.FindName("LayerBubble");
            var input = (Border)w.FindName("LayerInput");
            Color fill = light ? Colors.White : Color.FromRgb(19, 21, 25);
            Color bubble = light ? Color.FromRgb(244, 246, 248) : Color.FromRgb(26, 27, 33);
            Color composer = bubble;
            bubble.A = (byte)Math.Round(255m * values[5] / 100m, MidpointRounding.AwayFromZero);
            composer.A = (byte)Math.Round(255m * values[6] / 100m, MidpointRounding.AwayFromZero);
            if (tools.IsVisible)
                Require(((SolidColorBrush)tools.Background).Color == fill &&
                    Math.Abs(tools.Opacity - values[3] / 100.0) < 1e-8, "separate tool panel fill");
            Require(((SolidColorBrush)side.Background).Color == fill && ((SolidColorBrush)center.Background).Color == fill &&
                ((SolidColorBrush)top.Background).Color == fill && ((SolidColorBrush)input.Background).Color == composer &&
                ((SolidColorBrush)user.Background).Color == bubble, "layer RGB or separate input and user alpha");
            Require(Math.Abs(art.Opacity - (100 - values[0]) / 100.0) < 1e-8 &&
                Math.Abs(center.Opacity - values[1] / 100.0) < 1e-8 &&
                Math.Abs(side.Opacity - values[2] / 100.0) < 1e-8 &&
                Math.Abs(top.Opacity - values[4] / 100.0) < 1e-8, "wallpaper, center, sidebar and top bar opacity");
            CheckBlur(w, values[7]);
        }

        private static void CheckLayerRate(Window w, Profile p, int expected)
        {
            var rates = ((Panel)w.FindName("LayerRates")).Children.OfType<Button>().ToArray();
            int[] choices = { 15, 24, 30, 45, 60 };
            Require(p.PageFps == expected && rates.Length == choices.Length &&
                ((TextBlock)w.FindName("LayerRateValue")).Text == expected + " 帧/秒", "page rate " + expected);
            for (int i = 0; i < choices.Length; i++)
            {
                bool selected = choices[i] == expected;
                Require((string)rates[i].Content == choices[i].ToString() &&
                    AutomationProperties.GetName(rates[i]) == "动态壁纸帧率上限 " + choices[i] + " 帧/秒" &&
                    AutomationProperties.GetItemStatus(rates[i]) == (selected ? "已选中" : "") &&
                    (rates[i].FontWeight == FontWeights.SemiBold) == selected, "rate button " + choices[i]);
            }
        }

        private static void PageControls(Window w, Preferences config)
        {
            var apps = ((Panel)w.FindName("NavApps")).Children;
            var row = (Panel)w.FindName("LayerRow");
            var options = (Panel)w.FindName("LayerOptions");
            var demo = (Panel)w.FindName("LayerDemo");
            var overlay = (Panel)w.FindName("OverlayOptions");
            var levels = ((Panel)w.FindName("LayerLevels")).Children;
            var sliders = levels.OfType<Slider>().ToArray();
            var rates = ((Panel)w.FindName("LayerRates")).Children.OfType<Button>().ToArray();
            var start = (Button)w.FindName("LayerStart");
            var stop = (Button)w.FindName("LayerStop");
            var info = (TextBlock)w.FindName("LayerInfo");
            var mode = (Button)w.FindName("DemoMode");
            var codex = config.Profiles["codex"];
            var ag = config.Profiles["antigravity"];
            int[] defaults = { 28, 18, 56, 56, 38, 54, 54, 3 };
            Require(config.SelectedApp == "codex" && row.Visibility == Visibility.Visible &&
                options.Visibility == Visibility.Collapsed && demo.Visibility == Visibility.Collapsed &&
                !codex.PageOnly && !codex.PageLayer && sliders.Length == 8 && levels.Count == 16 &&
                codex.PageFps == 30 && ag.PageFps == 30 && rates.Length == 5 && !rates[0].IsVisible, "page defaults");

            // Model an existing connection only. No launch, process, capture or pipe is needed.
            codex.PageOnly = codex.PageLayer = codex.BaseAllowed = true;
            Click((Button)apps[2]);
            Require(options.Visibility == Visibility.Visible && overlay.Visibility == Visibility.Collapsed &&
                ((Panel)w.FindName("BaseOptions")).Visibility == Visibility.Collapsed &&
                ((CheckBox)w.FindName("BaseMode")).Visibility == Visibility.Collapsed &&
                ((Panel)w.FindName("LightRow")).Visibility == Visibility.Collapsed &&
                (string)start.Content == "断开分层" && info.Text.Contains("已连接"), "connected page controls");
            var revoke = (Button)w.FindName("RevokeBase");
            Require(revoke.Visibility == Visibility.Visible, "page mode hid an existing base grant");
            Click(revoke);
            Require(!codex.BaseAllowed && codex.PageLayer && revoke.Visibility == Visibility.Collapsed &&
                ((Panel)w.FindName("BaseRow")).Visibility == Visibility.Collapsed, "revocation broke the page session");
            CheckLayers(w, codex, defaults, true);
            CheckLayerRate(w, codex, 30);
            int[] caps = { 15, 24, 30, 45, 60 };
            for (int i = 0; i < caps.Length; i++)
            {
                Click(rates[i]);
                CheckLayerRate(w, codex, caps[i]);
                CheckLayers(w, codex, defaults, true);
                Require(ag.PageFps == 30 && codex.PageLayer && info.Text.Contains("已连接"), "rate switched clients or status");
            }
            var current = (int[])defaults.Clone();
            string[] labels = { "壁纸遮罩", "会话区底色", "侧栏底色", "工具面板底色", "顶部栏底色", "用户气泡底色", "输入框底色", "壁纸柔化" };
            for (int i = 0; i < sliders.Length; i++)
            {
                var slider = sliders[i];
                int max = i == 7 ? 16 : 100;
                Require(slider.Minimum == 0 && slider.Maximum == max && slider.IsSnapToTickEnabled &&
                    slider.TickFrequency == 1 && slider.SmallChange == 1 && slider.LargeChange == (i == 7 ? 2 : 5) &&
                    AutomationProperties.GetName(slider) == labels[i], "page slider " + i);
                for (int raw = -1; raw <= max + 1; raw++)
                {
                    slider.Value = raw;
                    current[i] = Math.Max(0, Math.Min(max, raw));
                    CheckLayers(w, codex, current, true);
                    if (i == 0)
                        Require(((TextBlock)w.FindName("Current")).Text.Contains("向左调低遮罩") == (current[0] == 100),
                            "page slider must restore visibility by decreasing shade");
                }
                slider.Value = current[i] = i == 7 ? 11 : 10 + 11 * i;
                CheckLayers(w, codex, current, true);
            }
            Click(mode);
            CheckLayers(w, codex, current, false);
            Click(mode);
            Require(demo.Visibility == Visibility.Collapsed && ((Border)w.FindName("DemoArt")).Opacity == 1,
                "page cover preview still tinted");
            CheckBlur(w, 0);
            sliders[3].Value = current[3] = 50;
            CheckLayers(w, codex, current, false);
            Click(mode);
            Click(mode);
            CheckLayers(w, codex, current, true);

            Click((Button)apps[0]);
            Require(row.Visibility == Visibility.Collapsed && options.Visibility == Visibility.Collapsed &&
                demo.Visibility == Visibility.Collapsed && overlay.Visibility == Visibility.Visible &&
                !config.Profiles["claude"].PageOnly && ((Slider)w.FindName("Softness")).Value == 7,
                "Claude inherited page controls or lost base softness");
            CheckOpacity(w, config, "claude", 36, "浅色预览");
            Click(rates[0]);
            Require(!rates[0].IsVisible && config.Profiles["claude"].PageFps == 30, "Claude accepted a page rate");
            Click((Button)((Panel)w.FindName("NavTerminal")).Children[0]);
            Click(rates[1]);
            Require(row.Visibility == Visibility.Collapsed && demo.Visibility == Visibility.Collapsed &&
                !config.Profiles["terminal"].PageLayer && config.Profiles["terminal"].PageFps == 30,
                "terminal offered page mode");

            ag.PageOnly = ag.PageLayer = true;
            var agDefaults = (int[])defaults.Clone();
            agDefaults[3] = ag.ToolsOpacity = 17;
            agDefaults[5] = ag.Bubble = 71;
            Click((Button)apps[1]);
            Require(AutomationProperties.GetName(sliders[6]) == "输入框底色" && sliders[6].IsVisible &&
                sliders[5].Visibility == Visibility.Collapsed && levels[10].Visibility == Visibility.Collapsed &&
                sliders[3].Visibility == Visibility.Collapsed && levels[6].Visibility == Visibility.Collapsed &&
                !((Border)w.FindName("LayerBubble")).IsVisible && !((Grid)w.FindName("LayerTools")).IsVisible,
                "Antigravity exposed a Codex-only layer");
            sliders[5].Value = 3;
            sliders[3].Value = 99;
            Require(ag.Bubble == 71 && ag.ToolsOpacity == 17, "hidden Antigravity layers changed");
            Click((Button)w.FindName("LayerClassic"));
            CheckLayers(w, ag, agDefaults, true);
            CheckLayerRate(w, ag, 30);
            Click(rates[3]);
            CheckLayerRate(w, ag, 45);
            int[] other = { 61, 72, 83, 17, 21, 71, 94, 0 };
            for (int i = 0; i < sliders.Length; i++) sliders[i].Value = other[i];
            CheckLayers(w, ag, other, true);
            Click((Button)apps[2]);
            Require(sliders[5].IsVisible && levels[10].IsVisible && ((Border)w.FindName("LayerBubble")).IsVisible &&
                sliders[3].IsVisible && levels[6].IsVisible && ((Grid)w.FindName("LayerTools")).IsVisible &&
                sliders[6].IsVisible && AutomationProperties.GetName(sliders[5]) == labels[5], "Codex bubble, tools and input");
            CheckLayers(w, codex, current, true);
            CheckLayerRate(w, codex, 60);
            Click((Button)w.FindName("LayerClassic"));
            CheckLayers(w, codex, defaults, true);
            CheckLayerRate(w, codex, 30);
            Click(start);
            Require(!codex.PageLayer && codex.PageOnly && info.Text.Contains("等待") &&
                (string)start.Content == "分层启动" && options.Visibility == Visibility.Visible,
                "disconnect lost preferences or retained session");
            var currentHint = (TextBlock)w.FindName("Current");
            Require(currentHint.Text.Contains("分层启动") && currentHint.Text.Contains("改用兼容模式") &&
                (string)((Button)w.FindName("Launch")).Content == "普通启动",
                "normal launches do not restore a disconnected page");
            sliders[0].Value = 100;
            Require(currentHint.Text.Contains("分层启动"), "adjusting a disconnected page hid the launch instructions");
            sliders[0].Value = defaults[0];
            CheckLayers(w, codex, defaults, true);
            Click(rates[1]);
            CheckLayerRate(w, codex, 24);
            Require(!codex.PageLayer && info.Text.Contains("等待"), "rate change reconnected a stopped page");
            Click(stop);
            Click(rates[4]);
            Require(!codex.PageOnly && !codex.PageLayer && options.Visibility == Visibility.Collapsed &&
                demo.Visibility == Visibility.Collapsed && overlay.Visibility == Visibility.Visible &&
                codex.PageFps == 24 && !rates[4].IsVisible &&
                !currentHint.Text.Contains("分层启动") && (string)((Button)w.FindName("Launch")).Content == "打开应用" &&
                ((CheckBox)w.FindName("BaseMode")).Visibility == Visibility.Visible, "compatibility mode not restored");
            CheckBlur(w, 0);
            Click((Button)apps[1]);
            Require(ag.PageLayer, "Codex disconnect stopped Antigravity");
            CheckLayers(w, ag, other, true);
            CheckLayerRate(w, ag, 45);
            Click(stop);
            Require(!ag.PageLayer && !ag.PageOnly && ag.Shade == other[0] && ag.Blur == other[7] &&
                ag.ToolsOpacity == 17 && ag.PageFps == 45 &&
                config.Profiles.Values.All(p => !p.Enabled && !p.BaseAllowed && !p.PageLayer && !p.PageOnly),
                "page stop lost tuning, activated a wallpaper or left a grant");
            Click((Button)apps[2]);
            CheckOpacity(w, config, "codex", 18, "浅色预览");
        }

        // Simulate commands dispatched while a modal confirmation is open.
        // No real dialog, renderer, web project or client is started.
        private static void ConfirmationOrder(Shell shell, Preferences config, Wallpaper item)
        {
            var apps = ((Panel)shell.Window.FindName("NavApps")).Children;
            var cards = ((Panel)shell.Window.FindName("Cards")).Children;
            shell.Command(110);
            int count = 0;
            Require(!shell.ConfirmSelection(item, false, false, (message, title) => {
                count++;
                shell.Command(110);
                return true;
            }) && count == 1 && config.Paused, "a newer pause must win over the old resume dialog");
            count = 0;
            Require(!shell.ConfirmSelection(item, false, true, (message, title) => {
                count++;
                Click((Button)apps[0]);
                return true;
            }) && count == 1 && config.Paused && config.SelectedApp == "claude",
                "a target switch must stop confirmation before asking to resume");
            Click((Button)apps[2]);
            Require(!shell.ConfirmSelection(item, false, false, (message, title) => {
                Click((Button)((Grid)cards[1]).Children[0]);
                return true;
            }) && config.Paused, "changing the selected wallpaper must not resume the previous project");
            Click((Button)((Grid)cards[0]).Children[0]);
            item.RequiresWebConsent = true;
            count = 0;
            Require(!shell.ConfirmSelection(item, false, true, (message, title) => ++count == 1) &&
                count == 2 && config.Paused, "cancelled sync resumed playback");
            count = 0;
            Require(shell.ConfirmSelection(item, false, false, (message, title) => { count++; return true; }) &&
                count == 2 && !config.Paused, "cancelled sync retained web consent or lost the resume prompt");
            item.RequiresWebConsent = false;
            shell.Command(120);
        }

        internal static void Run()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var config = new Preferences();
            var lib = new Library();
            for (int i = 0; i < 89; i++)
            {
                lib.Items.Add(new Wallpaper { Title = "Fixture " + i.ToString("D2"), Project = @"C:\Fixtures\" + i + @"\project.json",
                    Kind = i % 3 == 0 ? "video" : "scene", Source = "workshop", Id = (3000000 + i).ToString(),
                    CanPlay = true, Revision = "X" });
            }
            using (var shell = new Shell(config, true))
            {
                Window w = shell.Window;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.ShowActivated = false;
                w.ShowInTaskbar = false;
                w.Left = 16000; w.Top = 16000;
                w.Show();
                shell.SetCatalog(lib);
                Pump(220);
                var cards = (WrapPanel)w.FindName("Cards");
                var search = (TextBox)w.FindName("Search");
                var f = (WrapPanel)w.FindName("Filters");
                var apps = (StackPanel)w.FindName("NavApps");
                var tabs = (StackPanel)w.FindName("NavTerminal");
                Require(cards.Children.Count == 36, "page size");
                Point first = ((FrameworkElement)cards.Children[0]).TranslatePoint(new Point(), cards);
                Point third = ((FrameworkElement)cards.Children[2]).TranslatePoint(new Point(), cards);
                if (w.ActualWidth >= 1150) Require(first.Y == third.Y && third.X > first.X, "three columns on desktop");
                OpacityControls(w, config);
                BaseControls(w, config);
                PageControls(w, config);
                ConfirmationOrder(shell, config, lib.Items[0]);
                Click((Button)w.FindName("Next"));
                Click((Button)w.FindName("Next"));
                Require(cards.Children.Count == 17, "end page");
                Click((Button)w.FindName("Prev"));
                Click((Button)f.Children[2]);
                Require(cards.Children.Count == 30, "video filter");
                Click((Button)f.Children[0]);
                search.Text = "3000042";
                Pump(320);
                Require(cards.Children.Count == 1, "ID search");
                var tile = (Grid)cards.Children[0];
                Click((Button)tile.Children[0]);
                Require(((TextBlock)w.FindName("SelectedTitle")).Text == "Fixture 42", "selection");
                Click((Button)tile.Children[1]);
                Require(config.Favorites.Count == 1, "bookmark");
                Click((Button)w.FindName("ClearSearch"));
                Pump(250);
                Click((Button)f.Children[5]);
                Require(cards.Children.Count == 1, "favorites filter");
                Click((Button)apps.Children[0]);
                Require(config.SelectedApp == "claude", "Claude target");
                ((Slider)w.FindName("OpacityControl")).Value = 31;
                Click((Button)((Panel)w.FindName("Fits")).Children[2]);
                CheckOpacity(w, config, "claude", 31, "浅色预览");
                Click((Button)apps.Children[1]);
                CheckOpacity(w, config, "antigravity", 18, "浅色预览");
                Require(config.SelectedApp == "antigravity" && ((Button)w.FindName("Export")).IsVisible, "Antigravity target");
                Require(config.Profiles["claude"].Strength == 31 && config.Profiles["claude"].Fit == "stretch" &&
                    config.Profiles["antigravity"].Strength == 18, "independent properties");
                Click((Button)tabs.Children[0]);
                CheckOpacity(w, config, "terminal", 18, "浅色预览");
                Require(config.SelectedApp == "terminal" && !((Button)w.FindName("All")).IsVisible, "terminal isolation");
                Click((Button)w.FindName("Preferences"));
                Require(((Panel)w.FindName("Plugins")).Children.Count == 3, "plugin entries");
                var levels = (Panel)w.FindName("Qualities");
                var balance = (CheckBox)w.FindName("AutoBalance");
                var qualityStatus = (TextBlock)w.FindName("QualityStatus");
                var volume = (Slider)w.FindName("WallpaperVolume");
                var mute = (Button)w.FindName("MuteWallpaper");
                Require(levels.Children.Count == 4 && config.Volume == -1 && !config.Muted, "playback settings open read-only");
                Require(config.AutoBalance && balance.IsChecked == true && qualityStatus.Text == shell.QualityStatus &&
                    qualityStatus.Text.Contains("上限") && qualityStatus.Text.Contains("1080p"), "automatic quality by default");
                var fourK = (Button)levels.Children[3];
                Click(fourK);
                Require(config.Resolution == 3840 && (string)fourK.Content == "4K" && fourK.FontWeight == FontWeights.SemiBold &&
                    qualityStatus.Text == shell.QualityStatus && qualityStatus.Text.Contains("上限") &&
                    qualityStatus.Text.Contains("4K"), "4K ceiling selected");
                string balancedAt4K = qualityStatus.Text;
                SetCheck(balance, false);
                Require(!config.AutoBalance && balance.IsChecked == false && config.Resolution == 3840 &&
                    fourK.FontWeight == FontWeights.SemiBold && qualityStatus.Text == shell.QualityStatus &&
                    qualityStatus.Text.Contains("固定") && qualityStatus.Text.Contains("4K"), "fixed 4K and status");
                SetCheck(balance, true);
                Require(config.AutoBalance && balance.IsChecked == true && config.Resolution == 3840 &&
                    fourK.FontWeight == FontWeights.SemiBold && qualityStatus.Text == shell.QualityStatus &&
                    qualityStatus.Text == balancedAt4K && config.Volume == -1 && !config.Muted,
                    "resume automatic quality with the same 4K ceiling and untouched audio");
                volume.Value = 41;
                Click(mute);
                Require(config.Muted && config.Volume == 41 && volume.Value == 0, "mute preserves remembered gain");
                Click(mute);
                Require(!config.Muted && volume.Value == 41, "unmute restores gain");
                volume.Value = 0;
                Require(config.Muted && config.Volume == 41, "zero mutes");
                volume.Value = 17;
                Require(!config.Muted && config.Volume == 17 && shell.AudioVolume == 17, "positive slider releases mute");
                Click((Button)levels.Children[1]);
                Require(config.Resolution == 1920 && balance.IsChecked == true && qualityStatus.Text == shell.QualityStatus &&
                    qualityStatus.Text.Contains("1080p") && !qualityStatus.Text.Contains("4K"), "back to full HD ceiling");
                Click((Button)w.FindName("Back"));
                Click((Button)w.FindName("Pause"));
                Require(config.Paused, "pause");
                shell.Command(120);
                Require(!config.Paused, "resume");
                Click((Button)f.Children[0]);
                w.Width = 940; w.Height = 610;
                Pump(130);
                Require(cards.ActualWidth > 340 && ((FrameworkElement)cards.Children[0]).ActualWidth > 120, "compact layout");
                first = ((FrameworkElement)cards.Children[0]).TranslatePoint(new Point(), cards);
                var second = ((FrameworkElement)cards.Children[1]).TranslatePoint(new Point(), cards);
                Require(first.Y == second.Y && second.X > first.X, "two columns in compact mode");
                config.Profiles["codex"].PageOnly = true;
                Click((Button)apps.Children[2]);
                var rates = (Panel)w.FindName("LayerRates");
                var inspector = (ScrollViewer)w.FindName("InspectorScroll");
                w.UpdateLayout();
                rates.BringIntoView();
                Pump(100);
                CheckLayerRate(w, config.Profiles["codex"], 24);
                var origin = rates.TranslatePoint(new Point(), inspector);
                Require(rates.IsVisible && origin.X >= -1 && origin.X + rates.ActualWidth <= inspector.ActualWidth + 1 &&
                    origin.Y >= -1 && origin.Y + rates.ActualHeight <= inspector.ActualHeight + 1 &&
                    rates.Children.OfType<Button>().All(b => b.ActualWidth >= 26 && b.ActualHeight >= 24 &&
                        b.TranslatePoint(new Point(), rates).Y == 0), "page rates clipped in compact mode");
                var tools = (Grid)w.FindName("LayerTools");
                var center = (Border)w.FindName("LayerCenter");
                var body = (TextBlock)w.FindName("SampleBody");
                var title = (TextBlock)w.FindName("SampleTitle");
                var bubble = (Border)w.FindName("LayerBubble");
                Require(tools.IsVisible && ((TextBlock)w.FindName("LayerToolsLabel")).ActualWidth >= 20 &&
                    center.ActualWidth >= 130 && Math.Abs(center.TranslatePoint(new Point(), tools).X + center.ActualWidth) < 2 &&
                    title.TranslatePoint(new Point(), tools).X + title.ActualWidth <= 0 &&
                    body.TranslatePoint(new Point(), bubble).Y + body.ActualHeight <= 0, "compact tool panel overlaps chat");
                var toolsControl = (Slider)w.FindName("LayerToolsControl");
                toolsControl.BringIntoView();
                w.UpdateLayout();
                origin = toolsControl.TranslatePoint(new Point(), inspector);
                Require(toolsControl.ActualWidth >= 120 && origin.Y >= -1 &&
                    origin.Y + toolsControl.ActualHeight <= inspector.ActualHeight + 1, "compact tools unreachable");
                var composer = (Slider)w.FindName("LayerComposerControl");
                composer.BringIntoView();
                Pump(70);
                origin = composer.TranslatePoint(new Point(), inspector);
                Require(composer.ActualWidth >= 120 && origin.Y >= -1 &&
                    origin.Y + composer.ActualHeight <= inspector.ActualHeight + 1, "compact composer unreachable");
                Click((Button)w.FindName("LayerStop"));
                config.Profiles["codex"].BaseAllowed = true;
                Click((Button)apps.Children[2]);
                SetCheck((CheckBox)w.FindName("BaseMode"), true);
                SetCheck((CheckBox)w.FindName("BaseRegions"), true);
                ((Expander)w.FindName("RegionBounds")).IsExpanded = true;
                w.UpdateLayout();
                var regions = (Grid)w.FindName("RegionDemo");
                Require(Math.Abs(regions.ColumnDefinitions[0].ActualWidth - regions.ActualWidth * .24) < 2 &&
                    Math.Abs(regions.RowDefinitions[0].ActualHeight - regions.ActualHeight * .08) < 2 &&
                    Math.Abs(regions.RowDefinitions[2].ActualHeight - regions.ActualHeight * .18) < 2,
                    "compact region preview proportions");
                var tinyLabels = new[] { "RegionSideLabel", "RegionTopLabel", "RegionBottomLabel" }
                    .Select(name => (Viewbox)w.FindName(name)).ToArray();
                Require(tinyLabels.All(label => label.IsVisible), "region captions missing");
                foreach (string name in RegionNames.Skip(3)) ((Slider)w.FindName(name)).Value = 1;
                w.UpdateLayout();
                Require(tinyLabels.All(label => !label.IsVisible) && regions.Clip is RectangleGeometry,
                    "tiny sections distorted labels or preview corners");
                Click((Button)w.FindName("RegionReset"));
                w.UpdateLayout();
                Require(tinyLabels.All(label => label.IsVisible), "region captions failed to return");
                foreach (string name in RegionNames)
                {
                    var slider = (Slider)w.FindName(name);
                    slider.BringIntoView();
                    w.UpdateLayout();
                    origin = slider.TranslatePoint(new Point(), inspector);
                    Require(slider.IsVisible && slider.ActualWidth >= 60 && origin.X >= -1 && origin.Y >= -1 &&
                        origin.Y + slider.ActualHeight <= inspector.ActualHeight + 1 &&
                        origin.X + slider.ActualWidth <= inspector.ActualWidth + 1, "compact region unreachable " + name);
                }
                Click((Button)w.FindName("RevokeBase"));
                shell.SetCatalog(new Library());
                Require(!((Button)w.FindName("Apply")).IsEnabled, "empty state");
                w.Close();
            }
            app.Shutdown();
        }
    }
}
