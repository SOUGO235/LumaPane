using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LumaPane
{
    /// <summary>
    /// Compact, edge-docked slide-out wallpaper picker attached beside the
    /// clicked desktop client window. Pure C# WPF (no extra embedded XAML).
    /// </summary>
    internal sealed class DockDrawer : IDisposable
    {
        private const int PageSize = 12;
        private readonly Shell shell;
        private readonly Window window;
        private readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        private readonly Dictionary<string, Button> filterButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> fitButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> regionButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Slider> layerSliders = new Dictionary<string, Slider>();
        private readonly Dictionary<string, TextBlock> layerValues = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, DockPanel> layerRows = new Dictionary<string, DockPanel>();
        private readonly Dictionary<int, Button> overlayPresets = new Dictionary<int, Button>();
        private readonly Dictionary<int, Button> basePresets = new Dictionary<int, Button>();
        private readonly Dictionary<int, Button> resolutionButtons = new Dictionary<int, Button>();
        private readonly Dictionary<string, BitmapSource> thumbCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim thumbWorkers = new SemaphoreSlim(3);
        private readonly DispatcherTimer searchDelay = new DispatcherTimer();
        private readonly DispatcherTimer noticeTimer = new DispatcherTimer();
        private readonly List<Wallpaper> results = new List<Wallpaper>();
        private readonly List<DrawerCard> cards = new List<DrawerCard>();

        private Border outerCard, appIconHost, emptyBox, searchBorder, footerBorder, fitWrap;
        private DropShadowEffect cardShadow;
        private TranslateTransform slideTransform;
        private TextBlock appTitle, statusText, searchGlyph, searchPlaceholder, pageInfo, noticeText, emptyText;
        private TextBlock selectedTitle, opacityHeading, opacityValue, baseHeading, baseValue;
        private TextBox searchBox;
        private Button refreshBtn, clearSearchBtn, muteBtn, themeBtn, pinBtn, fullBtn, closeBtn, prevBtn, nextBtn, applyBtn, pauseBtn, clearBtn, moreLayersBtn;
        private ScrollViewer gridScroll;
        private UniformGrid cardGrid;
        private StackPanel overlayPanel, basePanel, regionTabRow, layerPanel, extraLayersPanel;
        private Slider opacitySlider, baseSlider, volumeSlider;
        private TextBlock volumeHeading, volumeValue, volumeScope, audioStatus, resolutionHeading;
        private Border playbackPanel;
        private ScrollViewer settingsScroll;
        private bool syncingPlayback, draggingVolume;
        private bool? shownBalance, shownQualityDark;
        private int shownResolution;
        private string shownQualityStatus;
        private CheckBox lightBoostBox, darkBaseBox, stillBox;
        private readonly List<TextBlock> layerLabels = new List<TextBlock>();
        private bool isDark = true;
        private bool? sliderTheme;

        private TargetWindow target;
        private string app = "codex";
        private string filter = "all";
        private string baseArea = "panelOpacity";
        private int page, generation;
        private Wallpaper choice;
        private bool pinned, extraLayersOpen, suppress, disposed, hiding, userToggledStill;
        private long lastClosedTick;

        internal TargetWindow CurrentTarget { get { return target; } }
        internal bool IsOpen { get { return !disposed && window.IsVisible; } }
        internal long LastClosedTick { get { return lastClosedTick; } }

        internal DockDrawer(Shell owner)
        {
            shell = owner;
            window = new Window {
                Title = "LumaPane",
                Width = 392,
                Height = 640,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = Brushes.Transparent,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                FontSize = 12.5,
                FontFamily = new FontFamily(new Uri("pack://application:,,,/"),
                    "./assets/fonts/#Google Sans, Noto Sans SC, Microsoft YaHei UI, Segoe UI"),
                Content = BuildUi()
            };
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
            window.Deactivated += OnDeactivated;
            window.PreviewKeyDown += OnKeyDown;
            window.Closing += (s, e) =>
            {
                if (disposed) return;
                e.Cancel = true;
                Close(false);
            };
            searchDelay.Interval = TimeSpan.FromMilliseconds(150);
            searchDelay.Tick += (s, e) => { searchDelay.Stop(); ApplyFilter(false); };
            noticeTimer.Interval = TimeSpan.FromMilliseconds(3200);
            noticeTimer.Tick += (s, e) => { noticeTimer.Stop(); noticeText.Visibility = Visibility.Collapsed; };
        }

        internal static bool ResolveStill(bool itemCanPlay, bool isSameAsActive, bool profileStill,
                                          bool toggled, bool currentChecked)
        {
            if (!itemCanPlay) return true;
            if (toggled) return currentChecked;
            return isSameAsActive ? profileStill : false;
        }

        internal static bool ResolveThemeIsDark(string mode, bool systemLight)
        {
            if (String.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase)) return true;
            if (String.Equals(mode, "light", StringComparison.OrdinalIgnoreCase)) return false;
            return !systemLight;
        }

        internal static bool IsSystemLightTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("AppsUseLightTheme");
                    return val is int && (int)val == 1;
                }
            }
            catch (Exception) { return false; }
        }

        internal static Rect ComputeBounds(Rect targetFrameDip, Rect workAreaDip, double desiredWidthDip)
        {
            double maxW = Math.Max(300.0, Math.Min(targetFrameDip.Width - 24.0, workAreaDip.Width - 16.0));
            double width = Math.Min(desiredWidthDip, maxW);
            const double topInset = 44.0;
            const double bottomInset = 12.0;
            const double rightInset = 10.0;
            double maxH = Math.Min(targetFrameDip.Height - topInset - bottomInset, workAreaDip.Height - 24.0);
            double height = Math.Max(360.0, Math.Min(720.0, maxH));
            double left = targetFrameDip.Right - width - rightInset;
            double top = targetFrameDip.Top + topInset;
            if (left + width > workAreaDip.Right - 8.0) left = workAreaDip.Right - width - 8.0;
            if (left < workAreaDip.Left + 8.0) left = workAreaDip.Left + 8.0;
            if (top + height > workAreaDip.Bottom - 8.0) top = workAreaDip.Bottom - height - 8.0;
            if (top < workAreaDip.Top + 8.0) top = workAreaDip.Top + 8.0;
            return new Rect(Math.Round(left), Math.Round(top), Math.Round(width), Math.Round(height));
        }

        private Brush Paint(string hex)
        {
            Brush b;
            if (!brushes.TryGetValue(hex, out b))
            {
                b = (Brush)new BrushConverter().ConvertFromString(hex);
                b.Freeze();
                brushes.Add(hex, b);
            }
            return b;
        }

        private Button MakeFlatButton(object content, string tooltip, double fontSize, Thickness padding)
        {
            var btn = new Button {
                Content = content,
                ToolTip = tooltip,
                FontSize = fontSize,
                Padding = padding,
                Cursor = Cursors.Hand,
                Foreground = Paint("#4A5160"),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                FocusVisualStyle = null
            };
            btn.Template = BuildButtonTemplate(7);
            return btn;
        }

        private Button MakeIconButton(string glyph, string tooltip, string ariaName)
        {
            var btn = MakeFlatButton(glyph, tooltip, 13, new Thickness(0));
            btn.Width = 28;
            btn.Height = 28;
            btn.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            AutomationProperties.SetName(btn, ariaName);
            return btn;
        }

        private ControlTemplate BuildButtonTemplate(double radius)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Plate";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));

            var grid = new FrameworkElementFactory(typeof(Grid));
            var over = new FrameworkElementFactory(typeof(Border));
            over.Name = "Over";
            over.SetValue(Border.CornerRadiusProperty, new CornerRadius(Math.Max(2, radius - 1)));
            over.SetValue(Border.BackgroundProperty, Paint("#526189"));
            over.SetValue(Border.OpacityProperty, 0.0);
            grid.AppendChild(over);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Button.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            grid.AppendChild(presenter);
            border.AppendChild(grid);
            template.VisualTree = border;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.08, "Over"));
            var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(UIElement.OpacityProperty, 0.15, "Over"));
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42, "Plate"));
            var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, Paint("#648BFA"), "Plate"));
            template.Triggers.Add(hover);
            template.Triggers.Add(press);
            template.Triggers.Add(disabled);
            template.Triggers.Add(focused);
            return template;
        }

        private UIElement BuildUi()
        {
            slideTransform = new TranslateTransform(0, 0);
            cardShadow = new DropShadowEffect {
                Color = Color.FromRgb(10, 14, 24),
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = 0.42
            };
            outerCard = new Border {
                Margin = new Thickness(8),
                CornerRadius = new CornerRadius(14),
                Background = Paint("#EA131722"),
                BorderBrush = Paint("#367896FF"),
                BorderThickness = new Thickness(1),
                RenderTransform = slideTransform,
                Effect = cardShadow
            };
            var outer = outerCard;

            var root = new Grid { Margin = new Thickness(13, 12, 13, 11) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Row 0: Header
            var header = new DockPanel { Margin = new Thickness(1, 0, 0, 9) };
            var headBtns = new StackPanel { Orientation = Orientation.Horizontal };
            muteBtn = MakeIconButton("\uE767", "Wallpaper Engine 静音（含桌面）", "壁纸静音");
            muteBtn.Click += (s, e) =>
            {
                settingsScroll.ScrollToTop();
                shell.SetMuted(!shell.AudioMuted);
                RefreshPlayback();
            };
            themeBtn = MakeIconButton("\uE793", "外观：跟随系统", "切换面板外观");
            themeBtn.Margin = new Thickness(2, 0, 0, 0);
            themeBtn.Click += (s, e) =>
            {
                string cur = shell.Settings.DrawerTheme;
                string next = cur == "auto" ? "dark" : cur == "dark" ? "light" : "auto";
                shell.SetDrawerTheme(next);
                ApplyTheme();
            };
            pinBtn = MakeIconButton("\uE718", "固定面板（失焦不自动收起）", "固定面板");
            pinBtn.Margin = new Thickness(2, 0, 0, 0);
            pinBtn.Click += (s, e) => { pinned = !pinned; StylePin(); };
            fullBtn = MakeIconButton("\uE713", "打开完整窗口与插件设置", "打开完整窗口");
            fullBtn.Margin = new Thickness(2, 0, 0, 0);
            fullBtn.Click += (s, e) =>
            {
                string currentApp = app;
                Close(false);
                shell.OpenFullWindowFor(currentApp);
            };
            closeBtn = MakeIconButton("\uE8BB", "关闭面板 (Esc)", "关闭面板");
            closeBtn.Margin = new Thickness(2, 0, 0, 0);
            closeBtn.Click += (s, e) => Close(true);
            headBtns.Children.Add(muteBtn);
            headBtns.Children.Add(themeBtn);
            headBtns.Children.Add(pinBtn);
            headBtns.Children.Add(fullBtn);
            headBtns.Children.Add(closeBtn);
            header.SizeChanged += (s, e) =>
            {
                double width = e.NewSize.Width < 292 ? 24 : 28;
                foreach (Button button in headBtns.Children) button.Width = width;
            };
            DockPanel.SetDock(headBtns, Dock.Right);
            header.Children.Add(headBtns);

            appIconHost = new Border { Width = 26, Height = 26, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(appIconHost, Dock.Left);
            header.Children.Add(appIconHost);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            appTitle = new TextBlock { FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Paint("#191C24"), TextTrimming = TextTrimming.CharacterEllipsis };
            statusText = new TextBlock { FontSize = 11.2, Foreground = Paint("#6B7280"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            titleStack.Children.Add(appTitle);
            titleStack.Children.Add(statusText);
            header.Children.Add(titleStack);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Row 1: Search & Filters
            var searchWrap = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
            var searchRow = new DockPanel();
            refreshBtn = MakeIconButton("\uE72C", "刷新壁纸库 (F5)", "刷新壁纸库");
            refreshBtn.Margin = new Thickness(5, 0, 0, 0);
            refreshBtn.Click += (s, e) => shell.DrawerRescan();
            DockPanel.SetDock(refreshBtn, Dock.Right);
            searchRow.Children.Add(refreshBtn);

            searchBorder = new Border {
                Height = 32, CornerRadius = new CornerRadius(9),
                Background = Brushes.White, BorderBrush = Paint("#DCE0E8"), BorderThickness = new Thickness(1)
            };
            var searchInner = new DockPanel { Margin = new Thickness(9, 0, 4, 0) };
            searchGlyph = new TextBlock {
                Text = "\uE721", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 12.5, Foreground = Paint("#7A8190"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
            };
            DockPanel.SetDock(searchGlyph, Dock.Left);
            searchInner.Children.Add(searchGlyph);
            clearSearchBtn = MakeIconButton("\uE711", "清空搜索", "清空搜索");
            clearSearchBtn.Width = 22;
            clearSearchBtn.Height = 22;
            clearSearchBtn.FontSize = 10.5;
            clearSearchBtn.Visibility = Visibility.Collapsed;
            clearSearchBtn.Click += (s, e) => searchBox.Clear();
            DockPanel.SetDock(clearSearchBtn, Dock.Right);
            searchInner.Children.Add(clearSearchBtn);

            var searchGrid = new Grid();
            searchPlaceholder = new TextBlock {
                Text = "搜索壁纸或工坊 ID", Foreground = Paint("#8B919E"), FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), IsHitTestVisible = false
            };
            searchBox = new TextBox {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Paint("#191C24"),
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12, MaxLength = 160
            };
            searchBox.TextChanged += (s, e) =>
            {
                bool empty = searchBox.Text.Length == 0;
                searchPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                clearSearchBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                searchDelay.Stop();
                searchDelay.Start();
            };
            searchGrid.Children.Add(searchPlaceholder);
            searchGrid.Children.Add(searchBox);
            searchInner.Children.Add(searchGrid);
            searchBorder.Child = searchInner;
            searchRow.Children.Add(searchBorder);
            searchWrap.Children.Add(searchRow);

            var chipRow = new UniformGrid { Columns = 7, Margin = new Thickness(0, 7, 0, 0) };
            string[] ids = { "all", "scene", "video", "web", "preset", "star", "desktop" };
            string[] names = { "全部", "场景", "视频", "网页", "预设", "收藏", "桌面" };
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var chip = MakeFlatButton(names[i], null, 11.5, new Thickness(2, 3, 2, 3));
                chip.Template = BuildButtonTemplate(11);
                chip.Margin = new Thickness(0, 0, 3, 2);
                chip.Click += (s, e) => { filter = id; ApplyFilter(false); };
                filterButtons.Add(id, chip);
                chipRow.Children.Add(chip);
            }
            searchWrap.Children.Add(chipRow);
            Grid.SetRow(searchWrap, 1);
            root.Children.Add(searchWrap);

            // Row 2: Wallpaper Grid
            var gridContainer = new Grid();
            gridScroll = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            cardGrid = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 2, 0) };
            gridScroll.Content = cardGrid;
            gridContainer.Children.Add(gridScroll);

            emptyBox = new Border { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(12) };
            emptyText = new TextBlock { Text = "没有匹配的壁纸", Foreground = Paint("#7C8392"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            emptyBox.Child = emptyText;
            gridContainer.Children.Add(emptyBox);
            Grid.SetRow(gridContainer, 2);
            root.Children.Add(gridContainer);

            // Row 3: Compact pagination
            var pager = new DockPanel { Margin = new Thickness(2, 4, 2, 7) };
            var pageBtns = new StackPanel { Orientation = Orientation.Horizontal };
            prevBtn = MakeIconButton("\uE76B", "上一页", "上一页");
            prevBtn.Width = 24; prevBtn.Height = 22; prevBtn.FontSize = 10.5;
            prevBtn.Click += (s, e) => { if (page > 0) { page--; FillGrid(); } };
            nextBtn = MakeIconButton("\uE76C", "下一页", "下一页");
            nextBtn.Width = 24; nextBtn.Height = 22; nextBtn.FontSize = 10.5;
            nextBtn.Click += (s, e) => { if (page + 1 < TotalPages) { page++; FillGrid(); } };
            pageBtns.Children.Add(prevBtn);
            pageBtns.Children.Add(nextBtn);
            DockPanel.SetDock(pageBtns, Dock.Right);
            pager.Children.Add(pageBtns);
            pageInfo = new TextBlock { FontSize = 11.2, Foreground = Paint("#727988"), VerticalAlignment = VerticalAlignment.Center };
            pager.Children.Add(pageInfo);
            Grid.SetRow(pager, 3);
            root.Children.Add(pager);

            // Row 4: Quick controls & actions
            footerBorder = new Border {
                Background = Brushes.White,
                BorderBrush = Paint("#E4E7EE"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 9, 11, 10)
            };
            var footer = footerBorder;
            var fs = new StackPanel();
            fs.Children.Add(BuildPlaybackPanel());
            selectedTitle = new TextBlock {
                FontWeight = FontWeights.SemiBold, FontSize = 12.5, Foreground = Paint("#1C2029"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6)
            };
            fs.Children.Add(selectedTitle);

            BuildOverlayPanel();
            BuildBasePanel();
            BuildLayerPanel();
            fs.Children.Add(overlayPanel);
            fs.Children.Add(basePanel);
            fs.Children.Add(layerPanel);

            // Fit + Still row
            var modeRow = new DockPanel { Margin = new Thickness(0, 7, 0, 8) };
            stillBox = new CheckBox {
                Content = "静态封面", FontSize = 11.5, Foreground = Paint("#4A5160"),
                VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
                ToolTip = "仅显示静态封面图（无动画、无声音），不启动引擎渲染窗口"
            };
            stillBox.Click += (s, e) =>
            {
                if (suppress) return;
                userToggledStill = true;
                UpdateActionButtons();
                var p = shell.Settings.Profiles[app];
                if (choice != null && choice.CanPlay && p.Enabled &&
                    String.Equals(p.Project, choice.Project, StringComparison.OrdinalIgnoreCase))
                {
                    ApplyCurrent();
                }
            };
            DockPanel.SetDock(stillBox, Dock.Right);
            modeRow.Children.Add(stillBox);

            fitWrap = new Border { Background = Paint("#F1F3F7"), CornerRadius = new CornerRadius(7), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left };
            var fitGrid = new UniformGrid { Columns = 3 };
            string[] fitIds = { "cover", "contain", "stretch" };
            string[] fitNames = { "填充", "适应", "拉伸" };
            for (int i = 0; i < 3; i++)
            {
                string fit = fitIds[i];
                var b = MakeFlatButton(fitNames[i], null, 11.2, new Thickness(8, 3, 8, 3));
                b.Template = BuildButtonTemplate(5);
                b.Click += (s, e) => { shell.DrawerSetFit(app, fit); UpdateModeControls(); };
                fitButtons.Add(fit, b);
                fitGrid.Children.Add(b);
            }
            fitWrap.Child = fitGrid;
            modeRow.Children.Add(fitWrap);
            fs.Children.Add(modeRow);

            // Action row
            var actGrid = new Grid();
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

            applyBtn = MakeFlatButton("应用壁纸", "应用到当前窗口", 12.5, new Thickness(8, 7, 8, 7));
            applyBtn.Background = Paint("#1D1F26");
            applyBtn.Foreground = Brushes.White;
            applyBtn.FontWeight = FontWeights.SemiBold;
            applyBtn.Template = BuildButtonTemplate(8);
            applyBtn.Click += (s, e) => ApplyCurrent();
            Grid.SetColumn(applyBtn, 0);
            actGrid.Children.Add(applyBtn);

            pauseBtn = MakeFlatButton("暂停全部", null, 11.8, new Thickness(4, 7, 4, 7));
            pauseBtn.Background = Paint("#F2F4F8");
            pauseBtn.Foreground = Paint("#3D4452");
            pauseBtn.Template = BuildButtonTemplate(8);
            pauseBtn.Click += (s, e) => { shell.DrawerPauseToggle(); Refresh(); };
            Grid.SetColumn(pauseBtn, 2);
            actGrid.Children.Add(pauseBtn);

            clearBtn = MakeFlatButton("清除背景", null, 11.8, new Thickness(4, 7, 4, 7));
            clearBtn.Background = Paint("#F2F4F8");
            clearBtn.Foreground = Paint("#3D4452");
            clearBtn.Template = BuildButtonTemplate(8);
            clearBtn.Click += (s, e) => { shell.DrawerClear(app); Refresh(); ShowNotice("已清除当前窗口背景。"); };
            Grid.SetColumn(clearBtn, 4);
            actGrid.Children.Add(clearBtn);
            var actions = new StackPanel();
            actions.Children.Add(actGrid);

            noticeText = new TextBlock {
                FontSize = 11.2, Foreground = Paint("#3153C7"), TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34,
                Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed
            };
            actions.Children.Add(noticeText);

            // Constrain only the settings on short windows or when extra layers open.
            // Keep the gallery usable and the three action buttons outside the scroll area.
            settingsScroll = new ScrollViewer {
                Content = fs, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 280
            };
            var footerLayout = new DockPanel();
            DockPanel.SetDock(actions, Dock.Bottom);
            footerLayout.Children.Add(actions);
            footerLayout.Children.Add(settingsScroll);
            footer.Child = footerLayout;
            SizeChangedEventHandler fitSettings = (s, e) =>
            {
                double available = root.ActualHeight - header.DesiredSize.Height - searchWrap.DesiredSize.Height
                    - pager.DesiredSize.Height - actions.DesiredSize.Height - footer.Padding.Top
                    - footer.Padding.Bottom - footer.BorderThickness.Top - footer.BorderThickness.Bottom;
                double gallery = Math.Max(56, Math.Min(140, available * 0.38));
                settingsScroll.MaxHeight = Math.Max(36, Math.Floor(available - gallery));
            };
            root.SizeChanged += fitSettings;
            actions.SizeChanged += fitSettings;
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            outer.Child = root;
            return outer;
        }

        // Restyle the native horizontal Slider parts, keeping the whole original
        // hit area, automation peers and keyboard commands on the platform controls.
        private ControlTemplate SliderPart(bool thumb)
        {
            var hitArea = new FrameworkElementFactory(typeof(Grid));
            hitArea.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            var shape = new FrameworkElementFactory(typeof(Border));
            shape.SetValue(FrameworkElement.HeightProperty, thumb ? 14.0 : 4.0);
            shape.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            shape.SetValue(Border.CornerRadiusProperty, new CornerRadius(thumb ? 7 : 2));
            shape.SetValue(Border.BackgroundProperty, Paint(isDark ? "#96B1FF" : "#3153C7"));
            if (thumb)
            {
                shape.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
                shape.SetValue(Border.BorderBrushProperty, Paint(isDark ? "#DAE4FF" : "#F4F7FF"));
            }
            hitArea.AppendChild(shape);
            return new ControlTemplate(thumb ? typeof(Thumb) : typeof(RepeatButton)) { VisualTree = hitArea };
        }

        private void StyleSliders()
        {
            if (sliderTheme == isDark || SystemParameters.HighContrast) return;
            var cap = SliderPart(true);
            var fill = SliderPart(false);
            foreach (var slider in layerSliders.Values.Concat(new[] { volumeSlider, opacitySlider, baseSlider }))
            {
                slider.ApplyTemplate();
                var track = slider.Template == null ? null : slider.Template.FindName("PART_Track", slider) as Track;
                if (track == null || track.Thumb == null || track.DecreaseRepeatButton == null) continue;
                track.Thumb.Width = 14;
                track.Thumb.Template = cap;
                track.DecreaseRepeatButton.Template = fill;
            }
            sliderTheme = isDark;
        }

        private Border BuildPlaybackPanel()
        {
            var controls = new StackPanel();
            var audio = new DockPanel();
            volumeHeading = new TextBlock {
                Text = "音量", FontWeight = FontWeights.SemiBold, FontSize = 11.8,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(volumeHeading, Dock.Left);
            audio.Children.Add(volumeHeading);
            volumeValue = new TextBlock {
                Name = "DrawerVolumeValue", FontSize = 12, FontWeight = FontWeights.SemiBold,
                Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(volumeValue, Dock.Right);
            audio.Children.Add(volumeValue);
            volumeSlider = new Slider {
                Name = "DrawerVolume", Minimum = 0, Maximum = 100, TickFrequency = 1, SmallChange = 1, LargeChange = 5,
                IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "调到 0% 静音，调高取消静音。方向键微调，Home / End 跳到两端。"
            };
            AutomationProperties.SetName(volumeSlider, "Wallpaper Engine 全局音量，含桌面壁纸");
            AutomationProperties.SetHelpText(volumeSlider, "百分比。调到零静音，调高取消静音。");
            volumeSlider.ValueChanged += (s, e) =>
            {
                if (disposed || syncingPlayback || suppress) return;
                int volume = (int)Math.Round(e.NewValue);
                volumeValue.Text = volume + "%";
                // The shell coalesces rapid changes and keeps the last level.
                shell.SetVolume(volume);
                RefreshPlayback();
            };
            volumeSlider.AddHandler(Thumb.DragStartedEvent,
                new DragStartedEventHandler((s, e) => { draggingVolume = true; }), true);
            volumeSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) =>
            {
                draggingVolume = false;
                RefreshPlayback();
            }), true);
            audio.Children.Add(volumeSlider);
            controls.Children.Add(audio);

            volumeScope = new TextBlock {
                Text = "影响整个 Wallpaper Engine（含桌面）", TextWrapping = TextWrapping.Wrap,
                FontSize = 10.8, Margin = new Thickness(0, 1, 0, 0)
            };
            controls.Children.Add(volumeScope);
            audioStatus = new TextBlock {
                Name = "DrawerAudioStatus", FontSize = 11, TextWrapping = TextWrapping.Wrap, MinHeight = 16
            };
            AutomationProperties.SetLiveSetting(audioStatus, AutomationLiveSetting.Polite);
            controls.Children.Add(audioStatus);

            var resolution = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            resolutionHeading = new TextBlock {
                Name = "DrawerResolutionHeading", MinWidth = 56, FontWeight = FontWeights.SemiBold, FontSize = 11.2,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0)
            };
            DockPanel.SetDock(resolutionHeading, Dock.Left);
            resolution.Children.Add(resolutionHeading);
            var presets = new UniformGrid { Columns = 4 };
            foreach (int width in new[] { 1280, 1920, 2560, 3840 })
            {
                int height = width * 9 / 16;
                string label = width == 3840 ? "4K" : height + "p";
                var button = MakeFlatButton(label, null, 11, new Thickness(0, 3, 0, 3));
                button.Name = "DrawerResolution" + width;
                button.Margin = new Thickness(1, 0, 1, 0);
                button.Template = BuildButtonTemplate(6);
                button.Click += (s, e) =>
                {
                    if (disposed || suppress || syncingPlayback || shell.Settings.Resolution == width) return;
                    shell.SetResolution(width);
                    RefreshPlayback();
                };
                resolutionButtons.Add(width, button);
                presets.Children.Add(button);
            }
            resolution.Children.Add(presets);
            RefreshQuality();
            controls.Children.Add(resolution);
            playbackPanel = new Border {
                Child = controls, BorderThickness = new Thickness(0, 0, 0, 1),
                Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(0, 0, 0, 7)
            };
            return playbackPanel;
        }

        private void BuildOverlayPanel()
        {
            overlayPanel = new StackPanel();
            var head = new DockPanel();
            opacityValue = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = Paint("#3153C7"), FontSize = 12 };
            DockPanel.SetDock(opacityValue, Dock.Right);
            head.Children.Add(opacityValue);
            opacityHeading = new TextBlock { Text = "壁纸不透明度", FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = Paint("#2F3542") };
            head.Children.Add(opacityHeading);
            overlayPanel.Children.Add(head);

            opacitySlider = new Slider { Minimum = 0, Maximum = 85, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 2, 0, 4) };
            opacitySlider.ValueChanged += (s, e) =>
            {
                if (suppress) return;
                int v = (int)Math.Round(e.NewValue);
                shell.DrawerSetOpacity(app, v);
                opacityValue.Text = v + "%";
                HighlightPresets(overlayPresets, v);
            };
            overlayPanel.Children.Add(opacitySlider);

            var presetRow = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 4) };
            int[] values = { 10, 18, 36, 52 };
            string[] labels = { "10%", "18%", "36%", "52%" };
            for (int i = 0; i < values.Length; i++)
            {
                int val = values[i];
                var b = MakeFlatButton(labels[i], null, 11, new Thickness(2, 3, 2, 3));
                b.Margin = new Thickness(1, 0, 1, 0);
                b.BorderThickness = new Thickness(1);
                b.Template = BuildButtonTemplate(6);
                b.Click += (s, e) => opacitySlider.Value = val;
                overlayPresets.Add(val, b);
                presetRow.Children.Add(b);
            }
            overlayPanel.Children.Add(presetRow);

            lightBoostBox = new CheckBox { Content = "浅色增强", FontSize = 11.5, Foreground = Paint("#4A5160"), Cursor = Cursors.Hand };
            lightBoostBox.Click += (s, e) =>
            {
                if (suppress) return;
                shell.DrawerSetLightBoost(app, lightBoostBox.IsChecked == true);
            };
            overlayPanel.Children.Add(lightBoostBox);
        }

        private void BuildBasePanel()
        {
            basePanel = new StackPanel { Visibility = Visibility.Collapsed };
            regionTabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5), Visibility = Visibility.Collapsed };
            string[] rIds = { "panelOpacity", "regionSide", "regionTop", "regionBottom" };
            string[] rNames = { "主区", "侧栏", "顶栏", "输入区" };
            for (int i = 0; i < rIds.Length; i++)
            {
                string id = rIds[i];
                var b = MakeFlatButton(rNames[i], null, 11, new Thickness(7, 2, 7, 2));
                b.Margin = new Thickness(0, 0, 4, 0);
                b.Template = BuildButtonTemplate(6);
                b.Click += (s, e) => { baseArea = id; UpdateModeControls(); };
                regionButtons.Add(id, b);
                regionTabRow.Children.Add(b);
            }
            basePanel.Children.Add(regionTabRow);

            var head = new DockPanel();
            baseValue = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = Paint("#3153C7"), FontSize = 12 };
            DockPanel.SetDock(baseValue, Dock.Right);
            head.Children.Add(baseValue);
            baseHeading = new TextBlock { Text = "界面底色不透明度", FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = Paint("#2F3542") };
            head.Children.Add(baseHeading);
            basePanel.Children.Add(head);

            baseSlider = new Slider { Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 2, 0, 4) };
            baseSlider.ValueChanged += (s, e) =>
            {
                if (suppress) return;
                int v = (int)Math.Round(e.NewValue);
                var p = shell.Settings.Profiles[app];
                int main = baseArea == "panelOpacity" ? v : p.PanelOpacity;
                int side = baseArea == "regionSide" ? v : p.RegionSide;
                int top = baseArea == "regionTop" ? v : p.RegionTop;
                int bottom = baseArea == "regionBottom" ? v : p.RegionBottom;
                shell.DrawerSetBase(app, main, p.DarkBase, side, top, bottom);
                baseValue.Text = v + "%";
                HighlightPresets(basePresets, v);
            };
            basePanel.Children.Add(baseSlider);

            var presetRow = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 4) };
            int[] values = { 0, 20, 45, 100 };
            for (int i = 0; i < values.Length; i++)
            {
                int val = values[i];
                var b = MakeFlatButton(val + "%", null, 11, new Thickness(2, 3, 2, 3));
                b.Margin = new Thickness(1, 0, 1, 0);
                b.BorderThickness = new Thickness(1);
                b.Template = BuildButtonTemplate(6);
                b.Click += (s, e) => baseSlider.Value = val;
                basePresets.Add(val, b);
                presetRow.Children.Add(b);
            }
            basePanel.Children.Add(presetRow);

            darkBaseBox = new CheckBox { Content = "深色界面", FontSize = 11.5, Foreground = Paint("#4A5160"), Cursor = Cursors.Hand };
            darkBaseBox.Click += (s, e) =>
            {
                if (suppress) return;
                var p = shell.Settings.Profiles[app];
                shell.DrawerSetBase(app, p.PanelOpacity, darkBaseBox.IsChecked == true, p.RegionSide, p.RegionTop, p.RegionBottom);
            };
            basePanel.Children.Add(darkBaseBox);
        }

        private void BuildLayerPanel()
        {
            layerPanel = new StackPanel { Visibility = Visibility.Collapsed };
            AddLayerSlider(layerPanel, "shade", "壁纸遮罩", 100, (p, v) => p.Shade = v);
            AddLayerSlider(layerPanel, "area", "会话区底色", 100, (p, v) => p.Area = v);

            moreLayersBtn = MakeFlatButton("展开更多分层调节", null, 11, new Thickness(2, 2, 2, 2));
            moreLayersBtn.HorizontalAlignment = HorizontalAlignment.Left;
            moreLayersBtn.Foreground = Paint("#3153C7");
            moreLayersBtn.Click += (s, e) =>
            {
                extraLayersOpen = !extraLayersOpen;
                extraLayersPanel.Visibility = extraLayersOpen ? Visibility.Visible : Visibility.Collapsed;
                moreLayersBtn.Content = extraLayersOpen ? "收起更多分层调节" : "展开更多分层调节";
            };
            layerPanel.Children.Add(moreLayersBtn);

            extraLayersPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 3, 0, 0) };
            AddLayerSlider(extraLayersPanel, "sidebar", "侧栏底色", 100, (p, v) => p.Sidebar = v);
            AddLayerSlider(extraLayersPanel, "topbar", "顶部栏底色", 100, (p, v) => p.Topbar = v);
            AddLayerSlider(extraLayersPanel, "composer", "输入框底色", 100, (p, v) => p.Composer = v);
            AddLayerSlider(extraLayersPanel, "bubble", "用户气泡底色", 100, (p, v) => p.Bubble = v);
            AddLayerSlider(extraLayersPanel, "tools", "工具面板底色", 100, (p, v) => p.ToolsOpacity = v);
            AddLayerSlider(extraLayersPanel, "blur", "壁纸柔化", 16, (p, v) => p.Blur = v);
            layerPanel.Children.Add(extraLayersPanel);
        }

        private void AddLayerSlider(StackPanel host, string key, string label, int max, Action<Profile, int> assign)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
            var valText = new TextBlock { FontSize = 11.2, Foreground = Paint("#3153C7"), FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(valText, Dock.Right);
            row.Children.Add(valText);
            var labelBlock = new TextBlock { Text = label, FontSize = 11.2, Foreground = Paint("#373E4C") };
            layerLabels.Add(labelBlock);
            row.Children.Add(labelBlock);
            var slider = new Slider { Minimum = 0, Maximum = max, SmallChange = 1, LargeChange = max == 16 ? 2 : 5, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 0, 0, 2) };
            slider.ValueChanged += (s, e) =>
            {
                if (suppress) return;
                int v = (int)Math.Round(e.NewValue);
                var p = shell.Settings.Profiles[app];
                bool wasHidden = p.Hidden;
                shell.DrawerSetPageLook(app, prof => assign(prof, v), wasHidden);
                valText.Text = v + (key == "blur" ? " px" : "%");
            };
            layerRows[key] = row;
            layerValues[key] = valText;
            layerSliders[key] = slider;
            host.Children.Add(row);
            host.Children.Add(slider);
        }

        private void HighlightPresets(Dictionary<int, Button> map, int activeVal)
        {
            foreach (var pair in map)
            {
                bool on = pair.Key == activeVal;
                pair.Value.Background = Paint(on ? (isDark ? "#333B63F6" : "#EDF1FF") : (isDark ? "#1C2233" : "#F6F7FA"));
                pair.Value.BorderBrush = Paint(on ? (isDark ? "#6C8FFF" : "#97AEFF") : (isDark ? "#2E364C" : "#E1E5ED"));
                pair.Value.Foreground = Paint(on ? (isDark ? "#A9C1FF" : "#274BBF") : (isDark ? "#AEB7CB" : "#4D5362"));
                pair.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        internal void RefreshPlayback()
        {
            if (disposed || syncingPlayback || volumeSlider == null) return;
            syncingPlayback = true;
            try
            {
                // An asynchronous mixer reply or a theme refresh must not move the
                // thumb under the pointer, or turn a passive update into a write.
                if (!draggingVolume && !volumeSlider.IsMouseCaptureWithin && !volumeSlider.IsStylusCaptureWithin &&
                    !volumeSlider.AreAnyTouchesCapturedWithin)
                {
                    int volume = shell.AudioVolume;
                    if (volumeSlider.Value != volume) volumeSlider.Value = volume;
                    volumeValue.Text = volume + "%";
                }
                string status = shell.AudioStatus;
                audioStatus.Text = String.IsNullOrWhiteSpace(status)
                    ? "调到 0% 静音，调高取消静音" : status;
                StyleMuteButton();
                RefreshQuality();
            }
            finally { syncingPlayback = false; }
        }

        // Audio and status refreshes share this path. Leave the quality row alone
        // until its text, selected ceiling, or palette actually changes.
        private void RefreshQuality()
        {
            bool balanced = shell.Settings.AutoBalance;
            string status = shell.QualityStatus;
            if (shownBalance != balanced || shownQualityStatus != status)
            {
                shownBalance = balanced;
                shownQualityStatus = status;
                resolutionHeading.Text = balanced ? "画质上限" : "全局分辨率";
                string note = balanced ? "自动平衡会按负载调整画质，可在完整窗口关闭。" : "所有客户端使用所选分辨率。";
                string tip = String.IsNullOrWhiteSpace(status) ? note : status + Environment.NewLine + note;
                resolutionHeading.ToolTip = tip;
                foreach (var item in resolutionButtons)
                {
                    string label = (balanced ? "全部客户端动态壁纸的画质上限 " : "全部客户端动态壁纸的渲染分辨率 ")
                        + item.Key + " × " + (item.Key * 9 / 16);
                    item.Value.ToolTip = label + Environment.NewLine + tip;
                    AutomationProperties.SetName(item.Value, label);
                    AutomationProperties.SetHelpText(item.Value, tip);
                }
            }
            if (shownResolution == shell.Settings.Resolution && shownQualityDark == isDark) return;
            shownResolution = shell.Settings.Resolution;
            shownQualityDark = isDark;
            HighlightPresets(resolutionButtons, shownResolution);
            foreach (var item in resolutionButtons)
                AutomationProperties.SetItemStatus(item.Value, item.Key == shownResolution ? "已选" : "");
        }

        private void StyleMuteButton()
        {
            bool muted = shell.AudioMuted;
            string iconColor = isDark ? "#B7C0D6" : "#4A5160";
            muteBtn.Content = muted ? "\uE74F" : "\uE767";
            string action = muted ? "取消 Wallpaper Engine 静音（含桌面）" : "静音 Wallpaper Engine（含桌面）";
            muteBtn.ToolTip = action;
            AutomationProperties.SetName(muteBtn, action);
            muteBtn.Background = Paint(muted ? (isDark ? "#36F59E0B" : "#FFF3CD") : "#00FFFFFF");
            muteBtn.Foreground = Paint(muted ? (isDark ? "#FCD34D" : "#A16207") : iconColor);
            muteBtn.BorderBrush = Paint(muted ? (isDark ? "#88F59E0B" : "#F5D076") : "#00FFFFFF");
        }

        private void StyleHeaderIcons()
        {
            string iconColor = isDark ? "#B7C0D6" : "#4A5160";
            string mode = shell.Settings.DrawerTheme;
            themeBtn.Content = mode == "dark" ? "\uE708" : mode == "light" ? "\uE706" : "\uE793";
            themeBtn.ToolTip = "外观：" + (mode == "dark" ? "深色毛玻璃" : mode == "light" ? "浅色" : "跟随系统");
            themeBtn.Foreground = Paint(iconColor);
            refreshBtn.Foreground = Paint(iconColor);
            clearSearchBtn.Foreground = Paint(iconColor);
            fullBtn.Foreground = Paint(iconColor);
            closeBtn.Foreground = Paint(iconColor);
            prevBtn.Foreground = Paint(iconColor);
            nextBtn.Foreground = Paint(iconColor);
        }

        private void StylePin()
        {
            pinBtn.Background = Paint(pinned ? (isDark ? "#383B63F6" : "#EDF1FF") : "#00FFFFFF");
            pinBtn.Foreground = Paint(pinned ? (isDark ? "#9EB8FF" : "#3153C7") : (isDark ? "#B7C0D6" : "#4A5160"));
            pinBtn.BorderBrush = Paint(pinned ? (isDark ? "#6C8FFF" : "#B5C5FF") : "#00FFFFFF");
        }

        internal void ApplyTheme()
        {
            if (disposed || outerCard == null) return;
            isDark = ResolveThemeIsDark(shell.Settings.DrawerTheme, IsSystemLightTheme());
            outerCard.Background = Paint(isDark ? "#EA131722" : "#F5FAFBFD");
            outerCard.BorderBrush = Paint(isDark ? "#3C7896FF" : "#D6DBE5");
            cardShadow.Opacity = isDark ? 0.44 : 0.22;
            cardShadow.BlurRadius = isDark ? 22 : 18;

            string ink = isDark ? "#F2F5FC" : "#191C24";
            string sub = isDark ? "#9AA4BA" : "#6B7280";
            string accent = isDark ? "#8AA8FF" : "#3153C7";
            string surface = isDark ? "#D41B2130" : "#FFFFFF";
            string rim = isDark ? "#2D364D" : "#DCE0E8";

            appTitle.Foreground = Paint(ink);
            statusText.Foreground = Paint(sub);
            searchBorder.Background = Paint(surface);
            searchBorder.BorderBrush = Paint(rim);
            searchGlyph.Foreground = Paint(sub);
            searchPlaceholder.Foreground = Paint(isDark ? "#76819A" : "#8B919E");
            searchBox.Foreground = Paint(ink);
            searchBox.CaretBrush = Paint(accent);
            emptyText.Foreground = Paint(sub);
            pageInfo.Foreground = Paint(sub);

            footerBorder.Background = Paint(isDark ? "#D81A202E" : "#FFFFFF");
            footerBorder.BorderBrush = Paint(isDark ? "#2D364D" : "#E4E7EE");
            selectedTitle.Foreground = Paint(ink);
            playbackPanel.BorderBrush = Paint(rim);
            volumeHeading.Foreground = resolutionHeading.Foreground = Paint(ink);
            volumeScope.Foreground = Paint(isDark ? "#B7C0D6" : "#545D70");
            volumeValue.Foreground = audioStatus.Foreground = Paint(accent);
            opacityHeading.Foreground = Paint(ink);
            opacityValue.Foreground = Paint(accent);
            baseHeading.Foreground = Paint(ink);
            baseValue.Foreground = Paint(accent);
            moreLayersBtn.Foreground = Paint(accent);
            foreach (var lbl in layerLabels) lbl.Foreground = Paint(isDark ? "#C6CEE0" : "#373E4C");
            foreach (var tv in layerValues.Values) tv.Foreground = Paint(accent);

            lightBoostBox.Foreground = Paint(isDark ? "#C6CEE0" : "#4A5160");
            darkBaseBox.Foreground = Paint(isDark ? "#C6CEE0" : "#4A5160");
            stillBox.Foreground = Paint(isDark ? "#C6CEE0" : "#4A5160");
            fitWrap.Background = Paint(isDark ? "#222A3C" : "#F1F3F7");

            applyBtn.Background = Paint(isDark ? "#3B63F6" : "#1D1F26");
            applyBtn.Foreground = Brushes.White;
            pauseBtn.Background = Paint(isDark ? "#242B3D" : "#F2F4F8");
            pauseBtn.Foreground = Paint(isDark ? "#D7DEEF" : "#3D4452");
            clearBtn.Background = Paint(isDark ? "#242B3D" : "#F2F4F8");
            clearBtn.Foreground = Paint(isDark ? "#D7DEEF" : "#3D4452");
            noticeText.Foreground = Paint(accent);

            StyleHeaderIcons();
            StyleSliders();
            RefreshPlayback();
            StylePin();
            if (window.IsVisible)
            {
                UpdateCardMarkers();
                UpdateModeControls();
                foreach (var pair in filterButtons)
                {
                    bool on = pair.Key == filter;
                    pair.Value.Background = Paint(on ? (isDark ? "#3B63F6" : "#1D1F26") : (isDark ? "#202637" : "#F2F4F8"));
                    pair.Value.Foreground = Paint(on ? "#FFFFFF" : (isDark ? "#BCC5D9" : "#4E5564"));
                }
            }
        }

        internal void Open(TargetWindow tgt)
        {
            if (disposed || tgt == null) return;
            bool switched = app != tgt.App;
            target = tgt;
            app = tgt.App;
            userToggledStill = false;
            if (switched)
            {
                choice = null;
                baseArea = "panelOpacity";
                extraLayersOpen = false;
                if (extraLayersPanel != null) extraLayersPanel.Visibility = Visibility.Collapsed;
                if (moreLayersBtn != null) moreLayersBtn.Content = "展开更多分层调节";
            }
            UpdateBounds();
            if (!window.IsVisible || switched) settingsScroll.ScrollToTop();
            ApplyTheme();
            Refresh();
            if (!window.IsVisible)
            {
                outerCard.Opacity = 0.0;
                slideTransform.X = 20.0;
                window.Show();
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var dur = TimeSpan.FromMilliseconds(150);
                slideTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(20.0, 0.0, dur) { EasingFunction = ease });
                outerCard.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
            }
            window.Activate();
            searchBox.Focus();
        }

        internal void UpdateBounds()
        {
            if (disposed || target == null) return;
            if (!Targets.Alive(target) || Overlay.HiddenReason(target.Handle, false).Length != 0)
            {
                if (window.IsVisible) Close(false);
                return;
            }
            System.Drawing.Rectangle framePx = DockButton.TargetFrame(target.Handle);
            if (framePx.Width <= 0 || framePx.Height <= 0) return;
            double scale = 96.0 / Math.Max(96, DockButton.WindowDpi(target.Handle));
            var frameDip = new Rect(framePx.Left * scale, framePx.Top * scale,
                                    framePx.Width * scale, framePx.Height * scale);
            var work = SystemParameters.WorkArea;
            Rect next = ComputeBounds(frameDip, work, 392.0);
            if (Math.Abs(window.Left - next.Left) > 0.5) window.Left = next.Left;
            if (Math.Abs(window.Top - next.Top) > 0.5) window.Top = next.Top;
            if (Math.Abs(window.Width - next.Width) > 0.5) window.Width = next.Width;
            if (Math.Abs(window.Height - next.Height) > 0.5) window.Height = next.Height;
        }

        internal void Close(bool restoreFocus)
        {
            if (disposed || hiding || !window.IsVisible) return;
            hiding = true;
            try
            {
                window.Hide();
                lastClosedTick = Environment.TickCount;
                if (restoreFocus && target != null && Targets.Alive(target))
                    SetForegroundWindow(target.Handle);
            }
            finally { hiding = false; }
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            if (disposed || hiding || pinned || !window.IsVisible) return;
            Close(false);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close(true);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                shell.DrawerRescan();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                searchBox.Focus();
                searchBox.SelectAll();
                e.Handled = true;
            }
        }

        internal void RefreshStatus()
        {
            if (disposed || !window.IsVisible) return;
            statusText.Text = shell.AppStatus(app);
            var p = shell.Settings.Profiles[app];
            pauseBtn.Content = shell.Settings.Paused ? "恢复全部" : "暂停全部";
            clearBtn.IsEnabled = p.Enabled;
            StyleHeaderIcons();
            RefreshPlayback();
            UpdateCardMarkers();
        }

        internal void Refresh()
        {
            if (disposed) return;
            var icon = AppIcons.Get(app, 64);
            appIconHost.Child = icon != null
                ? (UIElement)new Image { Source = icon, Width = 24, Height = 24, Stretch = Stretch.Uniform }
                : new Border {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = Paint("#232631"),
                    Child = new TextBlock { Text = shell.AppLabel(app).Substring(0, 1), Foreground = Brushes.White,
                        FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
            appTitle.Text = shell.AppLabel(app);
            statusText.Text = shell.AppStatus(app);
            RefreshPlayback();
            StylePin();
            ApplyFilter(true);
            UpdateModeControls();
        }

        private int TotalPages { get { return Math.Max(1, (results.Count + PageSize - 1) / PageSize); } }

        private void ApplyFilter(bool preserveChoice)
        {
            var lib = shell.CatalogSnapshot;
            var p = shell.Settings.Profiles[app];
            var desktopSet = shell.DesktopProjects;
            foreach (var pair in filterButtons)
            {
                bool on = pair.Key == filter;
                pair.Value.Background = Paint(on ? (isDark ? "#3B63F6" : "#1D1F26") : (isDark ? "#202637" : "#F2F4F8"));
                pair.Value.Foreground = Paint(on ? "#FFFFFF" : (isDark ? "#BCC5D9" : "#4E5564"));
                pair.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
            string[] terms = searchBox.Text.Split(new[] { ' ', '\t', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            results.Clear();
            foreach (var item in lib.Items
                .OrderByDescending(i => p.Enabled && String.Equals(p.Project, i.Project, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(i => desktopSet.Contains(i.Project))
                .ThenByDescending(i => shell.IsFavorite(i)))
            {
                if (filter == "star" && !shell.IsFavorite(item)) continue;
                if (filter == "desktop" && !desktopSet.Contains(item.Project)) continue;
                if (filter != "all" && filter != "star" && filter != "desktop" && item.Kind != filter) continue;
                string hay = item.Title + " " + item.Id + " " + item.Kind + " " + item.Source;
                if (terms.All(t => hay.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)) results.Add(item);
            }
            if (preserveChoice && choice != null)
            {
                choice = results.FirstOrDefault(i => String.Equals(i.Project, choice.Project, StringComparison.OrdinalIgnoreCase));
            }
            if (choice == null && p.Enabled)
            {
                choice = lib.Items.FirstOrDefault(i => String.Equals(i.Project, p.Project, StringComparison.OrdinalIgnoreCase));
            }
            if (choice == null && results.Count > 0) choice = results[0];
            page = Math.Min(page, TotalPages - 1);
            FillGrid();
        }

        private void FillGrid()
        {
            generation++;
            cards.Clear();
            cardGrid.Children.Clear();
            gridScroll.ScrollToTop();
            int start = page * PageSize;
            bool empty = results.Count == 0;
            emptyBox.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty)
            {
                emptyText.Text = shell.CatalogSnapshot.Items.Count == 0
                    ? "尚未找到本机壁纸，请确认 Wallpaper Engine 已安装。"
                    : "没有匹配的壁纸，试试其他关键词或分类。";
            }
            foreach (var item in results.Skip(start).Take(PageSize))
            {
                var card = BuildCard(item);
                cards.Add(card);
                cardGrid.Children.Add(card.Root);
                int batch = generation;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!disposed && batch == generation) LoadThumb(card, batch);
                }));
            }
            pageInfo.Text = empty ? "0 张壁纸" : (page + 1) + " / " + TotalPages + " · 共 " + results.Count + " 张";
            prevBtn.IsEnabled = page > 0;
            nextBtn.IsEnabled = page + 1 < TotalPages;
            UpdateCardMarkers();
            UpdateActionButtons();
        }

        private sealed class DrawerCard
        {
            internal Wallpaper Item;
            internal Border Root, Art, Frame;
            internal TextBlock Title, Badge;
            internal Button Star;
        }

        private DrawerCard BuildCard(Wallpaper item)
        {
            var card = new DrawerCard { Item = item };
            card.Frame = new Border {
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(2),
                Margin = new Thickness(2, 2, 3, 4),
                Cursor = Cursors.Hand,
                Background = Brushes.White
            };
            card.Root = card.Frame;

            var stack = new StackPanel();
            var media = new Grid();
            card.Art = new Border {
                Height = 86,
                CornerRadius = new CornerRadius(7),
                Background = Paint("#E7EAF0"),
                Child = new TextBlock {
                    Text = "\uEB9F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    Foreground = Paint("#9CA3B2"), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            media.Children.Add(card.Art);

            card.Star = MakeFlatButton("\uEB51", "收藏", 11.5, new Thickness(0));
            card.Star.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            card.Star.Width = 22;
            card.Star.Height = 22;
            card.Star.Background = Paint("#8A0E121A");
            card.Star.Foreground = Brushes.White;
            card.Star.HorizontalAlignment = HorizontalAlignment.Right;
            card.Star.VerticalAlignment = VerticalAlignment.Top;
            card.Star.Margin = new Thickness(0, 4, 4, 0);
            card.Star.Template = BuildButtonTemplate(11);
            card.Star.Click += (s, e) =>
            {
                shell.ToggleFavoriteForDrawer(item);
                if (filter == "star") ApplyFilter(false);
                else UpdateCardMarkers();
                e.Handled = true;
            };
            media.Children.Add(card.Star);
            stack.Children.Add(media);

            card.Title = new TextBlock {
                Text = item.Title, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Paint("#1F2430"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(3, 4, 3, 0)
            };
            card.Badge = new TextBlock {
                FontSize = 10.2, Foreground = Paint("#6B7280"), Margin = new Thickness(3, 1, 3, 2)
            };
            stack.Children.Add(card.Title);
            stack.Children.Add(card.Badge);
            card.Frame.Child = stack;
            card.Frame.MouseLeftButtonDown += (s, e) =>
            {
                var p = shell.Settings.Profiles[app];
                bool sameAsActive = p.Enabled && String.Equals(p.Project, item.Project, StringComparison.OrdinalIgnoreCase);
                choice = item;
                bool prior = suppress;
                suppress = true;
                try { stillBox.IsChecked = ResolveStill(item.CanPlay, sameAsActive, p.Still, userToggledStill, stillBox.IsChecked == true); }
                finally { suppress = prior; }
                UpdateCardMarkers();
                UpdateActionButtons();
                if (e.ClickCount == 2) ApplyCurrent();
            };
            return card;
        }

        private async void LoadThumb(DrawerCard card, int batch)
        {
            if (String.IsNullOrWhiteSpace(card.Item.Preview)) return;
            BitmapSource img;
            if (!thumbCache.TryGetValue(card.Item.Preview, out img))
            {
                await thumbWorkers.WaitAsync();
                try
                {
                    if (disposed || batch != generation) return;
                    img = await Task.Run(() => Pictures.Read(card.Item.Preview, 320));
                    if (disposed || batch != generation) return;
                    if (thumbCache.Count >= 64) thumbCache.Remove(thumbCache.Keys.First());
                    thumbCache[card.Item.Preview] = img;
                }
                finally { thumbWorkers.Release(); }
            }
            if (img == null) return;
            card.Art.Child = null;
            card.Art.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        }

        private void UpdateCardMarkers()
        {
            var p = shell.Settings.Profiles[app];
            var desktopSet = shell.DesktopProjects;
            foreach (var c in cards)
            {
                bool sel = choice == c.Item;
                bool fav = shell.IsFavorite(c.Item);
                bool applied = p.Enabled && String.Equals(p.Project, c.Item.Project, StringComparison.OrdinalIgnoreCase);
                c.Frame.BorderBrush = Paint(sel ? (isDark ? "#6C8FFF" : "#345AD9") : (isDark ? "#2A3248" : "#E5E8F0"));
                c.Frame.Background = Paint(sel ? (isDark ? "#303B63F6" : "#F3F6FF") : (isDark ? "#D41A202E" : "#FFFFFF"));
                c.Title.Foreground = Paint(isDark ? "#EEF2FB" : "#1F2430");
                c.Star.Content = fav ? "\uEB52" : "\uEB51";
                c.Star.Foreground = Paint(fav ? "#FBA9BC" : "#F3F6FA");
                c.Badge.Text = (applied ? "已应用 · " : desktopSet.Contains(c.Item.Project) ? "桌面 · " : "") + KindLabel(c.Item.Kind);
                c.Badge.Foreground = Paint(applied ? (isDark ? "#8AA8FF" : "#3153C7") : (isDark ? "#96A0B8" : "#6B7280"));
            }
        }

        private static string KindLabel(string kind)
        {
            if (kind == "scene") return "场景";
            if (kind == "video") return "视频";
            if (kind == "web") return "网页";
            if (kind == "preset") return "预设";
            if (kind == "application") return "应用程序";
            return "其他";
        }

        private void UpdateModeControls()
        {
            bool prior = suppress;
            suppress = true;
            try
            {
                var p = shell.Settings.Profiles[app];
                bool pageMode = p.PageLayer;
                bool baseMode = !pageMode && p.UseBase;
                overlayPanel.Visibility = !pageMode && !baseMode ? Visibility.Visible : Visibility.Collapsed;
                basePanel.Visibility = baseMode ? Visibility.Visible : Visibility.Collapsed;
                layerPanel.Visibility = pageMode ? Visibility.Visible : Visibility.Collapsed;

                if (pageMode)
                {
                    SetLayerUi("shade", p.Shade, true, false);
                    SetLayerUi("area", p.Area, true, false);
                    SetLayerUi("sidebar", p.Sidebar, true, false);
                    SetLayerUi("topbar", p.Topbar, true, false);
                    SetLayerUi("composer", p.Composer, true, false);
                    SetLayerUi("bubble", p.Bubble, app == "codex", false);
                    SetLayerUi("tools", p.ToolsOpacity, app == "codex", false);
                    SetLayerUi("blur", p.Blur, true, true);
                }
                else if (baseMode)
                {
                    regionTabRow.Visibility = p.BaseRegions ? Visibility.Visible : Visibility.Collapsed;
                    if (!p.BaseRegions) baseArea = "panelOpacity";
                    foreach (var pair in regionButtons)
                    {
                        bool on = pair.Key == baseArea;
                        pair.Value.Background = Paint(on ? (isDark ? "#3B63F6" : "#1D1F26") : (isDark ? "#202637" : "#F2F4F8"));
                        pair.Value.Foreground = Paint(on ? "#FFFFFF" : (isDark ? "#BCC5D9" : "#4E5564"));
                        pair.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                    int val = baseArea == "regionSide" ? p.RegionSide :
                              baseArea == "regionTop" ? p.RegionTop :
                              baseArea == "regionBottom" ? p.RegionBottom : p.PanelOpacity;
                    baseSlider.Value = val;
                    baseValue.Text = val + "%";
                    darkBaseBox.IsChecked = p.DarkBase;
                    HighlightPresets(basePresets, val);
                }
                else
                {
                    opacitySlider.Value = p.Strength;
                    opacityValue.Text = p.Strength + "%";
                    lightBoostBox.IsChecked = p.LightBoost;
                    HighlightPresets(overlayPresets, p.Strength);
                }

                foreach (var pair in fitButtons)
                {
                    bool on = pair.Key == p.Fit;
                    pair.Value.Background = on ? Paint(isDark ? "#333D54" : "#FFFFFF") : Brushes.Transparent;
                    pair.Value.Foreground = Paint(on ? (isDark ? "#F2F5FC" : "#1A1D26") : (isDark ? "#9CA6BE" : "#5D6370"));
                    pair.Value.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                }
                stillBox.IsChecked = choice == null
                    ? p.Still
                    : ResolveStill(choice.CanPlay,
                        p.Enabled && String.Equals(p.Project, choice.Project, StringComparison.OrdinalIgnoreCase),
                        p.Still, userToggledStill, stillBox.IsChecked == true);
                pauseBtn.Content = shell.Settings.Paused ? "恢复全部" : "暂停全部";
                clearBtn.IsEnabled = p.Enabled;
            }
            finally { suppress = prior; }
            UpdateActionButtons();
        }

        private void SetLayerUi(string key, int val, bool visible, bool pixels)
        {
            var vis = visible ? Visibility.Visible : Visibility.Collapsed;
            layerRows[key].Visibility = vis;
            layerSliders[key].Visibility = vis;
            layerSliders[key].Value = val;
            layerValues[key].Text = val + (pixels ? " px" : "%");
        }

        private void UpdateActionButtons()
        {
            bool still = stillBox.IsChecked == true;
            selectedTitle.Text = choice == null ? "选择一张壁纸" : choice.Title;
            bool ok = choice != null && (still ? !String.IsNullOrEmpty(choice.Preview) : choice.CanPlay);
            applyBtn.Content = still ? "应用静态封面" : "应用动态壁纸";
            applyBtn.IsEnabled = ok;
            stillBox.IsEnabled = choice != null && choice.CanPlay && !String.IsNullOrEmpty(choice.Preview);
            clearBtn.IsEnabled = shell.Settings.Profiles[app].Enabled;
        }

        private void ApplyCurrent()
        {
            if (choice == null) return;
            bool still = stillBox.IsChecked == true;
            bool prevPinned = pinned;
            pinned = true; // Keep drawer open across native confirmation dialogs.
            try
            {
                if (shell.DrawerApply(app, choice, still, window))
                {
                    userToggledStill = false;
                    ShowNotice((still ? "已应用静态封面「" : "已应用动态壁纸「") + choice.Title + "」。");
                    Refresh();
                }
            }
            catch (Exception ex) { ShowNotice(ex.Message); }
            finally
            {
                pinned = prevPinned;
                StylePin();
            }
        }

        private void ShowNotice(string text)
        {
            noticeTimer.Stop();
            noticeText.Text = text;
            noticeText.ToolTip = text;
            noticeText.Visibility = Visibility.Visible;
            noticeTimer.Start();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            searchDelay.Stop();
            noticeTimer.Stop();
            thumbWorkers.Dispose();
            window.Close();
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
