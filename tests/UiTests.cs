using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
            Require(Preferences.DesktopApps.All(id => config.Profiles[id].LightBoost) &&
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

        // The first five opacity fields pair with the next five dimensions.
        private static readonly string[] RegionNames = {
            "RegionSide", "RegionTop", "RegionBottom", "RegionFooter", "RegionTools",
            "SidePercent", "TopPercent", "BottomPercent", "FooterPercent", "ToolsPercent", "InputWidth" };
        private static readonly string[] OverlayNames = RegionNames.Select(n => "Overlay" + n.Replace("Region", "")).ToArray();
        private const int ZoneCount = 5;

        private static void CheckRegionDemo(Window w, Profile p, int main, int[] values, bool overlay)
        {
            var demo = (Grid)w.FindName("RegionDemo");
            Require(demo.IsVisible && !((Grid)w.FindName("LayerDemo")).IsVisible &&
                ((Border)w.FindName("DemoArt")).Opacity == 1 && demo.ColumnDefinitions.Count == 5 &&
                demo.RowDefinitions.Count == 4, "region preview structure");
            double right = Math.Min(90 - p.SidePercent, p.ToolsPercent);
            double middle = 100 - p.SidePercent - right;
            double input = middle * p.InputWidth / 100.0, pad = (middle - input) / 2;
            double[] widths = { p.SidePercent, pad, input, pad, right };
            int[] heights = { p.TopPercent, 100 - p.TopPercent - p.BottomPercent - p.FooterPercent,
                p.BottomPercent, p.FooterPercent };
            for (int i = 0; i < widths.Length; i++)
                Require(Math.Abs(demo.ColumnDefinitions[i].Width.Value - widths[i]) < 1e-6, "region preview column " + i);
            for (int i = 0; i < heights.Length; i++)
                Require(demo.RowDefinitions[i].Height.Value == heights[i], "region preview row " + i);
            var fills = RegionNames.Take(ZoneCount).Concat(new[] { "RegionCenter", "RegionInputLeft", "RegionInputRight" });
            int index = 0;
            foreach (string key in fills)
            {
                var fill = (Border)w.FindName(key + "Fill");
                int opacity = index < ZoneCount ? values[index] : main;
                if (overlay && p.LightBoost) opacity = LightTone.Weight(opacity);
                Require(Math.Abs(fill.Opacity - (overlay ? 100 - opacity : opacity) / 100.0) < 1e-8,
                    "independent preview fill " + key);
                if (key == "RegionSide" || key == "RegionTools")
                    Require(Grid.GetRowSpan(fill) == 4, key + " must span the footer too");
                index++;
            }
        }

        private static void CheckRegions(Window w, Profile p, int main, int[] values)
        {
            bool hidden = main == 100 && Enumerable.Range(0, ZoneCount).All(i => values[i] == 100 || values[i + ZoneCount] == 0);
            Require(p.UseBase && p.BaseRegions && p.PanelOpacity == main && p.Hidden == hidden &&
                new[] { p.RegionSide, p.RegionTop, p.RegionBottom, p.RegionFooter, p.RegionTools, p.SidePercent,
                    p.TopPercent, p.BottomPercent, p.FooterPercent, p.ToolsPercent, p.InputWidth }.SequenceEqual(values),
                "independent base regions");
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
            CheckRegionDemo(w, p, main, values, false);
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
            int[] defaults = { 56, 38, 54, 54, 56, 24, 8, 18, 4, 0, 100 };
            int[] limits = { 100, 100, 100, 100, 100, 70, 25, 45, 15, 45, 100 };
            var current = (int[])defaults.Clone();
            Require(!p.BaseRegions && split.IsChecked == false && !bounds.IsVisible &&
                !((Grid)w.FindName("RegionDemo")).IsVisible, "regions should start off");
            SetCheck(split, true);
            CheckRegions(w, p, 45, defaults);
            Require(!bounds.IsExpanded, "manual edges opened by default");
            bounds.IsExpanded = true;
            for (int i = 0; i < sliders.Length; i++)
            {
                int min = RegionNames[i] == "InputWidth" ? 20 : 0;
                Require(sliders[i].Minimum == min && sliders[i].Maximum == limits[i] && sliders[i].IsSnapToTickEnabled &&
                    sliders[i].TickFrequency == 1 && !String.IsNullOrWhiteSpace(AutomationProperties.GetName(sliders[i])),
                    "region range " + i);
                foreach (int value in new[] { -1, limits[i] + 1, limits[i] / 2 })
                {
                    sliders[i].Value = value;
                    current[i] = Math.Max(min, Math.Min(limits[i], value));
                    CheckRegions(w, p, 45, current);
                }
            }
            Click((Button)w.FindName("Solid"));
            CheckRegions(w, p, 100, current);
            for (int i = 0; i < ZoneCount; i++) sliders[i].Value = current[i] = 100;
            CheckRegions(w, p, 100, current);
            for (int i = 0; i < ZoneCount; i++)
            {
                sliders[i].Value = current[i] = 0;
                CheckRegions(w, p, 100, current);
                sliders[i + ZoneCount].Value = current[i + ZoneCount] = 0;
                CheckRegions(w, p, 100, current);
                sliders[i + ZoneCount].Value = current[i + ZoneCount] = 1;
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

        private static void CheckReachable(ScrollViewer scroll, FrameworkElement control, double minWidth)
        {
            scroll.UpdateLayout();
            control.BringIntoView();
            scroll.UpdateLayout();
            var origin = control.TranslatePoint(new Point(), scroll);
            Require(control.IsVisible && control.ActualWidth >= minWidth && control.ActualHeight > 0 &&
                origin.X >= -1 && origin.Y >= -1 && origin.X + control.ActualWidth <= scroll.ViewportWidth + 1 &&
                origin.Y + control.ActualHeight <= scroll.ViewportHeight + 1, "compact control unreachable " + control.Name);
        }

        private static void OverlayRegions(Window w, Profile p)
        {
            var scroll = (ScrollViewer)w.FindName("InspectorScroll");
            var main = (Slider)w.FindName("OpacityControl");
            var zones = (CheckBox)w.FindName("OverlayRegions");
            var options = (Panel)w.FindName("OverlayRegionOptions");
            var bounds = (Expander)w.FindName("OverlayRegionBounds");
            var sliders = OverlayNames.Select(n => (Slider)w.FindName(n)).ToArray();
            Require(!p.OverlayRegions && !p.BaseAllowed && !p.PageOnly && zones.IsVisible &&
                !options.IsVisible && !bounds.IsVisible, "ordinary regions must be opt-in");
            main.Value = 27;
            SetCheck(zones, true);
            Require(p.OverlayRegions && options.IsVisible && !bounds.IsExpanded &&
                sliders.Take(ZoneCount).All(s => s.Value == 27), "first split did not inherit the current opacity");
            bounds.IsExpanded = true;
            int[] values = { 11, 22, 33, 44, 55, 24, 8, 18, 12, 25, 65 };
            int[] limits = { 85, 85, 85, 85, 85, 70, 25, 45, 15, 45, 100 };
            for (int i = 0; i < sliders.Length; i++)
            {
                var s = sliders[i];
                CheckReachable(scroll, s, 60);
                Require(s.Minimum == (s.Name == "OverlayInputWidth" ? 20 : 0) && s.Maximum == limits[i] &&
                    s.IsSnapToTickEnabled && s.TickFrequency == 1 && !String.IsNullOrWhiteSpace(AutomationProperties.GetName(s)),
                    "ordinary zone bounds " + s.Name);
                s.Value = values[i];
                Require(((TextBlock)w.FindName(s.Name + "Level")).Text == values[i] + "%", "ordinary readout " + s.Name);
            }
            Require(p.Strength == 27 && new[] { p.OverlaySide, p.OverlayTop, p.OverlayBottom, p.OverlayFooter,
                p.OverlayTools, p.SidePercent, p.TopPercent, p.BottomPercent, p.FooterPercent, p.ToolsPercent,
                p.InputWidth }.SequenceEqual(values), "ordinary region controls wrote the wrong fields");
            CheckRegionDemo(w, p, 27, values, true);
            sliders[5].Value = 70;
            Require(p.ToolsPercent == 20 && sliders[9].Value == 20, "side and tool panels consumed the center");
            sliders[5].Value = values[5];
            sliders[9].Value = values[9];
            var boost = (CheckBox)w.FindName("LightBoost");
            SetCheck(boost, true);
            CheckRegionDemo(w, p, 27, values, true);
            SetCheck(boost, false);
            main.Value = 0;
            var hint = (TextBlock)w.FindName("HighStrength");
            Require(!p.Hidden && hint.IsVisible && hint.Text.Contains("可读性"),
                "zero main opacity hid other ordinary regions or suppressed their contrast warning");
            foreach (var s in sliders.Take(ZoneCount)) s.Value = 0;
            Require(p.Hidden && hint.IsVisible && hint.Text.Contains("隐藏"),
                "fully transparent ordinary regions kept the wallpaper alive");
            for (int i = 0; i < ZoneCount; i++)
            {
                sliders[i].Value = 86;
                Require(sliders[i].Value == 85 && !p.Hidden, "ordinary opacity ceiling or visibility " + i);
                sliders[i + ZoneCount].Value = 0;
                Require(p.Hidden && hint.Text.Contains("隐藏"), "zero-size ordinary region kept the wallpaper alive " + i);
                sliders[i + ZoneCount].Value = values[i + ZoneCount];
                sliders[i].Value = 0;
            }
            sliders[3].Value = 44;
            SetCheck(zones, false);
            Require(p.Hidden && !bounds.IsExpanded && !options.IsVisible, "disabled regions kept overriding main opacity");
            sliders[3].Value = 77;
            SetCheck(zones, true);
            Require(!p.Hidden && p.OverlayFooter == 44 && sliders[3].Value == 44, "hidden edit changed the saved footer");
            var reading = (Panel)((Panel)w.FindName("ReadingContainer")).Children[0];
            var edits = reading.Children.OfType<DockPanel>().SelectMany(row => row.Children.Cast<UIElement>()).ToArray();
            var fades = edits.OfType<Slider>().ToArray();
            var optionsRead = reading.Children.OfType<CheckBox>().ToArray();
            Require(reading.IsVisible && fades.Length == 2 && optionsRead.Length == 2 &&
                p.ProtectText && !p.Borderless && optionsRead[0].IsChecked == false, "reading options or defaults");
            main.Value = 52;
            Click(edits.OfType<Button>().Single());
            Require(p.Strength == 52 && p.OverlaySide == 22 && p.OverlayBottom == 23 && p.OverlayTools == 28 &&
                p.LeftFade == 62 && p.BottomFade == 72 && fades[0].Value == 62 && fades[1].Value == 72,
                "reading preset or slider refresh");
            fades[0].Value = 99;
            fades[1].Value = 51;
            SetCheck(optionsRead[0], true);
            Require(p.ThemeText && !p.UseInk && !p.TextAllowed, "automatic preference granted access");
            SetCheck(optionsRead[0], false);
            SetCheck(optionsRead[1], true);
            Require(p.LeftFade == 99 && p.BottomFade == 51 && p.Borderless && !p.ProtectText &&
                !p.BaseAllowed && !p.TextAllowed && !p.Enabled, "reading controls changed permissions");
            ((ReadingControls)reading).SetBorderStatus(false);
            Require(optionsRead[1].Content.ToString().Contains("未接受") && p.Borderless, "border refusal feedback");
            ((ReadingControls)reading).SetBorderStatus(true);
            Require(optionsRead[1].Content.ToString().Contains("已接受"), "border acceptance feedback");
            SetCheck(optionsRead[1], false);
            Require((string)optionsRead[1].Content == "隐藏捕获黄框", "stale border acceptance");
            SetCheck(optionsRead[0], true);
            fades[0].Value = fades[1].Value = 0;
            Click((Button)w.FindName("OverlayRegionReset"));
            Require(p.Strength == 18 && sliders.Select(s => (int)s.Value).SequenceEqual(
                new[] { 18, 18, 18, 18, 18, 24, 8, 18, 4, 0, 100 }), "ordinary zone reset");
            sliders[2].Value = 31;
            sliders[3].Value = 46;
            ((Expander)w.FindName("OverlayRegionBounds")).IsExpanded = true;
            sliders[10].Value = 68;
            Require(!p.BaseAllowed && !p.PageLayer && !p.PageOnly && !p.Enabled, "ordinary tuning granted access");
        }

        private static Color SampleColor(Window w, string name)
        {
            return ((SolidColorBrush)((TextBlock)w.FindName(name)).Foreground).Color;
        }

        private static void ColorKey(TextBox editor, Key key)
        {
            // Route a local WPF event without activating the window or injecting OS input.
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            editor.RaiseEvent(e);
            Require(e.Handled, "unhandled client color key " + key);
        }

        private static void ClientAppearance(Window w, Preferences config)
        {
            var apps = ((Panel)w.FindName("NavApps")).Children;
            var p = config.Profiles["codex"];
            OverlayRegions(w, p);
            var colors = (Panel)w.FindName("ClientColors");
            var hex = (TextBox)w.FindName("ClientHex");
            var apply = (Button)w.FindName("ClientColorApply");
            var reset = (Button)w.FindName("ClientColorReset");
            var error = (TextBlock)w.FindName("ClientColorError");
            var hint = (TextBlock)w.FindName("ClientColorHint");
            var presets = ((Panel)w.FindName("ClientColorPresets")).Children.OfType<Button>().ToArray();
            var scroll = (ScrollViewer)w.FindName("InspectorScroll");
            var editorBrush = hex.Foreground;
            Require(colors.IsVisible && p.TextColor == "" && hex.Text == "" && presets.Length > 0 && hint.IsVisible &&
                hint.Text.Contains("GPU") && !p.TextAllowed, "ordinary color disclosure");
            var textPermission = (Button)w.FindName("ClientTextPermission");
            var textStatus = (TextBlock)w.FindName("ClientTextStatus");
            Require(textPermission.IsVisible && (string)textStatus.Tag == "permission", "text consent controls");
            Click(presets[0]);
            Require(!p.TextAllowed && p.TextColor == "", "a color click granted silent permission");
            p.TextAllowed = true; // Only this in-memory fixture is authorized.
            CheckReachable(scroll, hex, 52);
            // Only inspect the native picker button. Opening a modal OS dialog would break isolation.
            foreach (var button in new[] { apply, reset, (Button)w.FindName("ClientColorPick") }.Concat(presets))
                CheckReachable(scroll, button, 14);
            Click(presets[0]);
            Require(p.TextColor.Length == 7 && hex.Text == p.TextColor, "preset did not select a client color");
            string preset = p.TextColor;
            foreach (string invalid in new[] { "#BAD", "#12QQFF", "ABCDEF" })
            {
                hex.Text = invalid;
                Click(apply);
                Require(error.IsVisible && p.TextColor == preset, "invalid color changed the saved client color");
            }
            hex.Text = "#ab10c3";
            Require(p.TextColor == preset, "typing without applying saved a color");
            ColorKey(hex, Key.Escape);
            Require(p.TextColor == preset && hex.Text == preset && !error.IsVisible, "Escape did not discard the color draft");
            hex.Text = "#ab10c3";
            ColorKey(hex, Key.Enter);
            var custom = Color.FromRgb(0xAB, 0x10, 0xC3);
            Require(!error.IsVisible && p.TextColor == "#AB10C3" && hex.Text == p.TextColor && hex.Foreground == editorBrush &&
                !p.BaseAllowed && !p.UseBase && !p.PageOnly && !p.PageLayer && SampleColor(w, "RegionSampleText") == custom,
                "ordinary color must preview without switching to underlay");
            Click(textPermission);
            Require(!p.TextAllowed && !p.BaseAllowed && p.TextColor == "#AB10C3" &&
                SampleColor(w, "RegionSampleText") != custom, "revoke text alone, preserving color");
            SetCheck((CheckBox)w.FindName("BaseMode"), true);
            Require(!p.UseBase && !p.BaseAllowed && p.TextColor == "#AB10C3", "a saved color bypassed base consent");
            hex.Text = "#112233";
            ((Slider)w.FindName("OverlaySide")).Value = 37;
            Require(hex.Text == "#112233" && p.TextColor == "#AB10C3", "region change committed or lost an unfinished draft");
            Click((Button)apps[0]);
            Require(hex.Text == "" && config.Profiles["claude"].TextColor == "" && !hint.Text.Contains("分层") &&
                ((CheckBox)w.FindName("OverlayRegions")).IsChecked == false, "draft or split followed a client switch");
            var claude = config.Profiles["claude"];
            SetCheck((CheckBox)w.FindName("OverlayRegions"), true);
            Require(claude.OverlayFooter == claude.Strength && claude.OverlayBottom == claude.Strength,
                "Claude split ignored this client's existing opacity");
            Click((Button)w.FindName("OverlayRegionReset"));
            Require(claude.Strength == 18 && claude.OverlayFooter == 18 && claude.InputWidth == 100 &&
                p.InputWidth == 68 && p.OverlayFooter == 46, "resetting Claude overwrote Codex appearance");
            claude.TextAllowed = true;
            hex.Text = preset.ToLowerInvariant();
            Click(apply);
            Require(config.Profiles["claude"].TextColor == preset, "applying a typed color failed on Claude");
            Click((Button)apps[1]);
            Require(hex.Text == "" && config.Profiles["antigravity"].TextColor == "", "Claude color leaked to Antigravity");
            Click((Button)((Panel)w.FindName("NavTerminal")).Children[0]);
            var split = (CheckBox)w.FindName("OverlayRegions");
            Require(!colors.IsVisible && !split.IsVisible && !((Slider)w.FindName("LayerFooterControl")).IsVisible,
                "terminal exposed client-only tuning");
            hex.Text = "#FF3344";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            split.IsChecked = true;
            split.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            ((Slider)w.FindName("OverlayFooter")).Value = 71;
            Require(config.Profiles["terminal"].TextColor == "" && !config.Profiles["terminal"].OverlayRegions &&
                !config.Profiles["terminal"].BaseAllowed, "hidden client events edited terminal settings");

            // In-memory grants only. Switching modes must preserve this client's color and separate opacities.
            p.BaseAllowed = true;
            Click((Button)apps[2]);
            Require(hex.Text == "#AB10C3" && split.IsChecked == true && p.OverlayFooter == 46,
                "Codex did not restore saved color and regions");
            SetCheck((CheckBox)w.FindName("BaseMode"), true);
            if (!p.BaseRegions) SetCheck((CheckBox)w.FindName("BaseRegions"), true);
            Require(!split.IsVisible && ((Slider)w.FindName("InputWidth")).Value == 68 &&
                SampleColor(w, "RegionSampleText") == custom, "base preview missed shared color or input bounds");
            ((Slider)w.FindName("RegionBottom")).Value = 74;
            ((Slider)w.FindName("RegionFooter")).Value = 91;
            ((Slider)w.FindName("OverlayFooter")).Value = 8;
            Require(p.RegionBottom == 74 && p.RegionFooter == 91 && p.OverlayBottom == 31 && p.OverlayFooter == 46,
                "base and ordinary input or footer values were linked");
            SetCheck((CheckBox)w.FindName("BaseRegions"), false);
            Click((Button)w.FindName("Solid"));
            Require(p.Hidden && p.TextColor == "#AB10C3" && SampleColor(w, "SampleTitle") != custom,
                "fully opaque base kept painting text");
            Click((Button)w.FindName("ClearGlass"));
            Require(!p.Hidden && SampleColor(w, "SampleTitle") == custom, "base color did not return with the wallpaper");
            SetCheck((CheckBox)w.FindName("BaseRegions"), true);
            Click((Button)w.FindName("RevokeBase"));
            Require(!p.BaseAllowed && !p.UseBase && SampleColor(w, "RegionSampleText") != custom &&
                hex.Text == "#AB10C3", "revoking base did not suspend the tint and keep the saved color");

            p.PageOnly = true;
            Click((Button)apps[2]);
            var footer = (Slider)w.FindName("LayerFooterControl");
            CheckReachable(scroll, footer, 120);
            Require(!p.PageLayer && !split.IsVisible && footer.Minimum == 0 && footer.Maximum == 100 &&
                footer.Value == 0 && SampleColor(w, "SampleTitle") == custom && SampleColor(w, "SampleBody") == custom,
                "disconnected page preview lost client color or inherited another mode's footer");
            var composer = (Slider)w.FindName("LayerComposerControl");
            composer.Value = 27;
            footer.Value = 83;
            Require(p.Footer == 83 && p.Composer == 27 && !p.PageLayer && p.OverlayFooter == 46 && p.RegionFooter == 91 &&
                ((TextBlock)w.FindName("LayerFooterValue")).Text == "83%" && ((Border)w.FindName("LayerFooter")).IsVisible &&
                Math.Abs(((Border)w.FindName("LayerFooter")).Opacity - .83) < 1e-8,
                "page footer edit changed another area or connected the page");
            w.UpdateLayout();
            var input = (Border)w.FindName("LayerInput");
            var strip = (Border)w.FindName("LayerFooter");
            Require(strip.ActualHeight > 0 && input.TranslatePoint(new Point(), strip).Y + input.ActualHeight <= 1,
                "compact input and footer overlap");
            var shade = (Slider)w.FindName("LayerShadeControl");
            shade.Value = 100;
            Require(p.Hidden && SampleColor(w, "SampleBody") != custom && p.TextColor == "#AB10C3",
                "hidden page retained a tint or forgot the selected color");
            shade.Value = 28;
            Require(!p.Hidden && SampleColor(w, "SampleBody") == custom && !p.PageLayer,
                "restoring page opacity failed to restore the preview or opened a connection");
            Click(reset);
            Require(hex.Text == "" && p.TextColor == "" && SampleColor(w, "SampleTitle") != custom &&
                p.Footer == 83 && p.Composer == 27 && !p.PageLayer, "resetting the color changed page tuning");
            Click((Button)w.FindName("LayerStop"));
            Require(p.OverlayRegions && p.OverlayFooter == 46 && p.Footer == 83 && p.RegionFooter == 91 &&
                config.Profiles["claude"].TextColor == preset &&
                config.Profiles.Values.All(q => !q.Enabled && !q.PageLayer && !q.PageOnly && !q.BaseAllowed),
                "appearance editing switched wallpaper, granted access or leaked across clients");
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
            var footer = (Slider)w.FindName("LayerFooterControl");
            Require(footer.IsVisible && footer.Value == 0 && !((Border)w.FindName("LayerFooter")).IsVisible,
                "Antigravity page footer defaults");
            footer.Value = 67;
            Require(ag.Footer == 67 && ag.Composer == 54 && codex.Footer == 0 && ((Border)w.FindName("LayerFooter")).IsVisible,
                "Antigravity footer leaked to Codex or the input");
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
            Require(ag.Footer == 0 && footer.Value == 0 && !((Border)w.FindName("LayerFooter")).IsVisible,
                "classic preset left an old footer");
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
                Require(apps.Children.Count == 4 && tabs.Children.Count == 1, "four desktop clients and one terminal");
                Click((Button)apps.Children[3]);
                Require(config.SelectedApp == "deepseek" && ((Button)w.FindName("Apply")).Content.ToString().Contains("DeepSeek") &&
                    !config.Profiles["deepseek"].TextAllowed && !config.Profiles["deepseek"].PageLayer,
                    "DeepSeek selection must have independent defaults");
                Click((Button)apps.Children[2]);
                Require(cards.Children.Count == 36, "page size");
                var scroller = (ScrollViewer)w.FindName("CardsScroll");
                scroller.ScrollToVerticalOffset(44);
                Pump(60);
                double offset = scroller.VerticalOffset;
                var firstCard = cards.Children[0];
                w.Hide();
                Pump(60);
                w.Show();
                Pump(100);
                Require(offset > 0 && Math.Abs(scroller.VerticalOffset - offset) < 1 &&
                    cards.Children.Count == 36 && cards.Children[0] == firstCard,
                    "tray round trip lost the current library page or scroll position");
                scroller.ScrollToTop();
                Pump(50);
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
                Require(((Panel)w.FindName("Plugins")).Children.Count == 4, "plugin entries");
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
                foreach (string name in RegionNames.Skip(ZoneCount).Take(ZoneCount)) ((Slider)w.FindName(name)).Value = 1;
                w.UpdateLayout();
                Require(tinyLabels.All(label => !label.IsVisible) && regions.Clip is RectangleGeometry,
                    "tiny sections distorted labels or preview corners");
                Click((Button)w.FindName("RegionReset"));
                w.UpdateLayout();
                Require(tinyLabels.All(label => label.IsVisible), "region captions failed to return");
                foreach (string name in RegionNames) CheckReachable(inspector, (Slider)w.FindName(name), 60);
                Click((Button)w.FindName("RevokeBase"));
                ClientAppearance(w, config);
                shell.SetCatalog(new Library());
                Require(!((Button)w.FindName("Apply")).IsEnabled, "empty state");
                var content = (UIElement)w.Content;
                var status = (TextBlock)w.FindName("EngineDetail");
                foreach (bool minimize in new[] { false, true, false })
                {
                    if (minimize) w.WindowState = WindowState.Minimized;
                    else w.Hide();
                    Pump(50);
                    Require(w.Content == null && w.FindName("EngineDetail") == status, "hidden picker tree or name scope");
                    for (int i = 0; i < 24; i++)
                    {
                        status.Text = "Status " + i;
                        w.UpdateLayout();
                        Require(!status.IsMeasureValid, "hidden status was measured");
                    }
                    if (minimize) w.WindowState = WindowState.Normal;
                    else w.Show();
                    Pump(85);
                    Require(w.Content == content && content.IsVisible && content.RenderSize.Width > 0 &&
                        w.FindName("Search") == search && status.Text == "Status 23" && status.IsMeasureValid,
                        "restore picker layout and controls");
                }
                w.Close();
            }
            using (var shell = new Shell(new Preferences(), true, true))
            using (var drawer = new DockDrawer(shell))
                drawer.CheckAppearanceForTest(Require, Click, SetCheck);
            app.Shutdown();
        }
    }
}

