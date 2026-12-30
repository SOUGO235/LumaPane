using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        // The preview only uses the local cover and sample text. Keep one
        // custom brush, so dragging the color picker cannot grow Paint's cache.
        private string previewTextHex;
        private Brush previewTextBrush;

        private Brush PreviewTextColor(bool active)
        {
            if (!active || Profile.Hidden || String.IsNullOrEmpty(Profile.TextColor)) return null;
            if (previewTextHex == Profile.TextColor) return previewTextBrush;
            string value = Appearance.Color(Profile.TextColor);
            if (String.IsNullOrEmpty(value)) return null;
            if (value != previewTextHex)
            {
                previewTextBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
                previewTextBrush.Freeze();
                previewTextHex = value;
            }
            return previewTextBrush;
        }

        private void PreviewFill(string name, string color, int opacity)
        {
            var fill = Get<Border>(name);
            fill.Background = Paint(color);
            fill.Opacity = opacity / 100.0;
        }

        private void PreviewCell(Grid grid, FrameworkElement cell, int column, int row, int columns, int rows)
        {
            Grid.SetColumn(cell, column);
            Grid.SetRow(cell, row);
            Grid.SetColumnSpan(cell, columns);
            Grid.SetRowSpan(cell, rows);
            grid.Children.Add(cell);
            Window.RegisterName(cell.Name, cell);
        }

        private void PreviewZone(Grid grid, string key, string caption, int col, int row, int cols = 1, int rows = 1)
        {
            var fill = new Border { Name = "Region" + key + "Fill" };
            PreviewCell(grid, fill, col, row, cols, rows);
            if (caption == null) return;
            bool main = key == "Center";
            bool strip = key == "Top" || key == "Footer";
            var title = new TextBlock {
                Text = caption, FontSize = main ? 14 : strip ? 11 : 12,
                HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.SemiBold
            };
            var label = new Viewbox {
                Name = "Region" + key + "Label", StretchDirection = StretchDirection.DownOnly,
                Visibility = Visibility.Collapsed
            };
            TextBlock sample = null;
            if (main)
            {
                var stack = new StackPanel();
                label.Child = stack;
                stack.Children.Add(title);
                sample = new TextBlock {
                    Name = "RegionSampleText", FontSize = 12, Margin = new Thickness(0, 3, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                stack.Children.Add(sample);
                Window.RegisterName(sample.Name, sample);
            }
            else label.Child = title;
            PreviewCell(grid, label, col, row, cols, rows);
            // Hide captions rather than reducing them to a stripe at 0–1%.
            fill.SizeChanged += (sender, args) =>
            {
                Size size = args.NewSize;
                label.Visibility = size.Width >= 20 && size.Height >= 11 ? Visibility.Visible : Visibility.Collapsed;
                if (sample != null)
                    sample.Visibility = size.Width >= 84 && size.Height >= 38 ? Visibility.Visible : Visibility.Collapsed;
            };
        }

        private void BuildRegionPreview(Grid grid)
        {
            for (int i = 0; i < 5; ++i) grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 4; ++i) grid.RowDefinitions.Add(new RowDefinition());
            PreviewZone(grid, "Side", "侧栏", 0, 0, 1, 4);
            PreviewZone(grid, "Tools", "右栏", 4, 0, 1, 4);
            PreviewZone(grid, "Top", "顶部栏", 1, 0, 3);
            PreviewZone(grid, "Center", "主区", 1, 1, 3);
            PreviewZone(grid, "InputLeft", null, 1, 2);
            PreviewZone(grid, "Bottom", "输入框", 2, 2);
            PreviewZone(grid, "InputRight", null, 3, 2);
            PreviewZone(grid, "Footer", "底栏", 1, 3, 3);
        }

        private void ZoneFill(string key, string color, int panel, int wallpaper, bool useBase)
        {
            // The artwork spans the entire preview once. An opaque client
            // surface above it is the inverse of ordinary wallpaper strength.
            int opacity = useBase ? panel : 100 - (Profile.LightBoost ? LightTone.Weight(wallpaper) : wallpaper);
            PreviewFill("Region" + key + "Fill", color, opacity);
        }

        private void PreviewRegions(Grid demo, bool light, bool useBase)
        {
            if (demo.ColumnDefinitions.Count == 0) BuildRegionPreview(demo);
            var p = Profile;
            int tools = Math.Min(90 - p.SidePercent, p.ToolsPercent);
            double middle = 100 - p.SidePercent - tools;
            double input = middle * p.InputWidth / 100;
            double gutter = (middle - input) / 2;
            var widths = new[] { p.SidePercent, gutter, input, gutter, tools };
            var heights = new[] { p.TopPercent, 100 - p.TopPercent - p.BottomPercent - p.FooterPercent,
                p.BottomPercent, p.FooterPercent };
            for (int i = 0; i < widths.Length; ++i)
                demo.ColumnDefinitions[i].Width = new GridLength(widths[i], GridUnitType.Star);
            for (int i = 0; i < heights.Length; ++i)
                demo.RowDefinitions[i].Height = new GridLength(heights[i], GridUnitType.Star);
            string color = light ? "#F2F3F5" : "#171A21";
            ZoneFill("Side", color, p.RegionSide, p.OverlaySide, useBase);
            ZoneFill("Tools", color, p.RegionTools, p.OverlayTools, useBase);
            ZoneFill("Top", color, p.RegionTop, p.OverlayTop, useBase);
            ZoneFill("Center", color, p.PanelOpacity, p.Strength, useBase);
            ZoneFill("InputLeft", color, p.PanelOpacity, p.Strength, useBase);
            ZoneFill("InputRight", color, p.PanelOpacity, p.Strength, useBase);
            ZoneFill("Bottom", color, p.RegionBottom, p.OverlayBottom, useBase);
            ZoneFill("Footer", color, p.RegionFooter, p.OverlayFooter, useBase);
            var sample = Text("RegionSampleText");
            sample.Text = Name + " · 文字示例";
            sample.Foreground = Text("SampleTitle").Foreground;
        }

        private static int PreviewStrength(Profile p)
        {
            int max = p.Strength;
            if (p.SidePercent > 0) max = Math.Max(max, p.OverlaySide);
            if (p.ToolsPercent > 0) max = Math.Max(max, p.OverlayTools);
            if (p.TopPercent > 0) max = Math.Max(max, p.OverlayTop);
            if (p.BottomPercent > 0) max = Math.Max(max, p.OverlayBottom);
            if (p.FooterPercent > 0) max = Math.Max(max, p.OverlayFooter);
            return max;
        }

        private void LayerPreview(bool page, bool useBase, bool split, bool light)
        {
            var art = Get<Border>("DemoArt");
            var demo = Get<Grid>("LayerDemo");
            var sample = Get<Panel>("Sample");
            var regions = Get<Grid>("RegionDemo");
            demo.Visibility = page ? Visibility.Visible : Visibility.Collapsed;
            regions.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
            sample.Visibility = previewMode == 0 || split ? Visibility.Collapsed : Visibility.Visible;
            bool textActive = page || useBase || (Profile.TextAllowed && PluginApi.Host(AppId));
            var ink = PreviewTextColor(textActive);
            if (ink == null && textActive && Profile.ThemeText && !Profile.Hidden)
                ink = Paint(light ? "#13171D" : "#FFFFFF");
            Text("SampleTitle").Foreground = ink ?? Paint(light ? "#1A1D29" : "#F1F3F6");
            Text("SampleBody").Foreground = ink ?? Paint(light ? "#505763" : "#C9CDD7");
            if (split) PreviewRegions(regions, light, useBase);
            bool themed = previewMode != 0 && !Profile.Hidden && PluginApi.Host(AppId);
            Get<Border>("DemoLeftFade").Opacity = themed ? Profile.LeftFade / 100.0 : 0;
            Get<Border>("DemoBottomFade").Opacity = themed ? Profile.BottomFade / 100.0 : 0;
            Panel.SetZIndex(sample, page || useBase || ink != null ? 2 : 0);
            bool tools = page && SupportsLayer("Tools");
            sample.Margin = page ? new Thickness(62, 10, tools ? 57 : 13, 8) : new Thickness(18, 20, 16, 14);
            Text("SampleTitle").Margin = new Thickness(0, page ? 14 : 19, 0, 0);
            Text("SampleBody").Margin = new Thickness(0, page ? 3 : 7, 0, 0);
            int blur = page ? Profile.Blur : useBase ? Profile.Softness : 0;
            var effect = art.Effect as BlurEffect;
            if (blur == 0) art.Effect = null;
            else if (effect == null || effect.Radius != blur)
                art.Effect = new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance };
            if (!page) return;
            string fill = light ? "#FFFFFF" : "#131519";
            PreviewFill("LayerSide", fill, Profile.Sidebar);
            PreviewFill("LayerCenter", fill, Profile.Area);
            Get<Grid>("LayerTools").Visibility = tools ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("LayerCenter").CornerRadius = new CornerRadius(0, 0, tools ? 0 : 12, 0);
            if (tools) PreviewFill("LayerToolsFill", fill, Profile.ToolsOpacity);
            PreviewFill("LayerTopbar", fill, Profile.Topbar);
            var footer = Get<Border>("LayerFooter");
            footer.Visibility = Text("LayerFooterLabel").Visibility =
                Profile.Footer > 0 ? Visibility.Visible : Visibility.Collapsed;
            footer.CornerRadius = new CornerRadius(0, 0, tools ? 0 : 12, 0);
            PreviewFill("LayerFooter", fill, Profile.Footer);
            string panel = light ? "F4F6F8" : "1A1B21";
            var bubble = Get<Border>("LayerBubble");
            bubble.Visibility = AppId == "codex" ? Visibility.Visible : Visibility.Collapsed;
            bubble.Background = Paint(String.Format("#{0:X2}", (Profile.Bubble * 255 + 50) / 100) + panel);
            Get<Border>("LayerInput").Background = Paint(String.Format("#{0:X2}", (Profile.Composer * 255 + 50) / 100) + panel);
            Get<Border>("LayerLine").Background = Paint(light ? "#77373C4B" : "#95EDEDF2");
            Text("LayerIcon").Foreground = Text("LayerPlus").Foreground = Paint(light ? "#343946" : "#DCE1E8");
        }
    }
}
