using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace LumaPane.Tests
{
    // Explicit opt-in only. Observe display counters and window state, never client content.
    internal static class BaseClientTests
    {
        private static readonly string[] Desktop = { "codex", "claude", "antigravity" };

        internal static void Run()
        {
            var library = Library.Scan(null, null);
            var scene = library.Items.Find(w => w.Source == "default" && w.CanPlay && !w.RequiresWebConsent &&
                Path.GetFileName(Path.GetDirectoryName(w.Project)) == "neon_sunset");
            Check(scene != null && EngineWindow.Running(library.Engine) != 0,
                "Start Wallpaper Engine with its built-in Neon Sunset scene installed.");
            var targets = Targets.List().Where(w => Desktop.Contains(w.App) && Targets.CanMask(w)).ToArray();
            Check(Desktop.All(app => targets.Any(w => w.App == app)), "Open all three verified desktop clients.");

            // Exercise concurrent masks even for mutually covering windows.
            var settings = new Preferences { Resolution = 1280, SleepWhenHidden = false };
            foreach (var app in Desktop)
            {
                var p = settings.Profiles[app];
                p.Project = scene.Project;
                p.Enabled = p.BaseAllowed = p.BaseMode = true;
                p.DarkBase = app == "codex";
                p.PanelOpacity = 20;
            }

            var foreground = GetForegroundWindow();
            var restored = new List<TargetWindow>();
            try
            {
                foreach (var w in targets)
                    if (Targets.Alive(w) && IsIconic(w.Handle) && ShowWindowAsync(w.Handle, 4)) // SW_SHOWNOACTIVATE
                        restored.Add(w);
                var opening = Stopwatch.StartNew();
                do { PlaybackTests.Pump(80); }
                while (opening.ElapsedMilliseconds < 3000 && restored.Any(w => Targets.Alive(w) && IsIconic(w.Handle)));
                Check(GetForegroundWindow() == foreground, "Restoring windows changed focus.");
                var shown = targets.Where(w => Targets.Alive(w) && Overlay.HiddenReason(w.Handle, false).Length == 0).ToArray();
                Check(Desktop.All(app => shown.Any(w => w.App == app)), "A client has no visible window.");

                using (var manager = new BackdropManager(settings))
                {
                    manager.Catalog(library);
                    Wait(manager, foreground, () => Shared(manager, shown.Length), "Three-client background startup", 18000);
                    Check(manager.BaseCount >= 3 && manager.BaseFrames >= manager.BaseCount &&
                        manager.Count["terminal"] == 0, "Unexpected background targets.");
                    int frames = manager.BaseFrames;
                    Wait(manager, foreground, () => Shared(manager, shown.Length) && manager.BaseFrames > frames,
                        "Background frames did not advance.");

                    var claude = settings.Profiles["claude"];
                    claude.BaseRegions=true;
                    claude.FastBase=true;
                    claude.PanelOpacity = 100;
                    manager.Reconcile();
                    Check(manager.WantsFastBase && Shared(manager,shown.Length),
                        "remaining regions should keep the shared background active");
                    CheckFastBase(manager,foreground);
                    claude.SidePercent=0;
                    claude.TopPercent=0;
                    claude.BottomPercent=0;
                    manager.Reconcile();
                    int remaining = shown.Count(w => w.App != "claude");
                    Check(!manager.WantsFastBase && Shared(manager, remaining) && !manager.Retiring,
                        "Opaque panels must release only Claude and its high rate timer.");
                    claude.BaseRegions=false;
                    claude.FastBase=false;
                    claude.PanelOpacity = 20;
                    manager.Reconcile();
                    Wait(manager, foreground, () => Shared(manager, shown.Length), "Restoring Claude background.");

                    // Revoke permission without changing BaseMode. The next sync must drop the masks.
                    settings.Profiles["codex"].BaseAllowed = false;
                    manager.Sync();
                    Check(manager.BaseCount == shown.Count(w => w.App != "codex") && manager.GpuSources == 1,
                        "Revoking Codex permission affected another client.");
                    foreach (var app in Desktop) settings.Profiles[app].BaseAllowed = false;
                    manager.Sync();
                    Check(!manager.HasBase && manager.BaseCount == 0 && manager.BaseFrames == 0 && manager.GpuSources == 0,
                        "Revoked permission left a background mask or GPU source active.");

                    settings.Paused = true;
                    manager.Reconcile();
                    Wait(manager, foreground, () => !manager.Busy && !manager.Retiring && manager.RendererCount == 0 &&
                        manager.VisibleCount == 0 && manager.GpuSources == 0 && !manager.HasBase, "Background cleanup.");
                }
            }
            finally
            {
                foreach (var w in restored)
                    if (Targets.Alive(w) && GetForegroundWindow() != w.Handle && !IsIconic(w.Handle))
                        ShowWindowAsync(w.Handle, 7); // SW_SHOWMINNOACTIVE
                var closing = Stopwatch.StartNew();
                while (closing.ElapsedMilliseconds < 1500 && restored.Any(w => Targets.Alive(w) && !IsIconic(w.Handle)))
                    PlaybackTests.Pump(30);
            }
            Check(restored.All(w => !Targets.Alive(w) || IsIconic(w.Handle)), "A previously minimized window remained open.");
            Check(GetForegroundWindow() == foreground, "Background test changed focus.");
        }

        private static void CheckFastBase(BackdropManager manager, IntPtr foreground)
        {
            int frames = manager.GpuFrames, draws = manager.BaseFrames, ticks=0;
            var clock = Stopwatch.StartNew();
            var loop = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval=TimeSpan.FromSeconds(3) };
            timer.Tick += (s,e) => { timer.Stop(); loop.Continue=false; };
            using (var pulse = new BasePulse(Dispatcher.CurrentDispatcher, () =>
            {
                ticks++;
                manager.Sync();
            }))
            {
                timer.Start();
                try { Dispatcher.PushFrame(loop); }
                finally { timer.Stop(); }
            }
            clock.Stop();
            double time=clock.Elapsed.TotalSeconds;
            Console.WriteLine("  Live base clock {0:F1} Hz, shared wallpaper {1:F1} fps, {2} targets",
                ticks/time, (manager.GpuFrames-frames)/time, manager.BaseCount);
            Check(ticks>1 && manager.GpuFrames>frames && manager.BaseFrames>draws &&
                manager.Warning==null && GetForegroundWindow()==foreground,
                "live region playback did not progress");
            int stopped=ticks;
            PlaybackTests.Pump(100);
            Check(ticks==stopped,"high rate timer retained a callback");
        }

        private static bool Shared(BackdropManager manager, int count)
        {
            return !manager.Busy && manager.RendererCount == 1 && manager.GpuSources == 1 &&
                manager.BaseCount == count && manager.VisibleCount == count;
        }

        private static void Wait(BackdropManager manager, IntPtr foreground, Func<bool> ready, string stage, int timeout = 6000)
        {
            var clock = Stopwatch.StartNew();
            long nextPoll = 0;
            do
            {
                PlaybackTests.Pump(25);
                Check(GetForegroundWindow() == foreground, "Unexpected foreground change.");
                if (clock.ElapsedMilliseconds >= nextPoll)
                {
                    manager.Reconcile();
                    nextPoll = clock.ElapsedMilliseconds + (manager.Busy || manager.Retiring ? 160 : 900);
                }
                else manager.Sync();
                Check(manager.Warning == null, stage);
                if (ready()) return;
            } while (clock.ElapsedMilliseconds < timeout);
            throw new TimeoutException("Base client test: " + stage);
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Base client test: " + message);
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    }
}
