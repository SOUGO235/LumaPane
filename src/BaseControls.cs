using System;
using System.Windows;
using System.Windows.Controls;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        private void SetupBase()
        {
            Box("BaseMode").Click += (s, e) =>
            {
                if (suppress || !PluginApi.Host(AppId)) return;
                string target = AppId;
                var p = Profile;
                bool on = Box("BaseMode").IsChecked == true;
                if (on && !p.BaseAllowed)
                {
                    // Only an affirmative click in this desktop dialog can grant
                    // permission. No MCP tool or command-line flag can do it.
                    if (isolated || MessageBox.Show(Window, "允许在本机显卡上处理 " + Name + " 的窗口画面？\n\n" +
                        "开启壁纸打底后，LumaPane 会通过 Windows 的单窗口捕获接口识别此客户端的界面底色，" +
                        "让文字和按钮保留在壁纸上。适用于此客户端当前和之后打开的主窗口。\n\n" +
                        "不保存或上传窗口画面。系统可能显示捕获边框，会增加显卡负载。涉及敏感内容时请关闭。\n\n" +
                        "允许后可在客户端面板切换，或在此处撤销授权。",
                        "允许壁纸打底 · " + Name, MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes || disposed || target != AppId)
                    {
                        if (!disposed) DisplayBase();
                        return;
                    }
                    // Keep capture disabled until the grant and its revocation
                    // check have both completed. SetBase starts the renderer.
                    p.BaseMode = false;
                    p.BaseAllowed = true;
                    dirty = true;
                    Save();
                    if (dirty || !p.BaseAllowed)
                    {
                        DisplayBase();
                        return;
                    }
                }
                SetBase(target, on, p.PanelOpacity, p.DarkBase);
                DisplayBase();
                DrawPreview();
                Indicate();
                Save();
            };
            Btn("RevokeBase").Click += (s, e) =>
            {
                string target = AppId;
                if (!PluginApi.Host(target)) return;
                playRequest++;
                settings.RevokeBase(target);
                // Release capture before any disk I/O or overlay reconstruction.
                // A rendering failure must not undo a user's revocation.
                bool refreshFailed = false;
                if (!isolated)
                {
                    dirty = true;
                    try { manager.StopBase(target); }
                    catch (Exception) { refreshFailed = true; }
                    finally { Save(); }
                    try { manager.Reconcile(); }
                    catch (Exception) { refreshFailed = true; }
                }
                DisplayBase();
                DrawPreview();
                Indicate();
                if (!isolated && settings.BaseRevocationAtRisk)
                    MessageBox.Show(Window, "当前已撤销授权，但本地设置和撤销记录都无法写入。重启后旧授权可能恢复。\n\n" +
                        "请检查设置目录的写入权限，等待保存成功后再退出。", "壁纸打底 · 撤销未保存",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                if (refreshFailed) Notify("窗口效果未正常刷新，请退出 LumaPane 以释放捕获。", 12000);
                else if (!dirty) Notify("已撤销 " + LabelFor(target) + " 的壁纸打底授权。");
            };
            Box("DarkBase").Click += (s, e) =>
            {
                if (suppress || !Profile.UseBase) return;
                SetBase(AppId, true, Profile.PanelOpacity, Box("DarkBase").IsChecked == true);
                previewMode = Profile.DarkBase ? 2 : 1;
                DrawPreview();
            };
            Get<Slider>("PanelOpacity").ValueChanged += (s, e) =>
            {
                if (suppress || !Profile.UseBase) return;
                SetBase(AppId, true, (int)Math.Round(e.NewValue), Profile.DarkBase);
                previewMode = Profile.DarkBase ? 2 : 1;
                DrawPreview();
                Indicate();
            };
            Btn("Bare").Click += (s, e) => SetPanelPreset(0);
            Get<Slider>("Softness").ValueChanged += (s, e) =>
            {
                if (suppress || !Profile.UseBase) return;
                Profile.Softness=(int)Math.Round(e.NewValue);
                previewMode=Profile.DarkBase ? 2 : 1;
                if (!isolated && Profile.Enabled) manager.Sync();
                DrawPreview();
                Changed();
            };
            Btn("ClearGlass").Click += (s, e) => SetPanelPreset(20);
            Btn("SoftGlass").Click += (s, e) => SetPanelPreset(45);
            Btn("Solid").Click += (s, e) => SetPanelPreset(100);
            Box("FastBase").Click += (s,e) =>
            {
                if (suppress || !Profile.UseBase || !PluginApi.Host(AppId)) return;
                Profile.FastBase=Box("FastBase").IsChecked==true;
                if (!isolated && Profile.Enabled && !settings.Paused) manager.Reconcile();
                Changed();
            };
        }

        private void SetPanelPreset(int value)
        {
            if (!Profile.UseBase) return;
            previewMode = Profile.DarkBase ? 2 : 1;
            var slider = Get<Slider>("PanelOpacity");
            if (slider.Value == value) DrawPreview();
            else slider.Value = value;
        }

        private void SetBase(string target, bool on, int value, bool dark)
        {
            var p = settings.Profiles[target];
            if (!PluginApi.Host(target) || !p.BaseAllowed) throw new InvalidOperationException("请先允许此客户端使用壁纸打底。");
            bool refresh = p.UseBase != on, hidden = p.Hidden;
            p.BaseMode = on;
            p.PanelOpacity = Math.Max(0, Math.Min(100, value));
            p.DarkBase = dark;
            RefreshBase(p, refresh || hidden != p.Hidden);
        }

        private void RefreshBase(Profile p, bool refresh)
        {
            if (!isolated && p.Enabled && !settings.Paused)
            {
                if (refresh)
                {
                    manager.Reconcile();
                    poll.Interval = TimeSpan.FromMilliseconds(140);
                }
                else manager.Sync();
            }
            Changed();
        }

        private void DisplayBase()
        {
            bool desktop = PluginApi.Host(AppId);
            bool on = desktop && Profile.UseBase;
            bool prior = suppress;
            suppress = true;
            try
            {
                Get<DockPanel>("BaseRow").Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;
                Btn("RevokeBase").Visibility = desktop && Profile.BaseAllowed ? Visibility.Visible : Visibility.Collapsed;
                Box("BaseMode").IsChecked = on;
                Box("BaseMode").Visibility = Visibility.Visible;
                Box("DarkBase").IsChecked = Profile.DarkBase;
                Box("FastBase").IsChecked = Profile.FastBase;
                Get<Slider>("PanelOpacity").Value = Profile.PanelOpacity;
                Get<Slider>("Softness").Value = Profile.Softness;
                Get<StackPanel>("BaseOptions").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                Get<StackPanel>("OverlayOptions").Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                Get<DockPanel>("LightRow").Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                if (on) previewMode = Profile.DarkBase ? 2 : 1;
                DisplayLayer();
                RefreshAppearance();
            }
            finally { suppress = prior; }
        }
    }
}