namespace LumaPane
{
    // Compiled into the test runner only. Never use Open, a target handle,
    // the system theme, or the native picker dialog.
    internal sealed partial class DockDrawer
    {
        private void MeasureForTest(Size size, Action<bool, string> require, params FrameworkElement[] controls)
        {
            var root = (FrameworkElement)window.Content;
            for (int pass = 0; pass < 2; pass++)
            {
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
            }
            require(!IsOpen && CurrentTarget == null && settingsScroll.ViewportHeight > 0 &&
                (size.Height > 360 || settingsScroll.ScrollableHeight > 0) && applyBtn.ActualHeight > 0 &&
                applyBtn.TranslatePoint(new Point(), root).Y + applyBtn.ActualHeight <= size.Height + 1,
                "drawer settings pushed the action row outside the window");
            foreach (var control in controls)
            {
                var left = control.TranslatePoint(new Point(), settingsScroll).X;
                require(control.Visibility == Visibility.Visible && control.ActualWidth >= 16 &&
                    control.ActualHeight > 0 && left >= -1 && left + control.ActualWidth <= settingsScroll.ViewportWidth + 1,
                    "drawer control clipped " + AutomationProperties.GetName(control));
            }
        }

        internal void CheckAppearanceForTest(Action<bool, string> require, Action<Button> click, Action<CheckBox, bool> check)
        {
            choice = new Wallpaper { Title = "Fixture", Project = @"C:\Fixtures\drawer\project.json", CanPlay = true };
            // Reproduce the drawer path with no fixed colour and an 18% wallpaper.
            app = "antigravity";
            var videoProfile = shell.Settings.Profiles[app];
            videoProfile.Project = choice.Project;
            videoProfile.Enabled = true;
            videoProfile.Strength = 18;
            videoProfile.TextAllowed = true;
            ApplyPalette(true);
            UpdateModeControls();
            var auto = readingControls.Children.OfType<CheckBox>().First();
            var fadeControls = readingControls.Children.OfType<DockPanel>()
                .SelectMany(row => row.Children.OfType<Slider>()).ToArray();
            require(auto.IsChecked == false && !videoProfile.UseInk, "legacy setting started capture");
            check(auto, true);
            require(videoProfile.ThemeText && videoProfile.UseInk && videoProfile.TextColor == "" && auto.Content.ToString().Contains("跟随主题"),
                "Antigravity automatic contrast did not activate");
            foreach (int v in new[] { 1, 94, 0, 100, 0 })
            {
                fadeControls[0].Value = v;
                require(videoProfile.LeftFade == v && videoProfile.BottomFade == 0 && videoProfile.Strength == 18 && videoProfile.UseInk,
                    "left changed bottom, strength or ink");
            }
            fadeControls[1].Value = 100;
            require(videoProfile.LeftFade == 0 && videoProfile.BottomFade == 100 && videoProfile.Strength == 18, "drawer bottom direction");
            fadeControls[1].Value = 0;
            click(resetColorBtn);
            require(!videoProfile.ThemeText && !videoProfile.UseInk && auto.IsChecked == false && videoProfile.TextAllowed,
                "drawer reset with empty colour");
            check(auto, true);
            check(auto, false);
            require(!videoProfile.UseInk && !videoProfile.HasText, "automatic switch off");
            videoProfile.TextAllowed = videoProfile.Enabled = false;
            var p = shell.Settings.Profiles["codex"];
            p.Project = choice.Project;
            p.Enabled = true;
            app = "codex";
            ApplyPalette(false);
            UpdateModeControls();
            var lightInk = ((SolidColorBrush)clientColorBox.Foreground).Color;
            require(!p.OverlayRegions && !p.BaseAllowed && p.TextColor == "" && zonesBox.IsChecked == false,
                "drawer initialization changed appearance");
            check(zonesBox, true);
            click(regionButtons["input"]);
            opacitySlider.Value = 30;
            click(regionButtons["footer"]);
            opacitySlider.Value = 46;
            require(p.OverlayRegions && p.OverlayBottom == 30 && p.OverlayFooter == 46 && p.Strength == 18 &&
                p.RegionFooter == 54 && p.Footer == 0, "drawer ordinary region writes crossed modes");
            clientColorBox.Text = "#4fa9c3";
            RefreshAppearance();
            require(clientColorBox.Text == "#4fa9c3" && p.TextColor == "", "refresh lost or applied the unfinished drawer color");
            click(applyColorBtn);
            require(!p.TextAllowed && p.TextColor == "" && textPermissionBtn.Visibility == Visibility.Visible,
                "drawer silently authorized ordinary text");
            p.TextAllowed = true;
            RefreshAppearance();
            click(applyColorBtn);
            require(p.TextColor == "#4FA9C3" && !p.BaseAllowed && !p.PageOnly && !p.PageLayer &&
                ((SolidColorBrush)clientColorBox.Foreground).Color == lightInk,
                "drawer color editing changed grants or mode");
            clientColorBox.Text = "#12GG56";
            click(applyColorBtn);
            require(p.TextColor == "#4FA9C3", "drawer accepted an invalid color");
            click(regionButtons["tools"]);
            require(zoneHint.Visibility == Visibility.Visible && zoneHint.Text.Contains("0"),
                "drawer failed to explain the zero-width tool panel");
            MeasureForTest(new Size(300, 360), require, regionButtons["footer"], regionButtons["tools"],
                clientColorBox, chooseColorBtn, applyColorBtn, resetColorBtn, textPermissionBtn);
            click(textPermissionBtn);
            require(!p.TextAllowed && p.TextColor == "#4FA9C3" && colorHint.Text.Contains("尚未授权"),
                "drawer failed to revoke independently");
            var active = choice;
            choice = new Wallpaper { Title = "Other", Project = @"C:\Fixtures\other\project.json", CanPlay = true };
            UpdateModeControls();
            require(colorPanel.Visibility == Visibility.Collapsed && zonePanel.Visibility == Visibility.Collapsed,
                "drawer exposed active-only appearance for an unapplied wallpaper");
            clientColorBox.Text = "#ABCDEF";
            applyColorBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            require(p.TextColor == "#4FA9C3", "a stale drawer event edited the active wallpaper");
            app = "claude";
            choice = active;
            shell.Settings.Profiles[app].Project = choice.Project;
            shell.Settings.Profiles[app].Enabled = true;
            UpdateModeControls();
            require(colorPanel.Visibility == Visibility.Visible && clientColorBox.Text == "" && !colorHint.Text.Contains("分层") &&
                !shell.Settings.Profiles["claude"].OverlayRegions,
                "drawer changed clients with an old draft or split");
            app = "codex";
            p.BaseAllowed = p.BaseMode = true;
            ApplyPalette(true);
            UpdateModeControls();
            require(((SolidColorBrush)clientColorBox.Foreground).Color != lightInk && clientColorBox.Text == "#4FA9C3",
                "drawer theme changed the client color or retained the old text brush");
            check(zonesBox, true);
            click(regionButtons["footer"]);
            baseSlider.Value = 79;
            click(regionButtons["tools"]);
            baseSlider.Value = 32;
            require(p.BaseRegions && p.RegionTools == 32 && p.RegionFooter == 79 && p.RegionBottom == 54 &&
                p.OverlayFooter == 46 && p.PanelOpacity == 20, "drawer base footer and tools were not independent");
            MeasureForTest(new Size(392, 720), require, baseSlider, regionButtons["input"], clientColorBox);
            p.BaseAllowed = p.BaseMode = false;
            p.PageOnly = true;
            UpdateModeControls();
            click(moreLayersBtn);
            layerSliders["footer"].Value = 64;
            require(!p.PageLayer && p.Footer == 64 && p.Composer == 54 && p.RegionFooter == 79 &&
                p.OverlayFooter == 46 && p.TextColor == "#4FA9C3", "drawer disconnected page linked modes or granted access");
            MeasureForTest(new Size(300, 360), require, layerSliders["footer"], clientColorBox, resetColorBtn);
            click(resetColorBtn);
            require(p.TextColor == "" && p.Footer == 64 && p.PageOnly && !p.PageLayer && !p.BaseAllowed &&
                !shell.Settings.Muted && shell.Settings.Volume == -1, "drawer reset affected unrelated settings");
            app = "antigravity";
            var ag = shell.Settings.Profiles[app];
            ag.Project = choice.Project;
            ag.Enabled = ag.PageOnly = true;
            UpdateModeControls();
            require(layerSliders["footer"].Visibility == Visibility.Visible &&
                layerSliders["tools"].Visibility == Visibility.Collapsed && layerSliders["footer"].Value == 0,
                "Antigravity drawer inherited Codex-only layers or footer");
            layerSliders["footer"].Value = 72;
            require(ag.Footer == 72 && !ag.PageLayer && p.Footer == 64, "Antigravity drawer changed a different page");
            app = "terminal";
            var terminal = shell.Settings.Profiles[app];
            terminal.Enabled = true;
            terminal.Project = choice.Project;
            UpdateModeControls();
            clientColorBox.Text = "#987654";
            applyColorBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            layerSliders["footer"].Value = 51;
            require(colorPanel.Visibility == Visibility.Collapsed && zonePanel.Visibility == Visibility.Collapsed &&
                !terminal.OverlayRegions && terminal.TextColor == "" && terminal.Footer == 0 && p.Footer == 64,
                "hidden drawer controls edited the terminal or a previous client");

            // Exercise the actual WPF visibility events without a target,
            // foreground activation or a visible drawer on the user's screen.
            var original = window.Content;
            window.ShowActivated = false;
            window.Opacity = 0;
            window.Left = window.Top = -12000;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                window.Show();
                window.UpdateLayout();
                require(window.Content == original && searchBox.IsMeasureValid && searchBox.ActualWidth > 0,
                    "drawer layout not restored");
                window.Hide();
                searchBox.InvalidateMeasure();
                window.UpdateLayout();
                require(window.Content == null && !searchBox.IsMeasureValid && CurrentTarget == null,
                    "hidden drawer measured content");
            }
        }
    }
}
