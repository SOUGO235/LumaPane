using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using IOPath = System.IO.Path;

namespace LumaPane
{
    internal sealed partial class Shell : IDisposable
    {
        internal Window Window { get; private set; }
        internal readonly Dispatcher Ui = Dispatcher.CurrentDispatcher;
        private readonly Preferences settings;
        private readonly BackdropManager manager;
        private readonly DockController dock;
        private readonly HotKey bossKey;
        private readonly bool isolated;
        private int guardTick;
        private string guardApp;
        private readonly DispatcherTimer align = new DispatcherTimer(DispatcherPriority.Background);
        private BasePulse pulse;
        private readonly DispatcherTimer poll = new DispatcherTimer(DispatcherPriority.Background);
        private readonly DispatcherTimer save = new DispatcherTimer();
        private readonly DispatcherTimer toast = new DispatcherTimer();
        private readonly DispatcherTimer bind = new DispatcherTimer();
        private readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
        private readonly Dictionary<string, Ellipse> dots = new Dictionary<string, Ellipse>();
        private readonly Dictionary<string, Button> fitButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        private Forms.NotifyIcon tray;
        private PluginApi.Endpoint endpoint;
        private Forms.ToolStripMenuItem trayToggle;
        private Forms.ToolStripMenuItem trayMute;
        private Forms.ToolStripMenuItem trayGuard;
        private Forms.ToolStripMenuItem trayDock;
        private Forms.ToolStripMenuItem trayAutoStart;
        private System.Drawing.Icon trayIcon;
        private bool quitting, disposed, suppress, scanning, dirty, trayHint;
        private DateTime bindDeadline;
        private string lastWarning;
        private Library library = new Library();
        private Wallpaper choice;
        private string AppId { get { return settings.SelectedApp; } }
        private string Name { get { return Preferences.Names[Array.IndexOf(Preferences.Apps, AppId)]; } }
        private Profile Profile { get { return settings.Profiles[AppId]; } }
        private T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        private Button Btn(string name) { return Get<Button>(name); }
        private TextBlock Text(string name) { return Get<TextBlock>(name); }
        private CheckBox Box(string name) { return Get<CheckBox>(name); }
        private Style StyleOf(string key) { return (Style)Window.FindResource(key); }
        private Brush Paint(string color)
        {
            Brush result;
            if (!brushes.TryGetValue(color, out result))
            {
                result = (Brush)new BrushConverter().ConvertFromString(color);
                result.Freeze();
                brushes.Add(color, result);
            }
            return result;
        }

        private static readonly string[] AppOrder = { "claude", "antigravity", "codex", "deepseek", "terminal" };
        private static string LabelFor(string app) { return Preferences.Names[Array.IndexOf(Preferences.Apps, app)]; }

        private void Highlight(Button b, bool selected)
        {
            bool tab = b.Style == StyleOf("Nav");
            bool segment = b.Style == StyleOf("Segment");
            bool chip = !tab && !segment;
            bool tools = b.Name == "Preferences";
            b.Background = selected ? Paint(chip ? "#1C1E24" : "#FFFFFF") : tools ? Brushes.White : Brushes.Transparent;
            b.Foreground = selected ? Paint(chip ? "#FFFFFF" : "#17191E") : Paint("#5D6370");
            b.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            b.BorderBrush = selected && !chip || tools && !selected ? Paint(tab ? "#D4D8E0" : "#DBDFE7") : Brushes.Transparent;
        }

