using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace LumaPane
{
    internal sealed partial class DockDrawer
    {
        private StackPanel zonePanel, colorPanel, colorPresets;
        private CheckBox zonesBox;
        private Grid regionTabRow;
        private ReadingControls readingControls;
        private TextBlock zoneHint, colorHeading, colorHint, colorPlaceholder, pickerGlyph;
        private Border colorSample, colorField;
        private TextBox clientColorBox;
        private Button chooseColorBtn, applyColorBtn, resetColorBtn, textPermissionBtn;
        private string shownTextStatus;
        private bool shownTextAllowed, shownContrast;
        private string selectedZone = "main";
        private string appearanceApp, appearanceMode, appearanceProject, shownColor;
        private Profile appearanceProfile;
        private bool writingAppearance, shownHidden;
        private int appearanceEpoch;

        private UIElement BuildZoneSelector()
        {
            zonePanel = new StackPanel { Margin = new Thickness(0, 0, 0, 5), Visibility = Visibility.Collapsed };
            var header = new DockPanel();
            zonesBox = new CheckBox {
                Content = "分区调节", FontSize = 11.5, Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "分开调整各区的不透明度，关闭后统一使用主区的值。"
            };
            zonesBox.Click += (s, e) =>
            {
                if (suppress) return;
                WriteAppearance(appearanceMode, "zones", zonesBox.IsChecked == true);
                UpdateModeControls();
            };
            header.Children.Add(zonesBox);
            zoneHint = new TextBlock {
                FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right,
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetLiveSetting(zoneHint, AutomationLiveSetting.Polite);
            header.Children.Add(zoneHint);
            zonePanel.Children.Add(header);
            regionTabRow = new Grid { Margin = new Thickness(0, 5, 0, 2) };
            foreach (int w in new[] { 24, 52, 24 })
                regionTabRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            foreach (int h in new[] { 22, 34, 25, 22 })
                regionTabRow.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            int[] columns = { 1, 1, 0, 1, 1, 2 }, rows = { 1, 0, 0, 2, 3, 0 };
            string[] ids = { "main", "top", "side", "input", "footer", "tools" };
            string[] labels = { "对话", "顶栏", "任务栏", "输入框", "底栏", "右栏" };
            for (int i = 0; i < ids.Length; ++i)
            {
                string field = ids[i];
                var b = MakeFlatButton(labels[i], "调节" + labels[i] + "不透明度", 11, new Thickness(0, 3, 0, 3));
                b.Margin = new Thickness(1);
                Grid.SetColumn(b, columns[i]);
                Grid.SetRow(b, rows[i]);
                if (columns[i] != 1) Grid.SetRowSpan(b, 4);
                b.Click += (s, e) =>
                {
                    if (!CanEditAppearance(appearanceMode) || appearanceMode == "surface" ||
                        !(bool)Appearance.Get(shell.Settings.Profiles[app], appearanceMode, "zones")) return;
                    selectedZone = field;
                    UpdateModeControls();
                };
                regionButtons.Add(field, b);
                regionTabRow.Children.Add(b);
            }
            zonePanel.Children.Add(regionTabRow);
            return zonePanel;
        }

        private UIElement BuildReadingControls()
        {
            readingControls = new ReadingControls((field, value) =>
            {
                if (suppress || !CanEditAppearance(appearanceMode)) return;
                if (field == "borderless") shell.SetCaptureBorder(app, (bool)value);
                else if (!WriteAppearance(appearanceMode, field, value)) return;
                UpdateModeControls();
            });
            return readingControls;
        }

        private UIElement BuildClientColors()
        {
            colorPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            var header = new DockPanel();
            resetColorBtn = MakeFlatButton("恢复默认", "恢复客户端原有的文字颜色", 11.2, new Thickness(3, 2, 3, 2));
            AutomationProperties.SetName(resetColorBtn, "恢复客户端默认文字颜色");
            resetColorBtn.Click += (s, e) => SetClientColor("");
            DockPanel.SetDock(resetColorBtn, Dock.Right);
            header.Children.Add(resetColorBtn);
            colorPresets = new StackPanel { Orientation = Orientation.Horizontal };
            string[] colors = { "#FFFFFF", "#181A20", "#A5D8FF", "#FFE4A3" };
            string[] names = { "白色", "墨黑", "浅蓝", "暖黄" };
            for (int i = 0; i < colors.Length; i++)
            {
                string hex = colors[i];
                string name = names[i] + " " + hex;
                var b = MakeFlatButton(new Border {
                    Width = 13, Height = 13, CornerRadius = new CornerRadius(7), Background = Paint(hex),
                    BorderBrush = Paint("#80828CA3"), BorderThickness = new Thickness(1)
                }, name, 11, new Thickness(3));
                b.Tag = hex;
                AutomationProperties.SetName(b, "客户端文字颜色 " + name);
                b.Click += (s, e) => SetClientColor(hex);
                colorPresets.Children.Add(b);
            }
            DockPanel.SetDock(colorPresets, Dock.Right);
            header.Children.Add(colorPresets);
            colorHeading = new TextBlock {
                Text = "客户端文字", FontWeight = FontWeights.SemiBold, FontSize = 11.8,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(colorHeading);
            colorPanel.Children.Add(header);

            var controls = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            pickerGlyph = new TextBlock {
                Text = "\uE790", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            colorSample = new Border {
                Width = 14, Height = 14, Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(4),
                BorderBrush = Paint("#80828CA3"), VerticalAlignment = VerticalAlignment.Center, Child = pickerGlyph
            };
            label.Children.Add(colorSample);
            label.Children.Add(new TextBlock { Text = "选色" });
            chooseColorBtn = MakeFlatButton(label, "打开系统调色板", 11.5, new Thickness(7, 4, 7, 4));
            AutomationProperties.SetName(chooseColorBtn, "选择客户端文字颜色");
            chooseColorBtn.Click += (s, e) => ChooseClientColor();
            controls.Children.Add(chooseColorBtn);
            applyColorBtn = MakeFlatButton("应用", "应用输入的文字颜色", 11.5, new Thickness(10, 4, 10, 4));
            AutomationProperties.SetName(applyColorBtn, "应用客户端文字颜色");
            applyColorBtn.Click += (s, e) => ApplyColorInput();
            DockPanel.SetDock(applyColorBtn, Dock.Right);
            controls.Children.Add(applyColorBtn);
            clientColorBox = new TextBox {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"),
                FontSize = 13, MaxLength = 32, VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "输入 #RRGGBB，按 Enter 应用"
            };
            AutomationProperties.SetName(clientColorBox, "客户端文字颜色，格式 #RRGGBB");
            colorPlaceholder = new TextBlock {
                Text = "#RRGGBB", FontFamily = clientColorBox.FontFamily, FontSize = 13,
                Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
            clientColorBox.TextChanged += (s, e) =>
                colorPlaceholder.Visibility = clientColorBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clientColorBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                ApplyColorInput();
            };
            var input = new Grid();
            input.Children.Add(clientColorBox);
            input.Children.Add(colorPlaceholder);
            colorField = new Border {
                Child = input, Margin = new Thickness(5, 0, 5, 0), Padding = new Thickness(5, 0, 5, 0),
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1)
            };
            clientColorBox.IsKeyboardFocusWithinChanged += (s, e) => StyleColorField();
            controls.Children.Add(colorField);
            colorPanel.Children.Add(controls);
            colorHint = new TextBlock { FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(colorHint, AutomationLiveSetting.Polite);
            colorPanel.Children.Add(colorHint);
            textPermissionBtn = MakeFlatButton("允许着色", "普通模式文字着色", 11.5, new Thickness(6, 2, 6, 2));
            textPermissionBtn.HorizontalAlignment = HorizontalAlignment.Left;
            textPermissionBtn.Click += (s, e) => EditClientColor(null);
            colorPanel.Children.Add(textPermissionBtn);
            return colorPanel;
        }

        private void StyleColorField()
        {
            colorField.BorderBrush = clientColorBox.IsKeyboardFocusWithin
                ? Paint(isDark ? "#8AA8FF" : "#3153C7") : Paint(isDark ? "#3B455E" : "#DCE0E8");
        }

        private void StyleAppearance()
        {
            zoneHint.Foreground = colorHint.Foreground = colorPlaceholder.Foreground = Paint(isDark ? "#AEB7CB" : "#606979");
            colorHeading.Foreground = clientColorBox.Foreground = zonesBox.Foreground = Paint(isDark ? "#F2F5FC" : "#191C24");
            colorField.Background = Paint(isDark ? "#171C2A" : "#FFFFFF");
            chooseColorBtn.Background = Paint(isDark ? "#242B3D" : "#F2F4F8");
            chooseColorBtn.Foreground = Paint(isDark ? "#D7DEEF" : "#3D4452");
            resetColorBtn.Foreground = clientColorBox.CaretBrush = Paint(isDark ? "#9EB8FF" : "#3153C7");
            textPermissionBtn.Foreground = resetColorBtn.Foreground;
            textPermissionBtn.Background = Brushes.Transparent;
            applyColorBtn.Background = Paint(isDark ? "#334572" : "#EDF1FF");
            applyColorBtn.Foreground = Paint(isDark ? "#E6EDFF" : "#274BBF");
            StyleColorField();
        }

        private bool ActiveProject(Profile p)
        {
            return PluginApi.Host(app) && p.Enabled && choice != null && !String.IsNullOrEmpty(p.Project) &&
                String.Equals(p.Project, choice.Project, StringComparison.OrdinalIgnoreCase);
        }

        private void ResetAppearanceContext()
        {
            ++appearanceEpoch;
            appearanceProfile = null;
            appearanceApp = appearanceMode = appearanceProject = shownColor = null;
            selectedZone = "main";
            DisplayHex("");
        }

        private void DisplayHex(string hex)
        {
            // Undo should never bring a draft from another client back.
            bool undo = clientColorBox.IsUndoEnabled;
            clientColorBox.IsUndoEnabled = false;
            try { clientColorBox.Text = hex; }
            finally { clientColorBox.IsUndoEnabled = undo; }
        }

        // This is also called by the shell after edits in the main window. No
        // rescan, gallery reconstruction, thumbnail loads or persistence here.
        internal void RefreshAppearance()
        {
            if (!disposed && !suppress && !writingAppearance) UpdateModeControls();
        }

        // Detect external mode/connection changes during the existing status
        // poll. A stable drawer must not continually rebuild its controls.
        private bool AppearanceChanged(Profile p)
        {
            if (suppress || writingAppearance) return false;
            bool active = ActiveProject(p);
            if (appearanceProfile != p || appearanceMode != Appearance.Mode(p) || appearanceApp != app ||
                appearanceProject != (active ? p.Project : null) ||
                overlayPanel.IsEnabled != (PluginApi.Host(app) && (!p.Enabled || active))) return true;
            if (appearanceProject != null && (shownColor != p.TextColor || shownContrast != p.ContrastEnabled ||
                (appearanceMode == "overlay" && (shownTextAllowed != p.TextAllowed || shownTextStatus != shell.TextStatus(app))) ||
                (appearanceMode != "overlay" && shownHidden != p.Hidden))) return true;
            if (appearanceMode == "surface")
                return (layerPanel.IsEnabled && layerSliders["area"].IsEnabled != p.PageLayer) ||
                    layerSliders["footer"].Value != p.Footer;
            bool split = appearanceProject != null && (appearanceMode == "base" ? p.BaseRegions : p.OverlayRegions);
            if (zonesBox.IsChecked != split) return true;
            var slider = appearanceMode == "base" ? baseSlider : opacitySlider;
            return !slider.IsMouseCaptureWithin && slider.Value != (int)Appearance.Get(p, appearanceMode, selectedZone);
        }

        private bool RefreshAppearanceContext(Profile p, string mode)
        {
            bool active = ActiveProject(p);
            string project = active ? p.Project : null;
            if (appearanceProfile != p || appearanceApp != app || appearanceMode != mode || appearanceProject != project)
            {
                ResetAppearanceContext();
                appearanceProfile = p;
                appearanceApp = app;
                appearanceMode = mode;
                appearanceProject = project;
            }
            bool regional = active && mode != "surface";
            bool enabled = regional && (bool)Appearance.Get(p, mode, "zones");
            if (!enabled) selectedZone = "main";
            readingControls.Refresh(p, active, isDark, app == "deepseek");
            shell.ShowCaptureBorderStatus(readingControls, app);
            zonePanel.Visibility = regional ? Visibility.Visible : Visibility.Collapsed;
            zonesBox.IsChecked = enabled;
            regionTabRow.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (enabled)
            {
                foreach (var item in regionButtons)
                {
                    bool on = item.Key == selectedZone;
                    item.Value.Background = Paint(on ? (isDark ? "#3B63F6" : "#1D1F26") : (isDark ? "#242B3D" : "#F2F4F8"));
                    item.Value.Foreground = Paint(on ? "#FFFFFF" : (isDark ? "#BCC5D9" : "#4E5564"));
                    item.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    AutomationProperties.SetItemStatus(item.Value, on ? "已选" : "");
                }
            }
            bool noArea = enabled && selectedZone != "main" && (int)Appearance.Get(p, mode, selectedZone + "Percent") == 0;
            string dimension = selectedZone == "side" || selectedZone == "tools" ? "宽度" : "高度";
            zoneHint.Text = noArea ? dimension + " 0% · 完整窗口调整" : enabled ? "完整窗口可调边界" : "全窗统一";
            zoneHint.ToolTip = noArea ? "在完整窗口的区域边界中调高此区域的宽度或高度。" : null;
            string prefix = enabled ? regionButtons[selectedZone].Content + " · " : "";
            opacityHeading.Text = prefix + "壁纸不透明度";
            baseHeading.Text = prefix + "界面底色不透明度";
            AutomationProperties.SetName(opacitySlider, opacityHeading.Text);
            AutomationProperties.SetName(baseSlider, baseHeading.Text);
            AutomationProperties.SetHelpText(opacitySlider, noArea ? zoneHint.Text : "");
            AutomationProperties.SetHelpText(baseSlider, noArea ? zoneHint.Text : "");
            colorPanel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active) RefreshClientColor(p, mode);
            return active;
        }

        private bool CanEditAppearance(string mode)
        {
            if (suppress || writingAppearance || disposed || appearanceApp != app || mode != appearanceMode) return false;
            var p = shell.Settings.Profiles[app];
            return appearanceProfile == p && ActiveProject(p) && appearanceProject == p.Project && mode == Appearance.Mode(p);
        }

        private bool WriteAppearance(string mode, string field, object value)
        {
            if (!CanEditAppearance(mode) || !Appearance.Editable(shell.Settings.Profiles[app], mode, field, value)) return false;
            writingAppearance = true;
            try { shell.SetAppearance(app, mode, field, value); }
            finally { writingAppearance = false; }
            return true;
        }

        private bool SetZoneValue(string mode, int value)
        {
            var p = shell.Settings.Profiles[app];
            if (appearanceProject == null && appearanceProfile == p && !p.Enabled && appearanceApp == app && PluginApi.Host(app) &&
                mode == appearanceMode && mode == Appearance.Mode(p) && selectedZone == "main")
            {
                // Keep the original whole-window slider available before applying a wallpaper.
                if (mode == "overlay") shell.DrawerSetOpacity(app, value);
                else shell.DrawerSetBase(app, value, p.DarkBase, p.RegionSide, p.RegionTop, p.RegionBottom);
                return true;
            }
            if (!WriteAppearance(mode, selectedZone, value)) return false;
            if (mode == "base" && shownHidden != p.Hidden) RefreshClientColor(p, mode);
            return true;
        }

        private void RefreshClientColor(Profile p, string mode)
        {
            shownContrast = p.ContrastEnabled;
            shownHidden = p.Hidden;
            shownTextAllowed = p.TextAllowed;
            shownTextStatus = mode == "overlay" ? shell.TextStatus(app) : null;
            textPermissionBtn.Visibility = mode == "overlay" ? Visibility.Visible : Visibility.Collapsed;
            textPermissionBtn.Content = shownTextAllowed ? "撤销着色授权" : "允许着色";
            AutomationProperties.SetName(textPermissionBtn, "普通模式文字着色 · " + textPermissionBtn.Content);
            colorHint.Text = mode == "overlay" ?
                Shell.ClientTextMessage(shownTextStatus, p) + (shownTextStatus == "native" ? " · 跟随内容滚动" :
                    " 本机 GPU 将文字和壁纸同帧合成。") :
                mode == "base" ? (shownHidden ? "底色完全不透明，文字着色已暂停。" : "调整近中性色文字，也可能影响同色图标。") :
                !p.PageLayer ? "文字色和底栏设置将在分层连接后生效。" :
                shownHidden ? "壁纸遮罩为 100%，文字着色已暂停。" : "调整当前客户端的正文颜色。";
            AutomationProperties.SetHelpText(clientColorBox, colorHint.Text);
            colorSample.ToolTip = p.ThemeText ? "自动跟随界面深浅" : p.HasText ? p.TextColor : "客户端默认颜色";
            if (shownColor == p.TextColor) return; // Preserve unsubmitted input on routine refreshes.
            string hex = Appearance.Color(p.TextColor);
            shownColor = hex;
            DisplayHex(hex);
            Brush sample = null;
            if (hex.Length != 0)
            {
                // Custom colors must not grow the permanent palette cache.
                sample = (Brush)new BrushConverter().ConvertFromString(hex);
                sample.Freeze();
            }
            colorSample.Background = sample;
            colorSample.BorderThickness = new Thickness(sample == null ? 0 : 1);
            pickerGlyph.Visibility = sample == null ? Visibility.Visible : Visibility.Collapsed;
            foreach (Button chip in colorPresets.Children)
            {
                bool on = (string)chip.Tag == hex;
                chip.BorderBrush = on ? Paint("#7696FA") : Brushes.Transparent;
                AutomationProperties.SetItemStatus(chip, on ? "已选" : "");
            }
        }

        private void ApplyColorInput()
        {
            if (!CanEditAppearance(appearanceMode)) return;
            string input = clientColorBox.Text;
            if (input.Length != 7 || !Appearance.ValidColor(input))
            {
                ShowNotice("请按 #RRGGBB 输入文字颜色，例如 #AADDFF。");
                clientColorBox.Focus();
                clientColorBox.SelectAll();
                return;
            }
            SetClientColor(Appearance.Color(input));
        }

        private void SetClientColor(string hex)
        {
            if (Appearance.ValidColor(hex)) EditClientColor(hex);
        }

        // Only the explicit permission button passes null. Empty means reset.
        private void EditClientColor(string hex)
        {
            if (!CanEditAppearance(appearanceMode)) return;
            var p = appearanceProfile;
            var owner = target;
            int epoch = appearanceEpoch;
            string mode = appearanceMode, id = app;
            if (hex == null && (mode != "overlay" || shownTextAllowed != p.TextAllowed)) { RefreshAppearance(); return; }
            Func<bool> current = () => !disposed && epoch == appearanceEpoch && target == owner && app == id &&
                mode == appearanceMode && p == appearanceProfile && p == shell.Settings.Profiles[id] &&
                p.Project == appearanceProject && ActiveProject(p) && Appearance.Mode(p) == mode;
            bool wasPinned = pinned;
            writingAppearance = pinned = true;
            try
            {
                if (hex == null) shell.SetTextPermission(id, !shownTextAllowed, current);
                else if (shell.SetLocalTextColor(id, mode, hex, current)) shownColor = null;
            }
            finally { writingAppearance = false; pinned = wasPinned; }
            if (current())
            {
                RefreshClientColor(p, mode);
                readingControls.Refresh(p, true, isDark, app == "deepseek");
                shell.ShowCaptureBorderStatus(readingControls, app);
            }
        }

        private sealed class ColorOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; set; }
        }

        private void ChooseClientColor()
        {
            if (!CanEditAppearance(appearanceMode) || !window.IsVisible) return;
            int epoch = appearanceEpoch;
            bool wasPinned = pinned;
            var ownerTarget = target;
            string before = shownColor;
            string chosen;
            pinned = true;
            try
            {
                using (var dialog = new Forms.ColorDialog { FullOpen = true, AnyColor = true })
                {
                    string initial = Appearance.Color(clientColorBox.Text);
                    if (initial.Length == 0) initial = before;
                    if (String.IsNullOrEmpty(initial)) initial = appearanceProfile.DarkBase ? "#FFFFFF" : "#181A20";
                    dialog.Color = System.Drawing.ColorTranslator.FromHtml(initial);
                    var owner = new ColorOwner { Handle = new WindowInteropHelper(window).Handle };
                    if (dialog.ShowDialog(owner) != Forms.DialogResult.OK) return;
                    var c = dialog.Color;
                    chosen = String.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                }
            }
            catch (Exception)
            {
                if (!disposed && window.IsVisible && epoch == appearanceEpoch) ShowNotice("无法打开调色板，请输入 #RRGGBB。");
                return;
            }
            finally { pinned = wasPinned; }
            if (disposed || !window.IsVisible || epoch != appearanceEpoch || target != ownerTarget ||
                !CanEditAppearance(appearanceMode) || before != Appearance.Color(appearanceProfile.TextColor)) return;
            SetClientColor(chosen);
        }
    }
}
