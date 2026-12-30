using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LumaPane.Tests
{
    // Explicit opt-in only. No chat contents, titles, screenshots or profile changes.
    internal static class ClientTests
    {
        internal static void Run()
        {
            var library = Library.Scan(null, null);
            var item = library.Items.Find(x => x.Source == "default" &&
                Path.GetFileName(Path.GetDirectoryName(x.Project)) == "neon_sunset");
            if (item == null) throw new InvalidOperationException("Install the WE built-in Neon Sunset scene first.");
            // This suite inspects every HWND, including fully covered clients.
            var settings = new Preferences { Resolution = 1280, SleepWhenHidden = false };
            var desktop = new[] { "claude", "antigravity", "codex" };
            var windows = Targets.List();
            if (!desktop.All(id => windows.Any(w => w.App == id)))
                throw new InvalidOperationException("Open all three desktop clients before running this test.");
            var minimized = windows.Where(w => IsIconic(w.Handle) && w.App != "terminal").ToArray();
            int myPid = Process.GetCurrentProcess().Id;
            var foreground = GetForegroundWindow();
            using (var manager = new BackdropManager(settings))
            {
                try
                {
                    foreach (var target in minimized) ShowWindowAsync(target.Handle, 4);
                    PlaybackTests.Pump(800);
                    manager.Catalog(library);
                    foreach (var id in desktop) manager.Apply(id, item, false);
                    Wait(manager);
                    Check(manager.RendererCount == 1, "one shared pop-out");
                    manager.Preview(item);
                    Check(manager.RendererCount == 1 && manager.PreviewFrame != IntPtr.Zero, "preview reuses application source");
                    var shared = manager.PreviewFrame;
                    manager.Preview(new Wallpaper { Project = item.Project, Revision = item.Revision + "-stale", CanPlay = true });
                    Check(manager.PreviewError != null && manager.PreviewFrame == IntPtr.Zero && !manager.Busy &&
                        manager.RendererCount == 1, "reject a stale preview without disturbing the shared source");
                    manager.Preview(null);
                    Check(manager.RendererCount == 1 && manager.PreviewFrame == IntPtr.Zero, "closing preview preserves active background");
                    var surfaces = new Dictionary<TargetWindow, IntPtr>();
                    foreach (var id in desktop)
                    {
                        var matched = manager.Windows.Where(w => w.App == id).ToList();
                        Check(matched.Count > 0, "missing " + id);
                        foreach (var w in matched)
                        {
                            int pid;
                            IntPtr popup = GetWindow(w.Handle, 3);
                            GetWindowThreadProcessId(popup, out pid);
                            Check(myPid == pid && IsWindowVisible(popup), id + " overlay missing or out of order");
                            surfaces.Add(w, popup);
                            Check((GetWindowLong(popup, -20) & 0x080800a8) == 0x080800a0, id + " click-through flags");
                            Rect a, b;
                            Check(GetWindowRect(popup, out a) && GetWindowRect(w.Handle, out b) &&
                                a.Left >= b.Left && a.Top >= b.Top && a.Right <= b.Right && a.Bottom <= b.Bottom &&
                                a.Right - a.Left > 240 && a.Bottom - a.Top > 160, id + " bounds");
                            Console.WriteLine("  {0}: {1}x{2}, placement and input flags OK", id, a.Right - a.Left, a.Bottom - a.Top);
                        }
                    }
                    SharedOpacity(manager, settings, surfaces);
                    manager.Preview(item);
                    Check(manager.PreviewError == null && manager.PreviewFrame == shared, "same renderer after restoring opacity");
                    manager.Preview(null);
                    Check(GetForegroundWindow() == foreground, "unexpected focus change");
                    Check(manager.Count["terminal"] == 0, "terminal selected without consent");
                    var second = library.Items.Find(x => x.Source == "default" &&
                        Path.GetFileName(Path.GetDirectoryName(x.Project)) == "deep_space");
                    if (second != null)
                    {
                        manager.Apply("claude", second, false);
                        manager.Apply("antigravity", item, true);
                        Wait(manager);
                        Check(manager.RendererCount == 2 && manager.VisibleCount >= 3, "separate sources across clients");
                        Console.WriteLine("  Separate live sources and one static background OK");
                    }
                    settings.Paused = true;
                    manager.Reconcile();
                    Check(manager.RendererCount == 0 && manager.VisibleCount == 0, "pause cleanup");
                    settings.Paused = false;
                    manager.Reconcile();
                    Wait(manager);
                    Check(manager.VisibleCount >= 3, "resume");
                    Commands.Change(settings, 145);
                    manager.Reconcile();
                    Check(manager.RendererCount == 0 && manager.VisibleCount == 0, "clear cleanup");
                }
                finally
                {
                    foreach (var w in minimized)
                        if (Targets.Alive(w) && GetForegroundWindow() != w.Handle) ShowWindowAsync(w.Handle, 7);
                }
            }
        }
        private static void SharedOpacity(BackdropManager manager, Preferences settings, Dictionary<TargetWindow, IntPtr> surfaces)
        {
            // No preview is holding a reference. Only the other clients keep the renderer alive.
            var profile = settings.Profiles["claude"];
            int strength = profile.Strength, visible = manager.VisibleCount;
            profile.Strength = 0;
            manager.Reconcile();
            Check(!manager.Busy && !manager.Retiring && manager.RendererCount == 1 && profile.Enabled,
                "zero opacity preserves shared playback");
            foreach (var pair in surfaces)
            {
                if (pair.Key.App == "claude")
                    Check(!IsWindow(pair.Value), "zero opacity must release each Claude overlay");
                else
                    Check(IsWindowVisible(pair.Value) && GetWindow(pair.Key.Handle, 3) == pair.Value,
                        "unaffected overlay retained for " + pair.Key.App);
            }
            profile.Strength = strength;
            manager.Reconcile();
            Check(!manager.Busy && manager.RendererCount == 1 && manager.VisibleCount == visible,
                "restore zero-opacity overlays without restarting playback");
        }
        private static void Check(bool ok, string condition)
        {
            if (!ok) throw new InvalidOperationException("Client test failed: " + condition);
        }
        private static void Wait(BackdropManager manager)
        {
            var time = Stopwatch.StartNew();
            do
            {
                PlaybackTests.Pump(100);
                manager.Reconcile();
            } while (manager.Busy && time.ElapsedMilliseconds < 10000);
            PlaybackTests.Pump(400);
            manager.Sync();
            if (manager.VisibleCount < 3)
                Console.WriteLine(String.Join(" / ", manager.State.Select(s => s.Key + " " + s.Value)));
        }
        [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    }
}