        private FrameworkElement AppIcon(string app, double size)
        {
            var source = isolated ? null : AppIcons.Get(app, 64);
            if (source != null)
            {
                var image = new Image { Width = size, Height = size, Source = source, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                return image;
            }
            return new Border {
                Width = size, Height = size, CornerRadius = new CornerRadius(size * .23),
                Background = Paint("#232631"), Child = new TextBlock {
                    Text = app == "terminal" ? "›_" : LabelFor(app).Substring(0, 1), FontWeight = FontWeights.SemiBold,
                    FontFamily = new FontFamily("Segoe UI"), FontSize = size * .56, Foreground = Brushes.White,
                    TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        internal Shell(Preferences config, bool test, bool deferWindow = false)
        {
            settings = config;
            isolated = test;
            manager = new BackdropManager(settings);
            dock = new DockController(this, isolated);
            SetupAudio();
            if (!isolated)
            {
                // Evaluate before the first catalog can produce a visible frame.
                RefreshGuard();
                bossKey = new HotKey();
                bossKey.Pressed += OnBossKey;
                bossKey.SetEnabled(settings.BossKey);
            }
            ObserveRenderer();
            manager.TextPermissionLost += TextPermissionLost;
            manager.PermissionLost += app =>
            {
                playRequest++;
                if (Window != null && app == AppId) DisplayBase();
                Notify(LabelFor(app) + " 的壁纸打底授权已撤销或无法确认，已停止捕获。", 12000);
            };
            manager.TrackingChanged += on =>
            {
                bool fast=on && !isolated && !disposed && manager.WantsFastBase;
                align.IsEnabled=on && !fast;
                if (fast && pulse==null) pulse=new BasePulse(Ui, () =>
                {
                    manager.Sync();
                    dock.Sync(manager.OverlayHandle);
                });
                else if (!fast && pulse!=null) { pulse.Dispose(); pulse=null; }
            };
            align.Interval = TimeSpan.FromMilliseconds(40);
            align.Tick += (s, e) =>
            {
                manager.Sync();
                dock.Sync(manager.OverlayHandle);
                int ms = manager.HasBase ? 16 : manager.GpuSources > 0 ? 32 : 40;
                if (align.Interval.TotalMilliseconds != ms) align.Interval = TimeSpan.FromMilliseconds(ms);
            };
            poll.Interval = TimeSpan.FromMilliseconds(900);
            poll.Tick += (s, e) =>
            {
                PollAudio(false);
                if (!isolated && settings.MeetingGuard && (++guardTick % 2 == 0) && RefreshGuard())
                {
                    manager.Reconcile();
                    dock.ShowHudAll(GuardPaused ? "隐私隐藏 · " + guardApp :
                        settings.Paused ? "仍在暂停" : "已恢复壁纸");
                    Indicate();
                }
                // An idle tray process has nothing to track. Mutations and requests
                // to open the picker trigger reconciliation directly.
                if ((Window == null || !Window.IsVisible) && !manager.Busy && !manager.Retiring &&
                    !manager.HasPages && (settings.Paused || !settings.Profiles.Values.Any(p => p.Enabled && !p.Hidden)))
                {
                    if (!isolated && settings.DockButton)
                        dock.Reconcile(Targets.List(), manager.OverlayHandle);
                    return;
                }
                bool hadPage = Profile.PageLayer;
                manager.Reconcile();
                if (!isolated) dock.Reconcile(manager.Windows, manager.OverlayHandle);
                if (hadPage && !Profile.PageLayer && Window != null) { DisplayBase(); DrawPreview(); }
                RenderLive();
                Indicate();
                if (manager.Warning != null && manager.Warning != lastWarning) Notify(manager.Warning);
                lastWarning = manager.Warning;
                poll.Interval = TimeSpan.FromMilliseconds(manager.Busy ? 160 : 950);
            };
            save.Interval = TimeSpan.FromMilliseconds(500);
            save.Tick += (s, e) => Save();
            toast.Tick += (s, e) => { toast.Stop(); Get<Border>("Toast").Visibility = Visibility.Collapsed; };
            bind.Interval = TimeSpan.FromMilliseconds(160);
            bind.Tick += (s, e) => BindForeground();
            if (!deferWindow) BuildWindow();
        }

        // Plugin startup only needs the message loop, tray and renderer. Delay
        // the gallery, fonts, thumbnails and controls until the user opens it.
        private void BuildWindow()
        {
            if (Window != null) return;
            if (!isolated) Task.Run(() => { foreach (var id in AppOrder.Where(PluginApi.Host)) AppIcons.Get(id, 64); });
            Window = Program.WindowFromResource();
            suppress = true;
            if (SystemParameters.WorkArea.Width > 100)
                Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width - 24);
            if (SystemParameters.WorkArea.Height > 100)
                Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height - 24);
            Window.MinWidth = Math.Min(Window.MinWidth, Window.Width);
            Window.MinHeight = Math.Min(Window.MinHeight, Window.Height);
            Window.StateChanged += (s, e) => Btn("Max").Content = Window.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            Window.Closing += (s, e) =>
            {
                if (quitting || isolated) return;
                if (settings.CloseToTray && tray != null)
                {
                    e.Cancel = true;
                    Window.Hide();
                    if (!trayHint)
                    {
                        trayHint = true;
                        tray.ShowBalloonTip(2600, "LumaPane", "仍在托盘运行。双击图标打开，右键可退出。", Forms.ToolTipIcon.Info);
                    }
                }
                else { e.Cancel = true; Quit(); }
            };
            Window.PreviewKeyDown += OnKey;
            Btn("Min").Click += (s, e) => Window.WindowState = WindowState.Minimized;
            Btn("Max").Click += (s, e) => Window.WindowState = Window.WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
            Btn("Close").Click += (s, e) => Window.Close();
            Btn("Exit").Click += (s, e) => Quit();
            Btn("Pause").Click += (s, e) => Command(settings.Paused ? 120 : 110);
            Btn("Launch").Click += (s, e) => Launch();
            Btn("Apply").Click += (s, e) => ApplySelection(false);
            Btn("All").Click += (s, e) => ApplySelection(true);
            Btn("Reset").Click += (s, e) => Command(140 + Array.IndexOf(Preferences.Apps, AppId));
            Box("LightBoost").Click += (s, e) =>
            {
                SetLightBoost(AppId, Box("LightBoost").IsChecked == true);
                previewMode = 1;
                DrawPreview();
                Indicate();
            };
            Btn("LightingAll").Click += (s, e) =>
            {
                bool enabled = !AllLight();
                foreach (var app in Preferences.DesktopApps) settings.Profiles[app].LightBoost = enabled;
                if (!isolated && !settings.Paused) manager.Sync();
                Box("LightBoost").IsChecked = Profile.LightBoost;
                previewMode = 1;
                Changed();
                DrawPreview();
                Indicate();
                Notify(enabled ? "四端已开启浅色增强，仅在普通叠加时生效。" : "四端已关闭浅色增强，保留各自的显示模式。");
            };
            Box("FocusOnly").Click += (s, e) =>
            {
                Profile.FocusOnly = Box("FocusOnly").IsChecked == true;
                if (!isolated) manager.Reconcile();
                Changed();
                Indicate();
            };
            Box("Still").Click += (s, e) => ShowPreview();
            Get<Slider>("OpacityControl").ValueChanged += (s, e) =>
            {
                if (suppress || Profile.UseBase || Profile.PageOnly) return;
                if (previewMode == 0) previewMode = AppId == "claude" ? 1 : 2;
                bool hidden = Profile.Hidden;
                SetOpacity(AppId, (int)Math.Round(e.NewValue));
                DrawPreview();
                if (hidden != Profile.Hidden) Indicate();
            };
            foreach (var app in AppOrder) AddNavigation(app);
            Btn("DemoMode").Click += (s, e) => { previewMode = (previewMode + 1) % 3; DrawPreview(); };
            Btn("Gentle").Click += (s, e) => SelectOpacity(10);
            Btn("Standard").Click += (s, e) => SelectOpacity(18);
            Btn("Vivid").Click += (s, e) => SelectOpacity(36);
            Btn("Rich").Click += (s, e) => SelectOpacity(52);
            var fitNames = new[] { "填充", "适应", "拉伸" };
            var fitIds = new[] { "cover", "contain", "stretch" };
            for (int n = 0; n < 3; n++)
            {
                string fit = fitIds[n];
                var b = new Button { Content = fitNames[n], Style = StyleOf("Segment"), Padding = new Thickness(4, 6, 4, 6) };
                fitButtons[fit] = b;
                Get<Panel>("Fits").Children.Add(b);
                b.Click += (s, e) =>
                {
                    Profile.Fit = fit;
                    DrawPreview();
                    if (Profile.PageLayer) manager.TunePage(AppId);
                    manager.Sync();
                    Changed();
                };
            }
            SetupBrowser();
            SetupLayer();
            SetupBase();
            SetupAppearance();
            SetupSettings();
            SetupPreview();
            suppress = false;
            Switch(settings.SelectedApp, false);
            if (library.Items.Count != 0 || !String.IsNullOrEmpty(library.Engine)) DisplayCatalog();
        }

        private void AddNavigation(string app)
        {
            bool terminal = app == "terminal";
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(AppIcon(app, terminal ? 20 : 28));
            row.Children.Add(new TextBlock {
                Text = app == "deepseek" ? "DeepSeek" : LabelFor(app), FontSize = terminal ? 13 : 14.5,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0)
            });
            var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(10, 0, 0, 0), Fill = Brushes.Transparent };
            row.Children.Add(dot);
            var b = new Button { Content = row, Style = StyleOf("Nav") };
            AutomationProperties.SetName(b, LabelFor(app));
            b.Click += (s, e) => Switch(app, true);
            nav.Add(app, b);
            dots.Add(app, dot);
            Get<Panel>(terminal ? "NavTerminal" : "NavApps").Children.Add(b);
        }

