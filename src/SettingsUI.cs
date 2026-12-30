using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        private readonly Dictionary<int, Button> quality = new Dictionary<int, Button>();
        private bool pluginBusy, checkingPlugins, exportBusy;
        private readonly Dictionary<string, string> plugins = new Dictionary<string, string>();

        private void SetupSettings()
        {
            Btn("Preferences").Click += (s, e) => SettingsPage();
            Btn("Ofl").Click += (s, e) =>
            {
                using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("LumaPane.GoogleSans.OFL.txt"))
                using (var reader = new StreamReader(stream))
                {
                    var dialog = new Window {
                        Title = "Google Sans · SIL Open Font License 1.1", Owner = Window, Width = 670, Height = 545,
                        MaxWidth = Window.ActualWidth, MaxHeight = Window.ActualHeight, Background = Brushes.White,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                        Content = new TextBox { Text = reader.ReadToEnd(), IsReadOnly = true, Padding = new Thickness(18),
                            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            BorderThickness = new Thickness(0), FontSize = 14, FontFamily = Window.FontFamily }
                    };
                    dialog.ShowDialog();
                }
            };
            Btn("ConnectAll").Click += (s, e) => ChangePlugin(null, false);
            Btn("CheckPlugins").Click += (s, e) => RefreshPlugins();
            Btn("Back").Click += (s, e) => Browser();
            Btn("BrowseEngine").Click += (s, e) =>
            {
                if (isolated || scanning) return;
                var select = new Microsoft.Win32.OpenFileDialog {
                    Title = "选择正在运行的 Wallpaper Engine 主程序", CheckFileExists = true,
                    Filter = "Wallpaper Engine|wallpaper64.exe;wallpaper32.exe", Multiselect = false
                };
                if (select.ShowDialog(Window) != true) return;
                settings.EnginePath = select.FileName;
                Changed();
                Rescan(false);
            };
            Btn("AddRoot").Click += (s, e) => AddRoot();
            Btn("AutoEngine").Click += (s, e) =>
            {
                if (isolated || scanning) return;
                settings.EnginePath = "";
                Changed();
                Rescan(false);
            };
            Btn("Export").Click += (s, e) => ExportTheme();
            Box("SaveEnergy").IsChecked = settings.SleepWhenHidden;
            Box("AutoBalance").IsChecked = settings.AutoBalance;
            Box("AutoBalance").Click += (s, e) =>
            {
                settings.AutoBalance = Box("AutoBalance").IsChecked == true;
                if (!isolated) manager.Reconcile();
                RefreshPlayback();
                Changed();
            };
            Box("Tray").IsChecked = settings.CloseToTray;
            Box("DockButton").IsChecked = settings.DockButton;
            Box("AutoStart").IsChecked = !isolated && AutoStart.IsEnabled(Forms.Application.ExecutablePath);
            Box("BossKey").IsChecked = settings.BossKey;
            Box("MeetingGuard").IsChecked = settings.MeetingGuard;
            Box("SaveEnergy").Click += (s, e) =>
            {
                settings.SleepWhenHidden = Box("SaveEnergy").IsChecked == true;
                if (!isolated) manager.Reconcile();
                Changed();
            };
            Box("Tray").Click += (s, e) => { settings.CloseToTray = Box("Tray").IsChecked == true; Changed(); };
            Box("DockButton").Click += (s, e) => SetDockButton(Box("DockButton").IsChecked == true);
            Box("AutoStart").Click += (s, e) => SetAutoStart(Box("AutoStart").IsChecked == true);
            Box("BossKey").Click += (s, e) => SetBossKey(Box("BossKey").IsChecked == true);
            Box("MeetingGuard").Click += (s, e) => SetMeetingGuard(Box("MeetingGuard").IsChecked == true);
            foreach (var width in new[] { 1280, 1920, 2560, 3840 })
            {
                var b = new Button {
                    Content = width == 3840 ? "4K" : (width * 9 / 16) + "p",
                    Style = StyleOf("Segment"), Padding = new Thickness(5, 7, 5, 7),
                    ToolTip = width + " × " + (width * 9 / 16)
                };
                AutomationProperties.SetName(b, "分辨率 " + b.ToolTip);
                quality[width] = b;
                Get<Panel>("Qualities").Children.Add(b);
                b.Click += (s, e) => SetResolution(width);
            }
            RefreshPlayback();
            Btn("MuteWallpaper").Click += (s, e) => SetMuted(!AudioMuted);
            Get<Slider>("WallpaperVolume").ValueChanged += (s, e) => {
                if (!updatingPlayback && !suppress) SetVolume((int)Math.Round(e.NewValue));
            };
        }

        private void Browser()
        {
            Get<Grid>("SettingsPage").Visibility = Visibility.Collapsed;
            Get<Grid>("Browser").Visibility = Visibility.Visible;
            Highlight(Btn("Preferences"), false);
            foreach (var p in nav) Highlight(p.Value, p.Key == AppId);
            ArrangeCards();
        }

        private void SettingsPage()
        {
            StopPreview();
            bind.Stop();
            Get<Grid>("Browser").Visibility = Visibility.Collapsed;
            Get<Grid>("SettingsPage").Visibility = Visibility.Visible;
            foreach (var p in nav) Highlight(p.Value, false);
            Highlight(Btn("Preferences"), true);
            RefreshPlayback();
            PollAudio(true);
            RootRows();
            RefreshPlugins();
        }

        private void RootRows()
        {
            var host = Get<Panel>("Roots");
            host.Children.Clear();
            foreach (var path in settings.Roots)
            {
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var remove = new Button { Content = "移除", Style = StyleOf("Ghost"), ToolTip = "仅停止扫描此目录，保留原文件" };
                remove.Click += (s, e) =>
                {
                    if (isolated || scanning) return;
                    settings.Roots.Remove(path);
                    RootRows(); Changed(); Rescan(false);
                };
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                row.Children.Add(new TextBlock { Text = path, Foreground = Paint("#656B77"), ToolTip = path, FontSize = 12 });
                host.Children.Add(row);
            }
        }

        private void AddRoot()
        {
            if (isolated || scanning) return;
            using (var folder = new Forms.FolderBrowserDialog {
                Description = "选择项目目录或包含多个壁纸项目的文件夹", ShowNewFolderButton = false
            })
            {
                if (folder.ShowDialog(new FormsOwner(Window)) != Forms.DialogResult.OK) return;
                string path = folder.SelectedPath;
                if (path.Length < 4 || path.StartsWith(@"\\") || !Directory.Exists(path))
                {
                    Notify("请选择有效的本地目录，不要选择整个磁盘。");
                    return;
                }
                if (!settings.Roots.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    if (settings.Roots.Count >= 32) { Notify("已添加 32 个目录，请先在设置里移除不再使用的目录。"); return; }
                    settings.Roots.Add(path);
                    Changed();
                }
                RootRows(); Rescan(false);
            }
        }

        private sealed class FormsOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            internal FormsOwner(Window owner) { Handle = new WindowInteropHelper(owner).Handle; }
        }

        private static string PluginState(string app)
        {
            try { return app == "codex" ? CodexPlugin.State() : app == "deepseek" ? DeepSeekPlugin.State() : NativePlugins.State(app); }
            catch (Exception) { return "conflict"; }
        }

        private async void RefreshPlugins()
        {
            if (pluginBusy || checkingPlugins || disposed) return;
            checkingPlugins = true;
            PluginRows();
            try
            {
                if (!isolated)
                {
                    var result = await Task.Run(() => AppOrder.Where(PluginApi.Host).ToDictionary(id => id, PluginState));
                    foreach (var pair in result) plugins[pair.Key] = pair.Value;
                }
                else foreach (var app in Preferences.DesktopApps) plugins[app] = "missing";
            }
            finally
            {
                checkingPlugins = false;
                if (!disposed) PluginRows();
            }
        }

        private void PluginRows()
        {
            var panel = Get<Panel>("Plugins");
            panel.Children.Clear();
            bool ready = !pluginBusy && !checkingPlugins;
            bool all = true, available = false;
            foreach (string app in AppOrder.Where(PluginApi.Host))
            {
                string label = LabelFor(app);
                string state = plugins.ContainsKey(app) ? plugins[app] : "checking";
                bool disabled = state == "disabled", conflict = state == "conflict", unavailable = state == "unavailable";
                bool remove = state == "installed" || disabled;
                if (!remove || disabled) all = false;
                if (state == "missing" || state == "outdated") available = true;
                string caption = app == "deepseek" ? (unavailable ? "请先安装并运行一次官方桌面版，再退出并刷新" :
                    "侧栏底部 → LumaPane，安装或更新前请完全退出客户端") :
                    app == "claude" ? "Code 标签页或终端输入 /lumapane" :
                    app == "codex" ? "本地对话右栏 ＋ → LumaPane" : "桌面侧栏 ＋ → LumaPane 或 /lumapane";
                var row = new DockPanel { Margin = new Thickness(0, 16, 0, 2) };
                var button = new Button
                {
                    Content = unavailable ? "未就绪" : remove ? "卸载" : conflict ? "文件冲突" : state == "outdated" ? "更新" :
                        state == "missing" ? "安装" : "检测中",
                    IsEnabled = ready && !conflict && !unavailable, MinWidth = 80, Height = 34,
                    Foreground = Paint(remove ? "#626873" : "#3656C6"),
                    Background = Paint(remove ? "#F2F3F6" : "#EDF1FF")
                };
                AutomationProperties.SetName(button, button.Content + " " + label + " 插件");
                if (conflict) button.ToolTip = "同名文件已存在或插件被修改，请检查目录。";
                button.Click += (s, e) => ChangePlugin(app, remove);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
                if (app == "codex" && state == "installed")
                {
                    var launch = new Button {
                        Content = "打开全页", Style = StyleOf("Ghost"), IsEnabled = ready && !isolated,
                        Margin = new Thickness(0, 0, 8, 0), ToolTip = "在 Codex 内打开 LumaPane 全页"
                    };
                    AutomationProperties.SetName(launch, "在 Codex 内打开 LumaPane 全页");
                    launch.Click += (s, e) => {
                        if (!isolated && !pluginBusy && !checkingPlugins)
                            Text("PluginResult").Text = Program.OpenCodexPanel() ?
                                "已请求在 Codex 内打开全页。要并排看对话和壁纸，请点本地对话右栏的「＋」→ LumaPane。" :
                                "无法唤起 Codex。请在 Codex 插件列表中检查 LumaPane 是否启用。";
                    };
                    DockPanel.SetDock(launch, Dock.Right);
                    row.Children.Add(launch);
                }
                if (state == "outdated")
                {
                    var drop = new Button { Content = "卸载", Style = StyleOf("Ghost"), IsEnabled = ready,
                        Margin = new Thickness(0,0,8,0) };
                    drop.Click += (s, e) => ChangePlugin(app, true);
                    DockPanel.SetDock(drop, Dock.Right);
                    row.Children.Add(drop);
                }
                var icon = AppIcon(app, 30);
                icon.Margin = new Thickness(0, 0, 14, 0);
                row.Children.Add(icon);
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(new TextBlock { Text = label, FontSize = 14.5, FontWeight = FontWeights.SemiBold });
                line.Children.Add(new TextBlock { Text = disabled ? "已停用" : remove ? "已安装" : state == "outdated" ? "可更新" : "",
                    Foreground = Paint(remove ? "#16805A" : "#3255D4"), FontSize = 11.5, Margin = new Thickness(12, 2, 0, 0) });
                stack.Children.Add(line);
                stack.Children.Add(new TextBlock { Text = disabled ? "需先在客户端启用，才能使用或更新" :
                    conflict ? "发现同名或已改动的文件，已保留原文件" : caption,
                    Style = StyleOf("Hint"), Margin = new Thickness(0, 2, 0, 0) });
                row.Children.Add(stack);
                panel.Children.Add(row);
            }
            Btn("ConnectAll").Content = pluginBusy ? "正在处理…" : checkingPlugins ? "正在检测…" :
                all ? "已接入四端" : "接入可用客户端";
            Btn("ConnectAll").IsEnabled = ready && available;
            Btn("CheckPlugins").IsEnabled = ready;
        }

        private async void ChangePlugin(string id, bool remove)
        {
            if (isolated || pluginBusy || checkingPlugins) return;
            string[] list = id == null ? AppOrder.Where(PluginApi.Host)
                .Where(x => plugins[x] == "missing" || plugins[x] == "outdated").ToArray() : new[] { id };
            if (list.Length == 0) return;
            string action = remove ? "卸载" : "安装或更新";
            string explanation = remove ?
                "仅移除由 LumaPane 管理的插件和注册项。已保存的壁纸选择会保留。" :
                "将为当前 Windows 用户写入本地插件文件和渲染程序副本。Codex 通过官方命令行注册本地插件市场。安装后请重启客户端。";
            if (list.Contains("deepseek"))
                explanation += "\nDeepSeek Harness 将通过自带 dsh 命令离线更新 desktop 插件列表，请先完全退出客户端。";
            if (MessageBox.Show(Window, "确认" + action + "以下客户端的 LumaPane 插件？\n\n" +
                String.Join("、", list.Select(LabelFor)) + "\n\n" + explanation,
                "LumaPane", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            pluginBusy = true;
            PluginRows();
            var reports = new List<string>();
            try
            {
                foreach (string app in list)
                {
                    Text("PluginResult").Text = "正在" + action + " " + LabelFor(app) + " 插件…";
                    try
                    {
                        await Task.Run(() =>
                        {
                            if (app == "codex") { if (remove) CodexPlugin.Remove(); else CodexPlugin.Install(); }
                            else if (app == "deepseek") DeepSeekPlugin.Change(remove);
                            else if (remove) NativePlugins.Remove(app);
                            else NativePlugins.Install(app);
                            if (PluginState(app) != (remove ? "missing" : "installed"))
                                throw new IOException("未能确认操作结果，请刷新状态。");
                        });
                        reports.Add(LabelFor(app) + (remove ? " 已卸载" : " 已安装，请重启客户端"));
                    }
                    catch (Exception ex) { reports.Add(LabelFor(app) + " · " + ex.GetBaseException().Message); }
                }
                Text("PluginResult").Text = String.Join("\n", reports);
            }
            finally
            {
                pluginBusy = false;
                if (!disposed) RefreshPlugins();
            }
        }

        private async void ExportTheme()
        {
            if (isolated || exportBusy || choice == null || AppId != "antigravity") return;
            var item = choice;
            int level = Theme.Level(Profile);
            if (level <= 0) { Notify(Theme.HiddenHint(Profile), 4800); return; }
            var dialog = new Microsoft.Win32.SaveFileDialog {
                Title = "导出个人静态主题（包含本地封面）", FileName = "LumaPane-Local.zip",
                Filter = "Antigravity 本地主题包|*.zip", DefaultExt = ".zip", AddExtension = true,
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(Window) != true || disposed || quitting || item != choice ||
                AppId != "antigravity" || level != Theme.Level(Profile)) return;
            string path = dialog.FileName;
            string temp = Path.Combine(Path.GetDirectoryName(path), ".lumapane-" + Guid.NewGuid().ToString("N") + ".tmp");
            exportBusy = true;
            Btn("Export").IsEnabled = false;
            try
            {
                await Task.Run(() =>
                {
                    try
                    {
                        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            Theme.Write(file, item, level);
                        if (File.Exists(path)) File.Replace(temp, path, null);
                        else File.Move(temp, path);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                });
                Notify("已导出个人静态主题。请按使用指南解压到 Antigravity 插件目录并启用。", 6200);
            }
            catch (Exception ex) { Notify("导出失败 · " + ex.GetBaseException().Message, 5400); }
            finally
            {
                exportBusy = false;
                if (!disposed) ShowPreview();
            }
        }
    }
}
