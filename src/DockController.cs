using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Forms = System.Windows.Forms;

namespace LumaPane
{
    /// <summary>
    /// Coordinates per-window DockButtons and the single shared DockDrawer
    /// across Codex, Antigravity, and Claude Desktop. No-op in isolated tests.
    /// </summary>
    internal sealed class DockController : IDisposable
    {
        private readonly Shell shell;
        private readonly bool isolated;
        private readonly Dictionary<IntPtr, DockButton> buttons = new Dictionary<IntPtr, DockButton>();
        private DockDrawer drawer;
        private Forms.ContextMenuStrip contextMenu;
        private IntPtr lastClosedTarget;
        private bool disposed;

        internal DockController(Shell owner, bool test)
        {
            shell = owner;
            isolated = test;
        }

        internal void Reconcile(List<TargetWindow> windows, Func<IntPtr, IntPtr> overlayLookup)
        {
            if (disposed || isolated) return;
            if (!shell.Settings.DockButton)
            {
                ClearButtons();
                if (drawer != null) drawer.Close(false);
                return;
            }

            var alive = new HashSet<IntPtr>();
            if (windows != null)
            {
                foreach (var w in windows)
                {
                    if (!PluginApi.Host(w.App)) continue;
                    alive.Add(w.Handle);
                    DockButton btn;
                    if (!buttons.TryGetValue(w.Handle, out btn))
                    {
                        btn = new DockButton(w, shell.Settings.Profiles[w.App].DockOffset);
                        btn.Clicked += OnClicked;
                        btn.OffsetChanged += OnOffsetChanged;
                        btn.ContextRequested += OnContext;
                        btn.WheelScrolled += OnWheel;
                        buttons.Add(w.Handle, btn);
                    }
                    else if (!Same(btn.Target, w))
                    {
                        btn.Dispose();
                        btn = new DockButton(w, shell.Settings.Profiles[w.App].DockOffset);
                        btn.Clicked += OnClicked;
                        btn.OffsetChanged += OnOffsetChanged;
                        btn.ContextRequested += OnContext;
                        btn.WheelScrolled += OnWheel;
                        buttons[w.Handle] = btn;
                    }
                    SyncButton(btn, overlayLookup);
                }
            }

            foreach (var hwnd in buttons.Keys.Where(h => !alive.Contains(h)).ToArray())
            {
                buttons[hwnd].Dispose();
                buttons.Remove(hwnd);
            }

            if (drawer != null && drawer.IsOpen)
            {
                if (drawer.CurrentTarget == null || !alive.Contains(drawer.CurrentTarget.Handle))
                    drawer.Close(false);
                else
                    drawer.UpdateBounds();
            }
        }

        internal void Sync(Func<IntPtr, IntPtr> overlayLookup)
        {
            if (disposed || isolated || !shell.Settings.DockButton) return;
            foreach (var btn in buttons.Values)
                SyncButton(btn, overlayLookup);
            if (drawer != null && drawer.IsOpen)
                drawer.UpdateBounds();
        }

        internal bool DrawerOpen { get { return drawer != null && drawer.IsOpen; } }

        internal void RefreshPlayback()
        {
            if (!disposed && !isolated && DrawerOpen) drawer.RefreshPlayback();
        }

        internal void RefreshStatus()
        {
            if (disposed || isolated || drawer == null || !drawer.IsOpen) return;
            drawer.RefreshStatus();
        }

        internal void RefreshDrawer()
        {
            if (disposed || isolated || drawer == null || !drawer.IsOpen) return;
            drawer.Refresh();
        }

        internal void RefreshAppearance()
        {
            if (disposed || isolated || drawer == null || !drawer.IsOpen) return;
            drawer.RefreshAppearance();
        }

        internal void CloseDrawer()
        {
            if (disposed || isolated || drawer == null) return;
            drawer.Close(false);
        }

        private void SyncButton(DockButton btn, Func<IntPtr, IntPtr> overlayLookup)
        {
            var p = shell.Settings.Profiles[btn.Target.App];
            bool active = !shell.Settings.Paused && !shell.GuardPaused && p.Enabled && !p.Hidden;
            bool open = drawer != null && drawer.IsOpen && drawer.CurrentTarget != null &&
                        drawer.CurrentTarget.Handle == btn.Target.Handle;
            IntPtr overlay = overlayLookup != null ? overlayLookup(btn.Target.Handle) : IntPtr.Zero;
            btn.Sync(overlay, p.DockOffset, active, open);
        }

        private static bool Same(TargetWindow a, TargetWindow b)
        {
            return a != null && b != null && a.Handle == b.Handle && a.Pid == b.Pid &&
                   a.Thread == b.Thread && a.ProcessStart == b.ProcessStart && a.App == b.App;
        }