        internal void Start(string warning, bool background)
        {
            SetupTray();
            if (!background) Window.Show();
            if (settings.BossKey && bossKey != null && !bossKey.Active)
            {
                const string unavailable = "快捷键 Ctrl+Alt+Shift+L 注册失败，当前无法用它隐藏壁纸。";
                if (background && tray != null) tray.ShowBalloonTip(6000, "LumaPane", unavailable, Forms.ToolTipIcon.Warning);
                else Notify(unavailable, 9000);
            }
            poll.Start();
            Ui.BeginInvoke(new Action(() =>
            {
                Rescan(true);
                if (warning != null) Notify(warning);
                Changed();
            }));
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5) { Rescan(false); e.Handled = true; }
            if (e.Key == Key.Escape)
            {
                var hex = Get<TextBox>("ClientHex");
                if (ReferenceEquals(e.OriginalSource, hex) || hex.IsKeyboardFocusWithin) return;
                if (bind.IsEnabled) { bind.Stop(); Indicate(); Notify("已取消终端绑定。"); }
                else if (Get<Grid>("SettingsPage").Visibility == Visibility.Visible) Browser();
                else Get<TextBox>("Search").Clear();
                e.Handled = true;
            }
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Browser(); Get<TextBox>("Search").Focus(); Get<TextBox>("Search").SelectAll(); e.Handled = true;
            }
            if (e.Key == Key.Enter && Get<TextBox>("Search").IsKeyboardFocusWithin && results.Count > 0)
            {
                Pick(results[0]); e.Handled = true;
            }
        }

        private void SetupTray()
        {
            if (isolated) return;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开 LumaPane", null, (s, e) => Show());
            trayToggle = new Forms.ToolStripMenuItem("暂停全部", null, (s, e) => Command(settings.Paused ? 120 : 110));
            menu.Items.Add(trayToggle);
            trayMute = new Forms.ToolStripMenuItem("Wallpaper Engine 静音（含桌面）", null, (s, e) => SetMuted(!AudioMuted));
            trayMute.Checked = AudioMuted;
            menu.Items.Add(trayMute);
            trayGuard = new Forms.ToolStripMenuItem("会议/录屏自动隐藏", null, (s, e) => SetMeetingGuard(!settings.MeetingGuard));
            trayGuard.Checked = settings.MeetingGuard;
            menu.Items.Add(trayGuard);
            trayDock = new Forms.ToolStripMenuItem("显示窗口快捷按钮", null, (s, e) => SetDockButton(!settings.DockButton));
            trayDock.Checked = settings.DockButton;
            menu.Items.Add(trayDock);
            trayAutoStart = new Forms.ToolStripMenuItem("开机自动启动", null, (s, e) =>
                SetAutoStart(!AutoStart.IsEnabled(Forms.Application.ExecutablePath)));
            trayAutoStart.Checked = AutoStart.IsEnabled(Forms.Application.ExecutablePath);
            menu.Items.Add(trayAutoStart);
            menu.Items.Add("恢复全部默认背景", null, (s, e) =>
            {
                if (MessageBox.Show("移除四个客户端和当前终端的背景效果？", "LumaPane", MessageBoxButton.YesNo,
                    MessageBoxImage.Question) == MessageBoxResult.Yes) Command(145);
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出并释放壁纸", null, (s, e) => Quit());
            trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "LumaPane", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += (s, e) => Show();
        }

        private void Show()
        {
            if (Window == null)
            {
                BuildWindow();
                if (!isolated && Application.Current != null) Application.Current.MainWindow = Window;
            }
            if (!isolated && !Window.IsVisible) { manager.Reconcile(); Indicate(); }
            if (!Window.IsVisible) Window.Show();
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Window.Activate();
        }

        internal void Command(int code)
        {
            if (disposed || quitting) return;
            if (code == 150) { Quit(); return; }
            if (code == 110 || code == 120 || code >= 140) playRequest++;
            if (code == 110 || code >= 140) StopPreview();
            Commands.Change(settings, code);
            if (code == 100 || (code >= 130 && code < 130 + Preferences.Apps.Length))
            {
                Show();
                if (code != 100) Switch(settings.SelectedApp, true);
                return;
            }
            if (!isolated) manager.Reconcile();
            Changed();
            Indicate();
            if (code >= 140) { if (Window != null) RefreshMarkers(); Notify("已移除背景效果。"); }
            else Notify(code == 110 ? "已暂停全部背景，桌面壁纸保持原样。" :
                GuardPaused ? "仍在隐私保护中。" : "已恢复应用背景。");
        }

        private void Switch(string id, bool persist)
        {
            StopPreview();
            suppress = true;
            bind.Stop();
            settings.SelectedApp = id;
            Browser();
            foreach (var p in nav) Highlight(p.Value, p.Key == id);
            Text("AppName").Text = Name;
            Get<Border>("CurrentIcon").Child = AppIcon(id, 26);
            Btn("Apply").Content = "应用到" + (id == "terminal" ? "终端" : id == "deepseek" ? " DeepSeek" : " " + Name);
            Btn("All").Visibility = id == "terminal" ? Visibility.Collapsed : Visibility.Visible;
            Btn("Export").Visibility = id == "antigravity" ? Visibility.Visible : Visibility.Collapsed;
            Get<Slider>("OpacityControl").Value = Profile.Strength;
            Box("LightBoost").IsChecked = Profile.LightBoost;
            Btn("LightingAll").Visibility = id == "terminal" ? Visibility.Collapsed : Visibility.Visible;
            if (Profile.LightBoost) previewMode = 1;
            DisplayBase();
            Box("FocusOnly").IsChecked = Profile.FocusOnly;
            Box("Still").IsChecked = Profile.Still;
            suppress = false;
            var current = manager.Selected(id);
            if (current != null) choice = current;
            if (choice != null && !choice.CanPlay) Box("Still").IsChecked = true;
            ShowPreview();
            RefreshMarkers();
            Indicate();
            if (persist) Changed();
        }

        // The ordinary slider adjusts the wallpaper. The page and GPU sliders
        // adjust the material above it, so restoring visibility is reversed.
        private static string AppearanceHint(Profile p)
        {
            if (p.PageOnly && !p.PageLayer) return "请点「分层启动」或「改用兼容模式」。";
            if (!p.Hidden) return null;
            if (p.PageOnly) return "壁纸遮罩为 100%，向左调低遮罩即可显示。";
            if (p.UseBase) return p.BaseRegions ? "向左调低主区或其他已开启分区的底色不透明度即可显示。" :
                "向左调低界面底色不透明度即可显示。";
            return p.OverlayRegions ? "调高主区或其他已开启分区的壁纸不透明度即可显示。" :
                "壁纸不透明度为 0%，向右调高即可显示。";
        }

        private void Indicate()
        {
            if (disposed) return;
            if (trayToggle != null) trayToggle.Text = settings.Paused ? "恢复全部" : "暂停全部";
            if (trayMute != null) trayMute.Checked = AudioMuted;
            if (trayGuard != null) trayGuard.Checked = settings.MeetingGuard;
            if (trayDock != null) trayDock.Checked = settings.DockButton;
            if (trayAutoStart != null && !isolated)
                trayAutoStart.Checked = AutoStart.IsEnabled(Forms.Application.ExecutablePath);
            dock.RefreshStatus();
            if (Window == null) return;
            Text("QualityStatus").Text = QualityStatus;
            RefreshTextStatus();
            UpdateLayerStatus();
            Btn("LightingAll").Content = AllLight() ? "四端关闭" : "四端开启";
            bool running = manager.Running;
            Text("EngineLabel").Text = running ? "Wallpaper Engine" : scanning ? "正在扫描" : "引擎未连接";
            Get<Ellipse>("EngineDot").Fill = Paint(running ? "#19A672" : "#D48227");
            Text("EngineDetail").Text = settings.Paused ? "全局暂停中" :
                GuardPaused ? "隐私保护中" :
                manager.VisibleCount > 0 ? manager.VisibleCount + " 个窗口正在显示" : library.Items.Count + " 张本地壁纸";
            foreach (var pair in dots)
            {
                bool enabled = settings.Profiles[pair.Key].Enabled && !settings.Paused && !GuardPaused;
                bool open = manager.Count[pair.Key] > 0;
                pair.Value.Fill = Paint(enabled ? open ? "#19A672" : "#D48227" : open ? "#AAB2BF" : "#00FFFFFF");
                nav[pair.Key].ToolTip = (open ? "已检测到窗口" : "未关联窗口") + " · " + manager.State[pair.Key];
            }
            Text("PauseLabel").Text = settings.Paused ? "恢复全部" : "暂停全部";
            Text("PauseGlyph").Text = settings.Paused ? "\uE768" : "\uE769";
            bool terminal = AppId == "terminal";
            bool pending = Profile.PageOnly && !Profile.PageLayer;
            Btn("Launch").Content = terminal ?
                (bind.IsEnabled ? "取消绑定" : manager.Terminal == null ? "绑定窗口" : "解除绑定") :
                manager.Count[AppId] > 0 ? "切到应用" : pending ? "普通启动" : "打开应用";
            Btn("Launch").ToolTip = pending && manager.Count[AppId] == 0 ?
                "按原方式打开客户端。要使用分层壁纸，请点「分层启动」。" : null;
            string state = manager.State[AppId];
            if (!Profile.Enabled) state = terminal ?
                manager.Terminal == null ? "手动指定 Claude Code 等 CLI 所在的窗口" : manager.Terminal.Host + " · 已绑定" :
                pending ? "等待分层启动" : manager.Count[AppId] > 0 ? "窗口已连接" : "等待打开应用";
            if (terminal && bind.IsEnabled) state = "请在 10 秒内切到目标终端窗口";
            Text("AppState").Text = state;
            Btn("Reset").IsEnabled = Profile.Enabled;
            var current = manager.Selected(AppId);
            Text("Current").Text = AppearanceHint(Profile) ?? (Profile.Enabled && current != null ? "当前使用 · " + current.Title :
                terminal ? "绑定范围包含终端的所有标签页。" :
                Profile.PageOnly ? "由桌面工具启动。客户端内也能调节各层。" :
                AppId == "claude" ? "命令行版请选「终端窗口」。" :
                "应用后，不透明度与布局实时生效。");
        }

        private bool AllLight()
        {
            return Preferences.DesktopApps.All(id => settings.Profiles[id].LightBoost);
        }

        private void SetLightBoost(string target, bool enabled)
        {
            var p = settings.Profiles[target];
            if (p.LightBoost == enabled) return;
            p.LightBoost = enabled;
            if (!isolated && p.Enabled && !p.Hidden && !settings.Paused) manager.Sync();
            Changed();
        }

        private void SelectOpacity(int value)
        {
            var slider = Get<Slider>("OpacityControl");
            if (slider.Value != value) { slider.Value = value; return; }
            if (previewMode == 0) previewMode = AppId == "claude" ? 1 : 2;
            DrawPreview();
        }

        private void SetOpacity(string target, int value)
        {
            var p = settings.Profiles[target];
            if (p.Strength == value) return;
            bool wasHidden = p.Hidden;
            p.Strength = value;
            if (p.Enabled && !isolated && !settings.Paused)
            {
                if (wasHidden != p.Hidden)
                {
                    manager.Reconcile();
                    poll.Interval = TimeSpan.FromMilliseconds(140);
                }
                else manager.Sync();
            }
            Changed();
        }

        // Each dialog pumps the dispatcher. A newer command, a changed target
        // or a refreshed selection must invalidate the entire confirmation.
        internal bool ConfirmSelection(Wallpaper item, bool still, bool all, Func<string, string, bool> ask)
        {
            if (item == null || item != choice || disposed || quitting) return false;
            string target = AppId;
            int ticket = ++playRequest;
            Func<bool> current = () => ticket == playRequest && !disposed && !quitting && target == AppId && item == choice;
            bool web = !still && manager.NeedsConsent(item);
            if (web && (!ask("此项目会通过 Wallpaper Engine 运行网页脚本，可能访问网络。仅在信任来源时继续。\n\n"
                + item.Title + "\n本次运行期间允许加载该网页项目？", "确认网页壁纸") || !current())) return false;
            if (all && (!ask("同步壁纸、普通叠加不透明度、浅色增强、布局和前台选项？各端的分层、打底、分区和授权保持独立。",
                "同步到四端") || !current())) return false;
            if (settings.Paused && !ask("当前已暂停全部背景。恢复播放并应用这张壁纸？", "LumaPane")) return false;
            if (!current()) return false;
            if (web) manager.Accept(item);
            settings.Paused = false;
            return true;
        }

        private void ApplySelection(bool all)
        {
            if (isolated || disposed || quitting) return;
            var item = choice;
            bool still = Box("Still").IsChecked == true;
            try
            {
                if (!ConfirmSelection(item, still, all, (message, title) => MessageBox.Show(Window, message, title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)) return;
                foreach (var app in all ? Preferences.DesktopApps : new[] { AppId })
                {
                    var p = settings.Profiles[app];
                    p.Strength = Profile.Strength;
                    p.Fit = Profile.Fit;
                    p.FocusOnly = Profile.FocusOnly;
                    p.LightBoost = Profile.LightBoost;
                    manager.Apply(app, item, still);
                }
                StopPreview();
                Changed();
                poll.Interval = TimeSpan.FromMilliseconds(160);
                Indicate();
                RefreshMarkers();
                string hint = AppearanceHint(Profile);
                if (!all && AppId == "terminal" && manager.Terminal == null) Launch();
                else if (hint != null) Notify((all ? "已同步到四端。" + Name + " · " : "已保存选择。") + hint);
                else if (!still && !manager.Running) Notify("已保存选择。请打开 Wallpaper Engine，或勾选「改用静态封面」。");
                else if (all) Notify("四端已保存选择。各端保留自己的分层和打底设置。");
                else if (manager.Count[AppId] == 0 && !Profile.PageOnly) Notify("已保存。打开 " + Name + " 后会自动显示。");
                else Notify("已为 " + Name + " 选择「" + item.Title + "」。");
            }
            catch (Exception ex) { Notify(ex.Message); }
        }

        private void Launch()
        {
            if (isolated) return;
            try
            {
                if (AppId == "terminal")
                {
                    if (bind.IsEnabled) { bind.Stop(); Notify("已取消绑定操作。"); }
                    else if (manager.Terminal != null) { manager.BindTerminal(null); Notify("已解除终端绑定。"); }
                    else
                    {
                        bindDeadline = DateTime.UtcNow.AddSeconds(10);
                        bind.Start();
                        Notify("请在 10 秒内切到目标终端。绑定整个窗口，按 Esc 取消。", 9900);
                    }
                    Indicate();
                    return;
                }
                var window = Targets.List().FirstOrDefault(t => t.App == AppId);
                if (window != null && Targets.Alive(window))
                {
                    if (IsIconic(window.Handle)) ShowWindowAsync(window.Handle, 9);
                    if (!SetForegroundWindow(window.Handle)) Notify("已找到应用。请通过任务栏切到该窗口。");
                }
                else if (!Targets.Launch(AppId)) Notify("未能自动打开 " + Name + "。请从开始菜单启动。");
            }
            catch (Exception ex) { Notify(ex.Message); }
        }

        private void BindForeground()
        {
            if (DateTime.UtcNow > bindDeadline)
            {
                bind.Stop(); Indicate();
                Notify("没有选中终端。点击「绑定窗口」后切到 Windows Terminal 或控制台。");
                return;
            }
            var terminal = BackdropManager.ActiveTerminal();
            if (terminal == null) return;
            bind.Stop();
            try { manager.BindTerminal(terminal); Notify("已绑定 " + terminal.Host + "。"); }
            catch (Exception ex) { Notify(ex.Message); }
            Indicate();
        }

        private void Changed()
        {
            if (isolated || suppress || disposed) return;
            dirty = true;
            save.Stop();
            save.Start();
        }

        private void Save()
        {
            save.Stop();
            if (isolated || !dirty) return;
            var allowed = Preferences.Apps.Where(app => app != "terminal" &&
                settings.Profiles[app].BaseAllowed).ToArray();
            var textAllowed = Preferences.Apps.Where(app => settings.Profiles[app].TextAllowed).ToArray();
            bool retry = save.Interval > TimeSpan.FromMilliseconds(500);
            try
            {
                settings.Save(Preferences.FileName);
                dirty = false;
                save.Interval = TimeSpan.FromMilliseconds(500);
                if (retry) Notify("已成功保存本地设置。");
            }
            catch (Exception ex)
            {
                if (!settings.BaseRevocationPending && !settings.TextRevocationPending)
                { Notify("无法保存本地设置 · " + ex.Message); return; }
                // Keep retrying a failed revocation while the application is
                // running. The marker protects restart even if settings are locked.
                if (!quitting && !disposed)
                {
                    save.Interval = TimeSpan.FromSeconds(10);
                    save.Start();
                }
                Notify(settings.BaseRevocationAtRisk || settings.TextRevocationAtRisk ? "撤销设置未能保存。请检查本地设置权限，程序会重试。" :
                    "已记录撤销授权。主设置仍未保存，程序会重试。", 12000);
            }
            finally
            {
                // Save may discover a newer revocation or reject a pending
                // grant. Drop those captures even on an early error return.
                foreach (var app in textAllowed)
                    if (!settings.Profiles[app].TextAllowed)
                    {
                        manager.StopText(app);
                        TextPermissionLost(app);
                    }
                foreach (var app in allowed)
                {
                    if (settings.Profiles[app].BaseAllowed) continue;
                    playRequest++;
                    try { manager.StopBase(app); }
                    catch (Exception)
                    {
                        Notify("壁纸打底授权无效。请退出 LumaPane 以释放捕获。", 12000);
                        continue;
                    }
                    if (Window != null && AppId == app) DisplayBase();
                    Notify(LabelFor(app) + " 的壁纸打底授权未能验证或保存，已停止捕获。请检查本地设置后重新授权。", 12000);
                }
            }
        }

        private void Notify(string message, int ms = 3600)
        {
            if (disposed || Window == null) return;
            toast.Stop();
            Text("ToastText").Text = message;
            Get<Border>("Toast").Visibility = Visibility.Visible;
            toast.Interval = TimeSpan.FromMilliseconds(ms);
            toast.Start();
        }

        private void Quit()
        {
            if (quitting || disposed || isolated) return;
            if (pluginBusy || exportBusy || openingPage != null)
            {
                Show();
                Notify("正在完成当前操作，请稍候。");
                return;
            }
            quitting = true;
            Ui.BeginInvoke(new Action(() =>
            {
                if (settings.BaseRevocationPending || settings.TextRevocationPending)
                {
                    Save();
                    if ((settings.BaseRevocationAtRisk || settings.TextRevocationAtRisk) && MessageBox.Show(
                        "已停止相应窗口处理，但撤销记录未能完整保存。现在退出，重启后旧授权可能恢复。\n\n" +
                        "选择“否”将继续重试保存。仍然退出吗？", "撤销授权未保存", MessageBoxButton.YesNo,
                        MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    {
                        quitting = false;
                        save.Interval = TimeSpan.FromSeconds(10);
                        save.Start();
                        return;
                    }
                }
                if (Window != null) Window.Hide();
                Dispose();
                if (manager.Warning != null)
                    MessageBox.Show(manager.Warning, "LumaPane", MessageBoxButton.OK, MessageBoxImage.Warning);
                Application.Current.Shutdown();
            }));
        }

        public void Dispose()
        {
            if (disposed) return;
            Save();
            disposed = true;
            quitting = true;
            align.Stop(); poll.Stop(); previewWatch.Stop(); save.Stop(); bind.Stop(); toast.Stop(); searchDelay.Stop();
            StopAudio();
            if (pulse!=null) { pulse.Dispose(); pulse=null; }
            if (endpoint != null) endpoint.Dispose();
            if (bossKey != null) bossKey.Dispose();
            dock.Dispose();
            inset.Dispose();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                trayIcon.Dispose();
            }
            manager.Dispose();
        }

        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
