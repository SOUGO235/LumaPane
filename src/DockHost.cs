using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LumaPane
{
    // Internal facade exposing existing Shell operations to DockController and DockDrawer.
    internal sealed partial class Shell
    {
        internal Preferences Settings { get { return settings; } }
        internal Library CatalogSnapshot { get { return library; } }
        internal HashSet<string> DesktopProjects { get { return desktop; } }
        internal IntPtr OverlayLookup(IntPtr hwnd) { return manager.OverlayHandle(hwnd); }
        internal string AppLabel(string app) { return LabelFor(app); }
        internal bool IsFavorite(Wallpaper item) { return item != null && Starred(item); }

        internal string AppStatus(string app)
        {
            string s;
            return manager.State.TryGetValue(app, out s) && !String.IsNullOrEmpty(s) ? s : "就绪";
        }

        internal void SetDockButton(bool enabled)
        {
            if (settings.DockButton == enabled) return;
            settings.DockButton = enabled;
            if (Window != null) Box("DockButton").IsChecked = enabled;
            if (trayDock != null) trayDock.Checked = enabled;
            Changed();
            if (!isolated)
                dock.Reconcile(enabled ? Targets.List() : new List<TargetWindow>(), manager.OverlayHandle);
            if (!enabled) Notify("已隐藏窗口快捷按钮。可在托盘或设置中重新开启。");
        }

        internal void SetAutoStart(bool enabled)
        {
            if (isolated) return;
            try
            {
                AutoStart.Set(enabled, System.Windows.Forms.Application.ExecutablePath);
                if (Window != null) Box("AutoStart").IsChecked = enabled;
                if (trayAutoStart != null) trayAutoStart.Checked = enabled;
                Notify(enabled ? "已开启开机自动在托盘启动。" : "已关闭开机自动启动。");
            }
            catch (Exception ex)
            {
                bool actual = AutoStart.IsEnabled(System.Windows.Forms.Application.ExecutablePath);
                if (Window != null) Box("AutoStart").IsChecked = actual;
                if (trayAutoStart != null) trayAutoStart.Checked = actual;
                Notify("未能修改开机启动项 · " + ex.Message);
            }
        }

        private void OnBossKey()
        {
            if (disposed || quitting) return;
            bool pause = !settings.Paused;
            Command(pause ? 110 : 120);
            dock.ShowHudAll(pause ? "已隐藏全部壁纸" : "已恢复全部壁纸");
        }

        internal void SetMuted(bool muted)
        {
            if (settings.Muted == muted && !isolated) return;
            settings.Muted = muted;
            if (trayMute != null) trayMute.Checked = muted;
            Changed();
            dock.ShowHudAll(muted ? "壁纸已静音" : "壁纸已取消静音");
            dock.RefreshStatus();
            if (isolated) return;
            string engine = String.IsNullOrEmpty(library.Engine) ? settings.EnginePath : library.Engine;
            if (String.IsNullOrEmpty(engine)) return;
            Task.Run(() =>
            {
                try { EngineWindow.SetMute(engine, muted); }
                catch (Exception) { }
            });
        }

        internal void SetDrawerTheme(string mode)
        {
            if (mode != "dark" && mode != "light") mode = "auto";
            if (settings.DrawerTheme == mode) return;
            settings.DrawerTheme = mode;
            Changed();
        }

        internal void SetBossKey(bool enabled)
        {
            settings.BossKey = enabled;
            if (Window != null) Box("BossKey").IsChecked = enabled;
            if (!isolated && bossKey != null)
            {
                bool ok = bossKey.SetEnabled(enabled);
                if (enabled && !ok) Notify("快捷键 Ctrl+Alt+Shift+L 已被其他程序占用。");
                else Notify(enabled ? "已开启老板键 Ctrl+Alt+Shift+L。" : "已关闭老板键。");
            }
            Changed();
        }

        internal void SetMeetingGuard(bool enabled)
        {
            settings.MeetingGuard = enabled;
            if (Window != null) Box("MeetingGuard").IsChecked = enabled;
            if (trayGuard != null) trayGuard.Checked = enabled;
            if (!isolated)
            {
                if (!enabled && manager.GuardPaused)
                {
                    guardApp = null;
                    manager.GuardPaused = false;
                    manager.GuardReason = null;
                    manager.Reconcile();
                }
                else if (enabled)
                {
                    string detected = PrivacyGuard.DetectActive();
                    guardApp = detected;
                    manager.GuardPaused = detected != null;
                    manager.GuardReason = detected;
                    manager.Reconcile();
                }
                Indicate();
            }
            Changed();
            Notify(enabled ? "已开启会议 / 录屏自动隐藏。" : "已关闭会议 / 录屏自动隐藏。");
        }

        internal void SetDockOffset(string app, int offsetDip)
        {
            if (!PluginApi.Host(app)) return;
            var p = settings.Profiles[app];
            int clamped = DockButton.ClampOffset(offsetDip);
            if (p.DockOffset == clamped) return;
            p.DockOffset = clamped;
            Changed();
        }

        internal void ToggleFavoriteForDrawer(Wallpaper item)
        {
            if (item == null) return;
            if (Starred(item)) settings.Favorites.RemoveAll(x => String.Equals(x, item.Project, StringComparison.OrdinalIgnoreCase));
            else if (settings.Favorites.Count < 4000) settings.Favorites.Add(item.Project);
            else return;
            Changed();
            if (Window != null) RefreshMarkers();
        }

        internal void DrawerRescan()
        {
            Rescan(false);
        }

        internal void OpenFullWindowFor(string app)
        {
            Show();
            if (Preferences.Apps.Contains(app)) Switch(app, true);
        }

        internal void DrawerPauseToggle()
        {
            Command(settings.Paused ? 120 : 110);
            dock.RefreshDrawer();
        }

        internal void DrawerClear(string app)
        {
            int idx = Array.IndexOf(Preferences.Apps, app);
            if (idx >= 0) Command(140 + idx);
        }

        internal void DrawerSetFit(string app, string fit)
        {
            if (!PluginApi.Host(app)) return;
            if (fit != "cover" && fit != "contain" && fit != "stretch") return;
            var p = settings.Profiles[app];
            p.Fit = fit;
            if (!isolated)
            {
                if (p.PageLayer) manager.TunePage(app);
                manager.Sync();
            }
            Changed();
            if (Window != null && AppId == app) DrawPreview();
        }

        internal void DrawerSetOpacity(string app, int value)
        {
            if (!PluginApi.Host(app)) return;
            SetOpacity(app, Math.Max(0, Math.Min(85, value)));
            if (Window != null && AppId == app)
            {
                bool prior = suppress;
                suppress = true;
                try { Get<Slider>("OpacityControl").Value = value; }
                finally { suppress = prior; }
                DrawPreview();
            }
            dock.Sync(manager.OverlayHandle);
        }

        internal void DrawerSetLightBoost(string app, bool enabled)
        {
            if (!PluginApi.Host(app)) return;
            SetLightBoost(app, enabled);
            if (Window != null && AppId == app)
            {
                bool prior = suppress;
                suppress = true;
                try { Box("LightBoost").IsChecked = enabled; }
                finally { suppress = prior; }
                DrawPreview();
            }
        }

        internal void DrawerSetBase(string app, int panelOpacity, bool darkBase, int side, int top, int bottom)
        {
            if (!PluginApi.Host(app)) return;
            var p = settings.Profiles[app];
            if (!p.BaseAllowed || p.PageLayer || p.PageOnly) return;
            bool wasHidden = p.Hidden;
            p.BaseMode = true;
            p.PanelOpacity = Math.Max(0, Math.Min(100, panelOpacity));
            p.DarkBase = darkBase;
            p.RegionSide = Math.Max(0, Math.Min(100, side));
            p.RegionTop = Math.Max(0, Math.Min(100, top));
            p.RegionBottom = Math.Max(0, Math.Min(100, bottom));
            RefreshBase(p, wasHidden != p.Hidden);
            if (Window != null && AppId == app) { DisplayBase(); DrawPreview(); }
            dock.Sync(manager.OverlayHandle);
        }

        internal void DrawerSetPageLook(string app, Action<Profile> edit, bool wasHidden)
        {
            if (!PluginApi.Host(app)) return;
            var p = settings.Profiles[app];
            if (!p.PageLayer) return;
            edit(p);
            p.Normalize();
            if (!isolated)
            {
                if (wasHidden != p.Hidden) manager.Reconcile();
                else manager.TunePage(app);
            }
            Changed();
            if (Window != null && AppId == app) { DisplayBase(); DrawPreview(); }
            dock.Sync(manager.OverlayHandle);
        }

        internal bool DrawerApply(string app, Wallpaper item, bool still, Window owner)
        {
            if (isolated || disposed || quitting || item == null || !PluginApi.Host(app)) return false;
            var p = settings.Profiles[app];
            bool web = !still && manager.NeedsConsent(item);
            if (web && MessageBox.Show(owner,
                "此项目会通过 Wallpaper Engine 运行网页脚本，可能访问网络。仅在信任来源时继续。\n\n" +
                item.Title + "\n本次运行期间允许加载该网页项目？",
                "确认网页壁纸", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return false;
            if (settings.Paused && MessageBox.Show(owner,
                "当前已暂停全部背景。恢复播放并应用这张壁纸？",
                "LumaPane", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return false;
            if (web) manager.Accept(item);
            settings.Paused = false;
            manager.Apply(app, item, still);
            Changed();
            poll.Interval = TimeSpan.FromMilliseconds(160);
            Indicate();
            if (Window != null) RefreshMarkers();
            if (!isolated && settings.DockButton) dock.Reconcile(manager.Windows, manager.OverlayHandle);
            return true;
        }
    }
}