        private void OnClicked(TargetWindow target)
        {
            if (disposed || isolated || target == null) return;
            if (drawer == null) drawer = new DockDrawer(shell);
            if (drawer.IsOpen && drawer.CurrentTarget != null && drawer.CurrentTarget.Handle == target.Handle)
            {
                lastClosedTarget = target.Handle;
                drawer.Close(true);
                SyncNow();
                return;
            }
            if (lastClosedTarget == target.Handle &&
                unchecked((uint)(Environment.TickCount - drawer.LastClosedTick)) < 220)
            {
                lastClosedTarget = IntPtr.Zero;
                return;
            }
            lastClosedTarget = IntPtr.Zero;
            drawer.Open(target);
            SyncNow();
        }

        private void OnOffsetChanged(string app, int offsetDip)
        {
            if (disposed || isolated) return;
            shell.SetDockOffset(app, offsetDip);
            SyncNow();
        }

        internal static int AdjustWheelValue(int current, int min, int max, int steps, int stepSize, bool invert)
        {
            int delta = (invert ? -steps : steps) * stepSize;
            return Math.Max(min, Math.Min(max, current + delta));
        }

        internal void ShowHudAll(string text)
        {
            if (disposed || isolated || String.IsNullOrEmpty(text)) return;
            foreach (var btn in buttons.Values)
                btn.ShowHud(text);
        }

        private void OnWheel(TargetWindow target, int steps)
        {
            if (disposed || isolated || target == null || steps == 0) return;
            string app = target.App;
            if (!PluginApi.Host(app)) return;
            var p = shell.Settings.Profiles[app];
            string label;
            if (p.PageLayer)
            {
                bool wasHidden = p.Hidden;
                int next = AdjustWheelValue(p.Shade, 0, 100, steps, 5, true);
                shell.DrawerSetPageLook(app, prof => prof.Shade = next, wasHidden);
                label = "遮罩 " + next + "%";
            }
            else if (p.UseBase)
            {
                int next = AdjustWheelValue(p.PanelOpacity, 0, 100, steps, 5, true);
                shell.DrawerSetBase(app, next, p.DarkBase, p.RegionSide, p.RegionTop, p.RegionBottom);
                label = "底色 " + next + "%";
            }
            else
            {
                int next = AdjustWheelValue(p.Strength, 0, 85, steps, 5, false);
                shell.DrawerSetOpacity(app, next);
                label = "壁纸 " + next + "%";
            }
            DockButton btn;
            if (buttons.TryGetValue(target.Handle, out btn))
                btn.ShowHud(label);
            RefreshDrawer();
        }

        private void OnContext(TargetWindow target, Point screenPt)
        {
            if (disposed || isolated || target == null) return;
            if (contextMenu != null) { contextMenu.Dispose(); contextMenu = null; }
            var menu = new Forms.ContextMenuStrip();
            bool openHere = drawer != null && drawer.IsOpen && drawer.CurrentTarget != null &&
                            drawer.CurrentTarget.Handle == target.Handle;
            menu.Items.Add(openHere ? "收起壁纸面板" : "打开壁纸面板", null, (s, e) => OnClicked(target));
            menu.Items.Add(shell.Settings.Paused ? "恢复全部" : "暂停全部", null, (s, e) => shell.DrawerPauseToggle());
            var muteItem = new Forms.ToolStripMenuItem("Wallpaper Engine 静音（含桌面）", null, (s, e) => shell.SetMuted(!shell.AudioMuted));
            muteItem.Checked = shell.AudioMuted;
            menu.Items.Add(muteItem);
            var guardItem = new Forms.ToolStripMenuItem("会议/录屏自动隐藏", null, (s, e) => shell.SetMeetingGuard(!shell.Settings.MeetingGuard));
            guardItem.Checked = shell.Settings.MeetingGuard;
            menu.Items.Add(guardItem);
            menu.Items.Add("打开完整窗口", null, (s, e) => { CloseDrawer(); shell.OpenFullWindowFor(target.App); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("隐藏窗口快捷按钮", null, (s, e) => shell.SetDockButton(false));
            contextMenu = menu;
            menu.Show(screenPt);
        }

        private void SyncNow()
        {
            Sync(shell.OverlayLookup);
        }

        private void ClearButtons()
        {
            foreach (var btn in buttons.Values) btn.Dispose();
            buttons.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearButtons();
            if (drawer != null) { drawer.Dispose(); drawer = null; }
            if (contextMenu != null) { contextMenu.Dispose(); contextMenu = null; }
        }
    }
}
