using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        private sealed class ZoneControl
        {
            internal string Mode, Field;
            internal Slider Slider;
            internal TextBlock Label;
        }

        private readonly List<ZoneControl> zoneControls = new List<ZoneControl>();
        private string colorTarget, colorMode, appliedColor;
        private bool requestingText;

        private void SetupAppearance()
        {
            SetupZones("base");
            SetupZones("overlay");
            readingControls = new ReadingControls((field, value) =>
            {
                string mode = Appearance.Mode(Profile);
                if (!CanEditAppearance(mode)) return;
                ShowZonePreview(mode);
                if (field == "borderless") SetCaptureBorder(AppId, (bool)value);
                else SetAppearance(AppId, mode, field, value);
            });
            Get<Panel>("ReadingContainer").Children.Add(readingControls);
            var input = Get<TextBox>("ClientHex");
            input.TextChanged += (s, e) =>
            {
                Text("ClientColorPlaceholder").Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Text("ClientColorError").Visibility = Visibility.Collapsed;
            };
            input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { ApplyClientHex(); e.Handled = true; }
                if (e.Key == Key.Escape) { ShowClientColor(true); e.Handled = true; }
            };
            Btn("ClientColorApply").Click += (s, e) => ApplyClientHex();
            Btn("ClientColorReset").Click += (s, e) => CommitClientColor("");
            Btn("ClientColorPick").Click += (s, e) => PickClientColor();
            Btn("ClientTextPermission").Click += (s, e) => ChangeTextPermission();
            AddClientPreset("白色", "#FFFFFF");
            AddClientPreset("浅蓝", "#A5D8FF");
            AddClientPreset("薄荷", "#99F6D6");
            AddClientPreset("暖黄", "#FFE4A3");
            AddClientPreset("浅粉", "#FFC2DB");
            AddClientPreset("墨黑", "#181A20");
            RefreshAppearance();
        }

        private void SetupZones(string mode)
        {
            bool ordinary = mode == "overlay";
            string prefix = ordinary ? "Overlay" : "Region";
            string size = ordinary ? "Overlay" : "";
            string suffix = ordinary ? "壁纸" : "底色";
            int limit = ordinary ? 85 : 100;
            string section = ordinary ? "OverlayRegion" : "Region";
            var split = Box(ordinary ? "OverlayRegions" : "BaseRegions");
            split.Click += (s, e) =>
            {
                if (!CanEditAppearance(mode)) return;
                ShowZonePreview(mode);
                SetAppearance(AppId, mode, "zones", split.IsChecked == true);
            };
            var levels = Get<Panel>(section + "Levels");
            AddZone(levels, mode, prefix + "Side", "side", "侧栏" + suffix, limit);
            AddZone(levels, mode, prefix + "Top", "top", "顶部栏" + suffix, limit);
            AddZone(levels, mode, prefix + "Bottom", "input", "输入框" + suffix, limit);
            AddZone(levels, mode, prefix + "Footer", "footer", "底栏" + suffix, limit);
            AddZone(levels, mode, prefix + "Tools", "tools", "右栏" + suffix, limit);
            var sizes = Get<Panel>(section + "Sizes");
            AddZone(sizes, mode, size + "SidePercent", "sidePercent", "侧栏宽度", 70);
            AddZone(sizes, mode, size + "TopPercent", "topPercent", "顶部栏高度", 25);
            AddZone(sizes, mode, size + "BottomPercent", "inputPercent", "输入框高度", 45);
            AddZone(sizes, mode, size + "InputWidth", "inputWidth", "输入框宽度", 100, 20);
            AddZone(sizes, mode, size + "FooterPercent", "footerPercent", "底栏高度", 15);
            AddZone(sizes, mode, size + "ToolsPercent", "toolsPercent", "右栏宽度", 45);
            Btn(section + "Reset").Click += (s, e) => ResetZones(mode);
        }

        private bool CanEditAppearance(string mode)
        {
            return !suppress && !disposed && !quitting && PluginApi.Host(AppId) && Appearance.Mode(Profile) == mode;
        }

        private void ShowZonePreview(string mode)
        {
            if (mode == "base") previewMode = Profile.DarkBase ? 2 : 1;
            else if (previewMode == 0) previewMode = AppId == "claude" ? 1 : 2;
        }

        private void AddZone(Panel panel, string mode, string id, string field, string caption, int limit, int min = 0)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 3) };
            var value = new TextBlock { Name = id + "Level", Foreground = Paint("#345AD9"),
                FontWeight = FontWeights.SemiBold, Width = 44, TextAlignment = TextAlignment.Right };
            var slider = new Slider { Name = id, Maximum = limit, Minimum = min, SmallChange = 1,
                LargeChange = 5, IsSnapToTickEnabled = true };
            AutomationProperties.SetName(slider, caption);
            Window.RegisterName(value.Name, value);
            Window.RegisterName(slider.Name, slider);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(new TextBlock { Text = caption, Width = 76, FontSize = 12.5 });
            row.Children.Add(slider);
            panel.Children.Add(row);
            zoneControls.Add(new ZoneControl { Mode = mode, Field = field, Slider = slider, Label = value });
            slider.ValueChanged += (s, e) =>
            {
                if (!CanEditAppearance(mode)) return;
                int n = (int)Math.Round(e.NewValue);
                if (!Appearance.Editable(Profile, mode, field, n)) return;
                ShowZonePreview(mode);
                SetAppearance(AppId, mode, field, n);
            };
        }

        private void ResetZones(string mode)
        {
            if (!CanEditAppearance(mode) || !(bool)Appearance.Get(Profile, mode, "zones")) return;
            var p = Profile;
            bool hidden = p.Hidden;
            // Reset as a single operation so a temporarily empty zone never
            // tears down the renderer between two edits.
            if (mode == "base")
            {
                p.PanelOpacity = 20; p.RegionSide = 56; p.RegionTop = 38;
                p.RegionBottom = 54; p.RegionFooter = 54; p.RegionTools = 56;
            }
            else p.Strength = p.OverlaySide = p.OverlayTop = p.OverlayBottom = p.OverlayFooter = p.OverlayTools = 18;
            p.SidePercent = 24; p.TopPercent = 8; p.BottomPercent = 18;
            p.FooterPercent = 4; p.InputWidth = 100; p.ToolsPercent = 0;
            ShowZonePreview(mode);
            DisplayBase();
            RefreshBase(p, hidden != p.Hidden);
            DrawPreview();
            Indicate();
            dock.RefreshAppearance();
        }

        private void RefreshAppearance()
        {
            if (disposed || Window == null || zoneControls.Count == 0) return;
            bool prior = suppress;
            suppress = true;
            try
            {
                bool supported = PluginApi.Host(AppId);
                string mode = Appearance.Mode(Profile);
                bool under = supported && mode == "base" && Profile.BaseRegions;
                bool direct = supported && mode == "overlay" && Profile.OverlayRegions;
                Box("BaseRegions").IsChecked = supported && Profile.BaseRegions;
                Box("OverlayRegions").IsChecked = supported && Profile.OverlayRegions;
                Box("OverlayRegions").Visibility = supported && mode == "overlay" ? Visibility.Visible : Visibility.Collapsed;
                DisplayZoneSection("Region", under);
                DisplayZoneSection("OverlayRegion", direct);
                string caption = under ? "主区底色不透明度" : "界面底色不透明度";
                Text("PanelCaption").Text = caption;
                AutomationProperties.SetName(Get<Slider>("PanelOpacity"), caption);
                Btn("Solid").ToolTip = under ? "完全保留主区底色，其他区域不变" : "完全保留原界面，释放壁纸资源";
                Btn("Bare").ToolTip = under ? "主区空白处显示完整壁纸" : "空白区域显示完整壁纸";
                caption = direct ? "主区壁纸不透明度" : "壁纸不透明度";
                Text("OverlayCaption").Text = caption;
                var slider = Get<Slider>("OpacityControl");
                AutomationProperties.SetName(slider, caption);
                slider.ToolTip = direct ? "只更改主区，0% 隐藏主区壁纸" : "向右拖动使壁纸更明显，0% 隐藏，方向键可逐级微调";
                if (mode == "overlay" && slider.Value != Profile.Strength) slider.Value = Profile.Strength;
                if (under || direct)
                    foreach (var row in zoneControls)
                    {
                        if (row.Mode != mode) continue;
                        int n = (int)Appearance.Get(Profile, mode, row.Field);
                        if (row.Slider.Value != n) row.Slider.Value = n;
                        row.Label.Text = n + "%";
                        if (row.Field == "tools") row.Slider.ToolTip = Profile.ToolsPercent == 0
                            ? "先在区域边界中调高右栏宽度，即可显示右栏" : "仅调整右侧工具栏";
                    }
                Get<Panel>("ClientColors").Visibility = supported ? Visibility.Visible : Visibility.Collapsed;
                readingControls.Refresh(Profile, supported, false, AppId == "deepseek");
                ShowClientColor(false);
            }
            finally { suppress = prior; }
        }

        private void DisplayZoneSection(string prefix, bool active)
        {
            Get<Panel>(prefix + "Options").Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            Text(prefix + "ToolsHint").Visibility = active && Profile.ToolsPercent == 0
                ? Visibility.Visible : Visibility.Collapsed;
            var bounds = Get<Expander>(prefix + "Bounds");
            if (!active || !Equals(bounds.Tag, AppId)) bounds.IsExpanded = false;
            bounds.Tag = AppId;
        }

        private void AddClientPreset(string caption, string hex)
        {
            var chip = new Button {
                Tag = hex, Style = StyleOf("Ghost"), Margin = new Thickness(1, 0, 1, 0),
                Padding = new Thickness(1, 4, 1, 4), ToolTip = caption + " " + hex,
                Content = new Ellipse { Width = 17, Height = 17, Fill = Paint(hex), Stroke = Paint("#65919AAF") }
            };
            AutomationProperties.SetName(chip, "客户端文字颜色 · " + caption + " " + hex);
            chip.Click += (s, e) => CommitClientColor(hex);
            Get<Panel>("ClientColorPresets").Children.Add(chip);
        }

        private void ChangeTextPermission()
        {
            if (requestingText || !CanEditAppearance(colorMode) || colorTarget != AppId) return;
            bool allowed = Profile.TextAllowed;
            // A stale revoke button must never turn into a request to grant.
            if (!Equals(Btn("ClientTextPermission").Tag, allowed) || (!allowed && colorMode != "overlay"))
            {
                RefreshTextStatus();
                return;
            }
            requestingText = true;
            try { SetTextPermission(AppId, !allowed); }
            finally { requestingText = false; RefreshTextStatus(); }
        }

        internal static string ClientTextMessage(string code, Profile p)
        {
            switch (code)
            {
                case "permission": return p.ThemeText ? "尚未授权 · 点「允许着色」启用自动增强。" : "尚未授权 · 选色时会请你确认。";
                case "default": return "已允许 · 保留原色，可开启自动增强或选色。";
                case "paused": return p.OverlayHidden ? "已暂停 · 请调高壁纸不透明度。" : "已暂停 · 请恢复壁纸显示。";
                case "waiting": return !p.Enabled || String.IsNullOrEmpty(p.Project)
                    ? "请先为此客户端应用壁纸。" : "等待壁纸和客户端窗口就绪。";
                case "native": return "已由 DeepSeek 原生文字样式着色";
                case "active": return p.ThemeText ? "自动增强已生效 · 跟随界面深浅" : "正在着色";
                default: return "文字着色暂不可用，原壁纸不受影响。";
            }
        }

        // Called by the status poll as well as user gestures. Never write to
        // the hex editor, its selection, undo stack or validation indicator here.
        private void RefreshTextStatus()
        {
            if (disposed || Window == null || zoneControls.Count == 0) return;
            bool desktop = PluginApi.Host(AppId);
            ShowCaptureBorderStatus(readingControls, AppId);
            bool ordinary = desktop && Appearance.Mode(Profile) == "overlay";
            bool allowed = desktop && Profile.TextAllowed;
            var row = Get<DockPanel>("ClientTextPermissionRow");
            var button = Btn("ClientTextPermission");
            var state = Text("ClientTextStatus");
            row.Visibility = ordinary || allowed ? Visibility.Visible : Visibility.Collapsed;
            if (!Equals(button.Tag, allowed))
            {
                button.Tag = allowed;
                button.Content = allowed ? "撤销着色授权" : "允许着色";
                button.Background = allowed ? Brushes.Transparent : Paint("#EDF1FF");
                button.ToolTip = allowed ? "仅撤销普通模式的文字着色授权，不影响打底或页面分层。"
                    : "只处理此客户端的窗口，无需切换打底、启用调试或修改安装文件。";
                AutomationProperties.SetName(button, "普通模式文字着色 · " + button.Content);
            }
            state.Visibility = ordinary ? Visibility.Visible : Visibility.Collapsed;
            if (!ordinary) { state.Tag = null; return; }
            string code = allowed ? TextStatus(AppId) : "permission";
            string message = ClientTextMessage(code, Profile);
            if (Equals(state.Tag, code) && state.Text == message) return;
            state.Tag = code;
            state.Text = message;
            state.Foreground = Paint(code == "active" || code == "native" ? "#137653" :
                code == "unavailable" || code == "paused" ? "#99600E" : "#3153C7");
        }

        private void ShowClientColor(bool force)
        {
            string mode = Appearance.Mode(Profile);
            string hex = Appearance.Color(Profile.TextColor);
            Text("ClientColorHint").Text = mode == "overlay"
                ? (AppId == "deepseek" ? "关闭自动对比度时优先使用 DeepSeek 原生字色。启用后由本机 GPU 同帧合成。" :
                   "自动增强跟随界面深浅，也可固定字色。本机 GPU 会处理近中性笔画，部分图标也可能着色。")
                : mode == "base"
                ? (Profile.Hidden ? "底色完全不透明，调低任一区域后才可着色。" : "打底时调整近灰色文字，也可能影响同色图标。")
                : (Profile.PageLayer ? "仅调整客户端页面的文字颜色。" : "重新启动页面分层后，预选颜色才会生效。");
            RefreshTextStatus();
            // Preserve unfinished input while another control refreshes the
            // current client, but never carry a draft over to another target.
            if (!force && colorTarget == AppId && colorMode == mode && appliedColor == hex) return;
            colorTarget = AppId;
            colorMode = mode;
            appliedColor = hex;
            var input = Get<TextBox>("ClientHex");
            // A previous client's draft must not reappear through Ctrl+Z.
            bool undo = input.IsUndoEnabled;
            input.IsUndoEnabled = false;
            try { input.Text = hex; }
            finally { input.IsUndoEnabled = undo; }
            Text("ClientColorError").Visibility = Visibility.Collapsed;
            var mark = Get<Ellipse>("ClientColorChip");
            mark.Fill = hex == "" ? Brushes.Transparent : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            foreach (Button chip in Get<Panel>("ClientColorPresets").Children)
            {
                bool selected = (string)chip.Tag == hex;
                chip.BorderBrush = selected ? Paint("#7696FA") : Brushes.Transparent;
                chip.Background = selected ? Paint("#EDF1FF") : Brushes.Transparent;
                AutomationProperties.SetItemStatus(chip, selected ? "已选中" : "");
            }
        }

        private void ApplyClientHex()
        {
            if (!CanEditAppearance(colorMode) || colorTarget != AppId) return;
            string input = Get<TextBox>("ClientHex").Text;
            if (input.Length == 0 || !Appearance.ValidColor(input))
            {
                Text("ClientColorError").Visibility = Visibility.Visible;
                return;
            }
            CommitClientColor(input);
        }

        private void CommitClientColor(string hex)
        {
            if (requestingText || !CanEditAppearance(colorMode) || colorTarget != AppId || !Appearance.ValidColor(hex)) return;
            string target = AppId, mode = colorMode;
            bool accepted;
            requestingText = true;
            try { accepted = SetLocalTextColor(target, mode, Appearance.Color(hex)); }
            finally { requestingText = false; }
            if (disposed || quitting || target != AppId || mode != Appearance.Mode(Profile)) return;
            if (accepted) ShowClientColor(true);
            else RefreshTextStatus();
        }

        private void PickClientColor()
        {
            if (isolated || !CanEditAppearance(colorMode) || colorTarget != AppId) return;
            string target = AppId, mode = colorMode, before = appliedColor;
            int ticket = playRequest;
            var client = Profile;
            string initial = Appearance.Color(Get<TextBox>("ClientHex").Text);
            if (initial == "") initial = before;
            if (initial == "") initial = previewMode == 2 ? "#FFFFFF" : "#181A20";
            using (var picker = new Forms.ColorDialog { FullOpen = true, AnyColor = true,
                Color = System.Drawing.ColorTranslator.FromHtml(initial) })
            {
                if (picker.ShowDialog(new FormsOwner(Window)) != Forms.DialogResult.OK ||
                    !CanEditAppearance(mode) || !Window.IsVisible || target != AppId || Profile != client ||
                    ticket != playRequest || before != Appearance.Color(Profile.TextColor)) return;
                var rgb = picker.Color;
                CommitClientColor(String.Format("#{0:X2}{1:X2}{2:X2}", rgb.R, rgb.G, rgb.B));
            }
        }
    }
}
