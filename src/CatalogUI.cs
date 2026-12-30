using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        private const int PageSize = 36;
        private readonly Random random = new Random();
        private readonly DispatcherTimer searchDelay = new DispatcherTimer();
        private readonly Dictionary<string, Button> filters = new Dictionary<string, Button>();
        private readonly List<Card> tiles = new List<Card>();
        private readonly List<Wallpaper> results = new List<Wallpaper>();
        private readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim imageWorkers = new SemaphoreSlim(3);
        private string filter = "all";
        private int page, generation, previewMode;
        private HashSet<string> desktop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private BitmapSource preview, lightPreview;
        private string previewKey;
        private int Pages { get { return Math.Max(1, (results.Count + PageSize - 1) / PageSize); } }

        private static string Kind(Wallpaper p)
        {
            switch (p.Kind)
            {
                case "web": return "网页";
                case "video": return "视频";
                case "scene": return "场景";
                case "preset": return "预设";
                case "application": return "应用程序";
                default: return "其他";
            }
        }
        private static string Origin(Wallpaper p)
        {
            switch (p.Source)
            {
                case "workshop": return "创意工坊";
                case "default": return "引擎内置";
                case "local": return "本地项目";
                default: return "添加目录";
            }
        }
        private bool Starred(Wallpaper p) { return settings.Favorites.Contains(p.Project, StringComparer.OrdinalIgnoreCase); }

        private void SetupBrowser()
        {
            var ids = new[] { "all", "scene", "video", "web", "preset", "star" };
            var names = new[] { "全部", "场景", "视频", "网页", "预设", "收藏" };
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var b = new Button { Content = names[i], Style = StyleOf("Chip"), Margin = new Thickness(0, 0, 3, 0),
                    Padding = new Thickness(12, 6, 12, 6) };
                filters[id] = b;
                Get<WrapPanel>("Filters").Children.Add(b);
                b.Click += (s, e) => { filter = id; Filter(false); };
            }
            searchDelay.Interval = TimeSpan.FromMilliseconds(160);
            searchDelay.Tick += (s, e) => { searchDelay.Stop(); Filter(false); };
            Get<TextBox>("Search").TextChanged += (s, e) =>
            {
                bool empty = Get<TextBox>("Search").Text.Length == 0;
                Text("Placeholder").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                Btn("ClearSearch").Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                searchDelay.Stop(); searchDelay.Start();
            };
            Btn("ClearSearch").Click += (s, e) => Get<TextBox>("Search").Clear();
            Btn("Extra").Click += (s, e) => AddRoot();
            Btn("Desktop").Click += (s, e) =>
            {
                if (!isolated) desktop = DesktopSelection.Read(library);
                if (desktop.Count == 0)
                {
                    Notify("尚未匹配到当前用户保存在 Wallpaper Engine 中的桌面项目。请按 F5 刷新，或直接选取库中的壁纸。");
                    return;
                }
                Get<TextBox>("Search").Clear();
                searchDelay.Stop();
                filter = filter == "desktop" ? "all" : "desktop";
                Filter(false);
                if (filter == "desktop" && results.Count != 0) Pick(results[0]);
            };
            Btn("Reload").Click += (s, e) => Rescan(false);
            Btn("EmptyAction").Click += (s, e) =>
            {
                if (library.Items.Count == 0) AddRoot();
                else
                {
                    filter = "all";
                    Get<TextBox>("Search").Clear();
                    Filter(false);
                }
            };
            Btn("Prev").Click += (s, e) => { if (page > 0) { page--; Fill(); } };
            Btn("Next").Click += (s, e) => { if (page + 1 < Pages) { page++; Fill(); } };
            Btn("Random").Click += (s, e) =>
            {
                if (results.Count == 0) return;
                int at = random.Next(results.Count);
                if (results.Count > 1 && results[at] == choice) at = (at + 1) % results.Count;
                page = at / PageSize;
                Fill(); Pick(results[at]);
                Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    var card = tiles.Find(t => t.Item == choice);
                    if (card != null) card.Frame.BringIntoView();
                }));
            };
            Get<ScrollViewer>("CardsScroll").SizeChanged += (s, e) => ArrangeCards();
            Get<ScrollViewer>("CardsScroll").ScrollChanged += (s, e) =>
            {
                if (e.ViewportWidthChange != 0) ArrangeCards();
            };
            var frame = Get<Border>("DemoFrame");
            var regions = Get<Grid>("RegionDemo");
            frame.SizeChanged += (s, e) =>
            {
                if (e.WidthChanged) frame.Height = Math.Max(120, Math.Round(e.NewSize.Width * .5625));
                // Blur can extend beyond the artwork. Clip the entire preview
                // after effects have been applied, using the frame's radius.
                double radius = frame.CornerRadius.TopLeft;
                var clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
                clip.Freeze();
                frame.Child.Clip = regions.Clip = clip;
            };
        }

        private void EnableScan(bool enabled)
        {
            if (Window == null || disposed) return;
            Btn("Reload").IsEnabled = enabled;
            Btn("AddRoot").IsEnabled = Btn("Extra").IsEnabled = enabled;
            Btn("AutoEngine").IsEnabled = Btn("BrowseEngine").IsEnabled = enabled;
        }

        private async void Rescan(bool recover)
        {
            if (scanning || isolated || disposed) return;
            scanning = true;
            EnableScan(false);
            Indicate();
            try
            {
                string engine = settings.EnginePath;
                var roots = settings.Roots.ToList();
                string recoveryWarning = null;
                HashSet<string> currentDesktop = null;
                var data = await Task.Run(() =>
                {
                    var scanned = Library.Scan(engine, roots.ToArray());
                    currentDesktop = DesktopSelection.Read(scanned);
                    if (recover)
                    {
                        try { EngineWindow.Recover(scanned.Engine); }
                        catch (Exception ex) { recoveryWarning = ex.Message; }
                    }
                    return scanned;
                });
                if (disposed) return;
                // The dock also needs the desktop filter in tray-only mode.
                desktop = currentDesktop;
                SetCatalog(data);
                if (recoveryWarning != null) Notify(recoveryWarning);
                else if (!recover) Notify("已刷新 · " + data.Items.Count + " 张壁纸" +
                    (data.Errors.Count == 0 ? "" : "，部分目录请在设置中检查。"));
            }
            catch (Exception ex)
            {
                if (Window != null)
                {
                    Text("EmptyTitle").Text = "壁纸库暂时无法读取";
                    Text("EmptyDetail").Text = ex.Message;
                }
                Notify(ex.Message);
            }
            finally
            {
                scanning = false;
                PollAudio(true);
                if (recover && !disposed && endpoint == null) endpoint = new PluginApi.Endpoint(this);
                EnableScan(true);
                Indicate();
            }
        }

        internal void SetCatalog(Library data)
        {
            StopPreview();
            library = data;
            if (!isolated) manager.Catalog(data);
            if (Window != null) DisplayCatalog();
            dock.RefreshDrawer();
        }

        private void DisplayCatalog()
        {
            var data = library;
            var path = choice == null ? Profile.Project : choice.Project;
            cache.Clear(); previewKey = null;
            choice = library.Items.FirstOrDefault(t => String.Equals(t.Project, path, StringComparison.OrdinalIgnoreCase))
                ?? library.Items.FirstOrDefault(t => desktop.Contains(t.Project))
                ?? library.Items.FirstOrDefault(t => t.Source == "default" && t.Title == "Neon Sunset")
                ?? library.Items.FirstOrDefault();
            if (choice != null && !choice.CanPlay) Box("Still").IsChecked = true;
            Text("Total").Text = library.Items.Count.ToString();
            Text("EnginePath").Text = String.IsNullOrEmpty(data.Engine) ? "未找到引擎，可手动选择" : data.Engine;
            Text("EnginePath").ToolTip = Text("EnginePath").Text;
            Text("ScanErrors").Text = String.Join("\n", data.Errors.Distinct().Take(4));
            Text("ScanErrors").Visibility = data.Errors.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Filter(true);
            ShowPreview();
            Indicate();
        }

        private void Filter(bool reveal)
        {
            if (disposed) return;
            foreach (var p in filters) Highlight(p.Value, p.Key == filter);
            Highlight(Btn("Desktop"), filter == "desktop");
            var terms = Get<TextBox>("Search").Text.Split(new[] { ' ', '\t', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            results.Clear();
            var favorites = new HashSet<string>(settings.Favorites, StringComparer.OrdinalIgnoreCase);
            foreach (var item in library.Items.OrderByDescending(i => Profile.Enabled &&
                String.Equals(Profile.Project, i.Project, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(i => desktop.Contains(i.Project)).ThenByDescending(i => favorites.Contains(i.Project)))
            {
                if (filter != "all" && (filter == "star" ? !favorites.Contains(item.Project) :
                    filter == "desktop" ? !desktop.Contains(item.Project) : item.Kind != filter)) continue;
                string keywords = item.Title + " " + Kind(item) + " " + Origin(item) + " " + item.Source + " " + item.Id + " " + item.Kind;
                if (terms.All(t => keywords.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)) results.Add(item);
            }
            if (reveal && choice != null && results.Remove(choice)) results.Insert(0, choice);
            page = 0;
            Fill();
        }

        private void Fill()
        {
            generation++;
            tiles.Clear();
            var host = Get<WrapPanel>("Cards");
            host.Children.Clear();
            Get<ScrollViewer>("CardsScroll").ScrollToTop();
            int start = page * PageSize;
            bool empty = results.Count == 0;
            Get<StackPanel>("Empty").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            Btn("Random").IsEnabled = !empty;
            if (empty)
            {
                bool noLibrary = library.Items.Count == 0;
                Text("EmptyTitle").Text = noLibrary ? "还没有找到壁纸" : filter == "star" ? "还没有匹配的收藏" : "没有匹配的壁纸";
                Text("EmptyDetail").Text = noLibrary ? "请选择含有 project.json 的项目目录，或在设置里指定 Wallpaper Engine 的位置。" :
                    filter == "star" ? "点击封面右上角的爱心收藏喜欢的壁纸。" : "试试其他关键词或分类。";
                Btn("EmptyAction").Content = noLibrary ? "添加目录" : "查看全部壁纸";
                Btn("EmptyAction").Visibility = Visibility.Visible;
            }
            foreach (var item in results.Skip(start).Take(PageSize))
            {
                var card = MakeCard(item);
                tiles.Add(card);
                host.Children.Add(card.Frame);
                int batch = generation;
                Window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!disposed && batch == generation) Thumbnail(card, batch);
                }));
            }
            Text("PageNumber").Text = (page + 1) + "  /  " + Pages;
            Get<StackPanel>("PageButtons").Visibility = Pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            Btn("Prev").IsEnabled = page > 0;
            Btn("Next").IsEnabled = page + 1 < Pages;
            Text("Counts").Text = empty ? "0 张壁纸" : (start + 1) + " – " + (start + tiles.Count) + "   /   共 " +
                results.Count + " 张" + (settings.Favorites.Count == 0 ? "" : "      ·      收藏 " + library.Items.Count(Starred) + " 张");
            ArrangeCards();
            RefreshMarkers();
        }

        private void ArrangeCards()
        {
            var scroller = Get<ScrollViewer>("CardsScroll");
            double w = scroller.ViewportWidth > 0 ? scroller.ViewportWidth - 2 :
                scroller.ActualWidth - Math.Max(22, SystemParameters.VerticalScrollBarWidth + 4);
            if (w < 10) w = 636;
            int cols = Math.Max(2, Math.Min(7, (int)(w / 221)));
            double step = Math.Floor(w / cols);
            foreach (var t in tiles)
            {
                t.Frame.Width = Math.Max(90, step - 15);
                t.Art.Height = Math.Round((t.Frame.Width - 8) * 0.5625);
            }
        }

        private sealed class Card
        {
            internal Wallpaper Item;
            internal Grid Frame;
            internal Border Art, Edge;
            internal Button Heart;
            internal TextBlock Info;
        }

        private Card MakeCard(Wallpaper item)
        {
            var tile = new Card { Item = item };
            tile.Frame = new Grid { Margin = new Thickness(0, 0, 15, 15) };
            var area = new StackPanel();
            var strip = new Grid();
            tile.Edge = new Border { BorderThickness = new Thickness(2), Padding = new Thickness(2), CornerRadius = new CornerRadius(15),
                Background = Brushes.Transparent, SnapsToDevicePixels = true };
            tile.Art = new Border { CornerRadius = new CornerRadius(11), Background = Paint("#E6E8ED") };
            var placeholder = new TextBlock { Text = "\uEB9F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                Foreground = Paint("#9399A5"), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center };
            tile.Art.Child = placeholder;
            tile.Edge.Child = tile.Art;
            strip.Children.Add(tile.Edge);
            area.Children.Add(strip);
            var title = new TextBlock { Text = item.Title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = Paint("#242730"), Margin = new Thickness(5, 5, 5, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            tile.Info = new TextBlock { FontSize = 12, Margin = new Thickness(5, 2, 5, 0), Foreground = Paint("#676E7B") };
            area.Children.Add(title);
            area.Children.Add(tile.Info);
            var select = new Button { Style = StyleOf("Tile"), Padding = new Thickness(0), BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = area,
                ToolTip = item.Title + "\n" + Kind(item) + " · " + Origin(item) +
                    (String.IsNullOrEmpty(item.Id) ? "" : " · " + item.Id) };
            AutomationProperties.SetName(select, item.Title);
            select.Click += (s, e) => Pick(item);
            tile.Frame.Children.Add(select);
            tile.Heart = new Button { Style = StyleOf("Heart"), Height = 28, Width = 28,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                FontSize = 14, Background = Paint("#880C0E14"), Margin = new Thickness(0, 13, 13, 0) };
            tile.Heart.Click += (s, e) =>
            {
                if (Starred(item)) settings.Favorites.RemoveAll(x => String.Equals(x, item.Project, StringComparison.OrdinalIgnoreCase));
                else if (settings.Favorites.Count >= 4000) { Notify("收藏数量已达 4000 张，请先移除部分收藏。"); return; }
                else settings.Favorites.Add(item.Project);
                Changed();
                if (filter == "star") Filter(false);
                else RefreshMarkers();
            };
            tile.Frame.Children.Add(tile.Heart);
            return tile;
        }

        private async void Thumbnail(Card card, int batch)
        {
            if (String.IsNullOrWhiteSpace(card.Item.Preview)) return;
            BitmapSource img;
            if (!cache.TryGetValue(card.Item.Preview, out img))
            {
                await imageWorkers.WaitAsync();
                try
                {
                    if (disposed || batch != generation) return;
                    img = await Task.Run(() => Pictures.Read(card.Item.Preview, 440));
                    if (disposed || batch != generation) return;
                    if (cache.Count >= 100) cache.Remove(cache.Keys.First());
                    cache[card.Item.Preview] = img;
                }
                finally { imageWorkers.Release(); }
            }
            if (img == null) return;
            card.Art.Child = null;
            card.Art.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        }

        private void Pick(Wallpaper item)
        {
            if (item == null) return;
            if (choice != item) StopPreview();
            if (choice != null && !choice.CanPlay && item.CanPlay) Box("Still").IsChecked = Profile.Still;
            choice = item;
            if (!item.CanPlay) Box("Still").IsChecked = true;
            ShowPreview();
            RefreshMarkers();
        }

        private void RefreshMarkers()
        {
            foreach (var t in tiles)
            {
                bool selected = choice == t.Item;
                bool favorite = Starred(t.Item);
                bool applied = Profile.Enabled && String.Equals(t.Item.Project, Profile.Project, StringComparison.OrdinalIgnoreCase);
                t.Edge.BorderBrush = selected ? Paint("#355DE0") : Brushes.Transparent;
                t.Heart.Content = favorite ? "\uEB52" : "\uEB51";
                t.Heart.Foreground = favorite ? Paint("#FBA9BC") : Paint("#EFF7F5");
                t.Heart.ToolTip = favorite ? "取消收藏" : "收藏";
                AutomationProperties.SetName(t.Heart, t.Heart.ToolTip + " · " + t.Item.Title);
                t.Info.Text = (applied ? "已应用 · " : desktop.Contains(t.Item.Project) ? "桌面 · " : "") + Kind(t.Item) + " · " + Origin(t.Item);
                t.Info.Foreground = applied ? Paint("#3559C8") : Paint("#717683");
            }
        }

        private void ShowPreview()
        {
            if (choice != null && choice.CanPlay && String.IsNullOrEmpty(choice.Preview))
                Box("Still").IsChecked = false;
            bool still = Box("Still").IsChecked == true;
            bool available = choice != null && (still ? !String.IsNullOrEmpty(choice.Preview) : choice.CanPlay);
            Btn("Apply").IsEnabled = Btn("All").IsEnabled = available;
            Btn("Live").IsEnabled = choice != null && choice.CanPlay;
            Btn("Export").IsEnabled = !exportBusy && choice != null && !String.IsNullOrEmpty(choice.Preview);
            Box("Still").IsEnabled = choice != null && choice.CanPlay && !String.IsNullOrEmpty(choice.Preview);
            Text("SelectedTitle").Text = choice == null ? "选择一张壁纸" : choice.Title;
            Text("SelectedTitle").ToolTip = choice == null ? null : choice.Title;
            Text("SelectedKind").Text = choice == null ? "预览区会展示背景混合效果" :
                Kind(choice) + "  ·  " + Origin(choice) + "  ·  " + (still ? "静态封面" : "动态壁纸");
            string warning = choice == null ? "" : !choice.CanPlay ? choice.Reason : !still && choice.RequiresWebConsent ?
                "网页内容可能访问网络，请确认来源可信。" : "";
            Text("SelectedWarning").Text = warning;
            Text("SelectedWarning").Visibility = warning.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (choice == null) { previewKey = null; preview = lightPreview = null; }
            else if (previewKey != choice.Preview)
            {
                previewKey = choice.Preview;
                lightPreview = null;
                preview = Pictures.Read(choice.Preview, 620);
            }
            DrawPreview();
        }

        private void TintPreset(string name, int level, bool panel = false)
        {
            var button = Btn(name);
            bool selected = (panel ? Profile.PanelOpacity : Profile.Strength) == level;
            button.Foreground = Paint(selected ? "#274BBF" : "#4D5362");
            button.BorderBrush = Paint(selected ? "#97AEFF" : "#E1E5ED");
            button.Background = Paint(selected ? "#EDF1FF" : "#FFFFFF");
            button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private void DrawPreview()
        {
            foreach (var pair in fitButtons) Highlight(pair.Value, pair.Key == Profile.Fit);
            TintPreset("Gentle", 10);
            TintPreset("Standard", 18);
            TintPreset("Vivid", 36);
            TintPreset("Rich", 52);
            TintPreset("Bare", 0, true);
            TintPreset("ClearGlass", 20, true);
            TintPreset("SoftGlass", 45, true);
            TintPreset("Solid", 100, true);
            Text("PanelLevel").Text = Profile.PanelOpacity + "%";
            Text("SoftnessLevel").Text = Profile.Softness + " px";
            Text("PanelHint").Text = Profile.UseBase && Profile.Hidden ? "原界面完全不透明，已释放壁纸。" :
                Profile.BaseRegions ? "以上预设仅调整主区，其他区域可分别设置。" :
                "向左显出壁纸，向右保留更多界面底色。";
            Text("Level").Text = Profile.Strength + "%";
            var art = Get<Border>("DemoArt");
            bool light = previewMode == 1;
            Get<Border>("DemoFrame").Background = Paint(light ? "#F2F3F5" : "#171A21");
            Text("SampleBody").Text = "›   " + Name;
            Text("ModeText").Text = previewMode == 0 ? "封面" : light ? "浅色预览" : "深色预览";
            Text("ModeIcon").Text = previewMode == 0 ? "\uEB9F" : light ? "\uE706" : "\uE708";
            Text("PreviewEmpty").Visibility = preview == null && previewMode == 0 ? Visibility.Visible : Visibility.Collapsed;
            string mode = PluginApi.Host(AppId) ? Appearance.Mode(Profile) : "overlay";
            bool zones = mode == "overlay" && AppId != "terminal" && Profile.OverlayRegions;
            int strongest = zones ? PreviewStrength(Profile) : Profile.Strength;
            Text("HighStrength").Text = strongest == 0 ? "壁纸已隐藏，向右拖动可恢复。" : "不透明度较高，可能影响小字的可读性。";
            Text("HighStrength").Visibility = strongest > 40 || strongest == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool baseMode = mode == "base" && previewMode != 0;
            bool pageMode = mode == "surface" && previewMode != 0;
            bool split = (baseMode && Profile.BaseRegions) || (zones && previewMode != 0);
            LayerPreview(pageMode, baseMode, split, light);
            bool boost = Profile.LightBoost && !baseMode && !pageMode && previewMode != 0;
            if (boost && lightPreview == null && preview != null) lightPreview = LightTone.Preview(preview);
            var artwork = boost ? lightPreview : preview;
            art.Opacity = previewMode == 0 || split ? 1 : (pageMode ? 100 - Profile.Shade : baseMode ? 100 - Profile.PanelOpacity :
                boost ? LightTone.Weight(Profile.Strength) : Profile.Strength) / 100.0;
            var brush = art.Background as ImageBrush;
            var stretch = Profile.Fit == "stretch" ? Stretch.Fill : Profile.Fit == "contain" ? Stretch.Uniform : Stretch.UniformToFill;
            if (artwork == null) art.Background = null;
            else if (brush == null || brush.ImageSource != artwork || brush.Stretch != stretch)
                art.Background = new ImageBrush(artwork) { Stretch = stretch };
            RenderLive();
        }

    }
}
