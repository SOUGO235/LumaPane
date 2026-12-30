using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LumaPane
{
    // The main picker and its compact drawer share the same controls. The
    // border preference is deliberately local, outside the panel protocol.
    internal sealed class ReadingControls : StackPanel
    {
        private readonly Action<string, object> edit;
        private readonly Button preset;
        private readonly TextBlock title, leftValue, bottomValue, leftTitle, bottomTitle;
        private readonly Slider left, bottom;
        private readonly CheckBox protect, border;
        private bool refreshing;

        internal ReadingControls(Action<string, object> edit)
        {
            this.edit = edit;
            Visibility = Visibility.Collapsed;
            Margin = new Thickness(0, 3, 0, 9);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            preset = new Button {
                Name = "ReadingPreset", Content = "套用阅读布局", Padding = new Thickness(9, 4, 9, 4),
                FontSize = 11.5, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand, ToolTip = "开启六区，按主区设置降低两侧及输入区的壁纸占比，重设边界与渐变。保留主区、字色和授权。"
            };
            preset.Click += (s, e) => Write("readingPreset", true);
            DockPanel.SetDock(preset, Dock.Right);
            row.Children.Add(preset);
            title = new TextBlock { Text = "阅读渐变", FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(title);
            Children.Add(row);
            left = Fade("leftFade", "向左加深", out leftTitle, out leftValue);
            bottom = Fade("bottomFade", "向下加深", out bottomTitle, out bottomValue);
            protect = Toggle("ProtectText", "自动增强文字对比度", "未选字色时跟随界面深浅，选色后保留所选色并增强衬底。普通模式需先允许着色。恢复默认可停用。");
            protect.Click += (s, e) => Write("protectText", protect.IsChecked == true);
            border = Toggle("ClientBorderless", "隐藏捕获黄框", "仅限当前客户端，需 Windows 允许。不会修改系统隐私设置或授予窗口捕获权限。");
            border.Click += (s, e) => Write("borderless", border.IsChecked == true);
        }

        private void Write(string field, object value)
        {
            if (!refreshing && Visibility == Visibility.Visible) edit(field, value);
        }

        private CheckBox Toggle(string name, string text, string hint)
        {
            var box = new CheckBox { Name = name, Content = text, FontSize = 11.8, Cursor = Cursors.Hand,
                Margin = new Thickness(0, 4, 0, 1), ToolTip = hint };
            Children.Add(box);
            return box;
        }

        private Slider Fade(string id, string text, out TextBlock caption, out TextBlock value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 2) };
            caption = new TextBlock { Text = text, FontSize = 11.8, Width = 66, VerticalAlignment = VerticalAlignment.Center };
            value = new TextBlock { Width = 41, FontSize = 11.8, TextAlignment = TextAlignment.Right,
                FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider { Name = id, Maximum = 100, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "设为 0% 关闭此方向的渐变" };
            AutomationProperties.SetName(slider, "阅读渐变 · " + text);
            var label = value;
            slider.ValueChanged += (s, e) =>
            {
                label.Text = Math.Round(e.NewValue) + "%";
                Write(id, (int)Math.Round(e.NewValue));
            };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(caption);
            row.Children.Add(slider);
            Children.Add(row);
            return slider;
        }

        internal void SetBorderStatus(bool? accepted)
        {
            string text = "隐藏捕获黄框";
            if (border.IsChecked == true && accepted.HasValue)
                text += accepted.Value ? " · 系统已接受" : " · 系统未接受";
            if (!Equals(border.Content, text)) border.Content = text;
        }

        internal void Refresh(Profile p, bool visible, bool dark, bool deepSeek)
        {
            refreshing = true;
            try
            {
                Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) return;
                bool page = Appearance.Mode(p) == "surface";
                preset.Visibility = page ? Visibility.Collapsed : Visibility.Visible;
                border.Visibility = page ? Visibility.Collapsed : Visibility.Visible;
                title.Foreground = protect.Foreground = border.Foreground = dark ? Brushes.WhiteSmoke : Brushes.Black;
                leftTitle.Foreground = bottomTitle.Foreground = dark ? Brushes.LightGray : Brushes.DimGray;
                leftValue.Foreground = bottomValue.Foreground = preset.Foreground = dark ? Brushes.LightBlue : Brushes.RoyalBlue;
                preset.Background = dark ? Brushes.DarkSlateGray : Brushes.AliceBlue;
                if (left.Value != p.LeftFade) left.Value = p.LeftFade;
                if (bottom.Value != p.BottomFade) bottom.Value = p.BottomFade;
                leftValue.Text = p.LeftFade + "%";
                bottomValue.Text = p.BottomFade + "%";
                bool needsPermission = !page && !p.UseBase && !p.TextAllowed && p.ContrastEnabled;
                string detail = needsPermission ? " · 需允许着色" : p.ThemeText ? " · 跟随主题" :
                    deepSeek && !p.UseBase ? " · GPU" : "";
                protect.Content = "自动增强文字对比度" + detail;
                protect.IsChecked = p.ContrastEnabled;
                border.IsChecked = p.Borderless;
                if (!p.Borderless) SetBorderStatus(null);
            }
            finally { refreshing = false; }
        }
    }

    internal sealed partial class Shell
    {
        private ReadingControls readingControls;
        internal void ShowCaptureBorderStatus(ReadingControls controls, string id)
        {
            if (controls == null || controls.Visibility != Visibility.Visible) return;
            var profile = settings.Profiles[id];
            controls.SetBorderStatus(!isolated && profile.Borderless ? manager.BorderStatus(id) : null);
        }

        internal void SetCaptureBorder(string id, bool hide)
        {
            if (disposed || quitting || !PluginApi.Host(id)) return;
            var profile = settings.Profiles[id];
            if (profile.Borderless == hide || Appearance.Mode(profile) == "surface") return;
            profile.Borderless = hide;
            Changed();
            if (!isolated) manager.Sync();
            RefreshAppearanceHost(id, Appearance.Mode(profile));
        }
    }
}
