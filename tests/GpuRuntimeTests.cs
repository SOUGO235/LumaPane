using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaPane.Tests
{
    // Opt-in against an already running WE. Only our silent, temporary web
    // project is catalogued. The only images decoded are its in-memory JPEGs.
    internal static class GpuRuntimeTests
    {
        private const string Popout = "WPEOverlappedWallpaper";

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("GPU runtime: " + reason);
        }

        private static EngineWindow.Server RunningEngine()
        {
            foreach (var name in new[] { "wallpaper64", "wallpaper32" })
            {
                var processes = Process.GetProcessesByName(name);
                try
                {
                    foreach (var process in processes)
                    {
                        var candidate = EngineWindow.Describe(process.Id, null);
                        if (candidate == null) continue;
                        var server = EngineWindow.Detect(candidate.Path);
                        if (server != null && EngineWindow.TrustedEngine(server.Path)) return server;
                    }
                }
                finally { foreach (var process in processes) process.Dispose(); }
            }
            throw new InvalidOperationException("Start Wallpaper Engine before the GPU runtime test.");
        }

        // Also account for cancelled openings that never became PreviewLiveForTest.
        // Inspect only the class and owning PID. Never close a window by enumeration.
        private static HashSet<IntPtr> Popouts(int pid)
        {
            var found = new HashSet<IntPtr>();
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, Popout, null)) != IntPtr.Zero)
            {
                int owner;
                if (GetWindowThreadProcessId(h, out owner) != 0 && owner == pid)
                    Require(found.Add(h), "pop-out order changed during enumeration");
            }
            return found;
        }

        private static void Refresh(BackdropManager manager)
        {
            manager.Reconcile();
            Require(manager.PreviewError == null, manager.PreviewError);
            Require(manager.Warning == null, manager.Warning);
            Require(manager.RendererCount <= 1, "multiple web renderers in the preview pool");
        }

        private static EngineWindow WaitFor(BackdropManager manager, int width)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                Refresh(manager);
                var live = manager.PreviewLiveForTest;
                if (!manager.Busy && !manager.Retiring)
                {
                    if (width == 0 && live == null && manager.RendererCount == 0 &&
                        manager.PreviewFrame == IntPtr.Zero && !manager.HasLiveDemand) return null;
                    Rectangle area;
                    if (width > 0 && manager.EffectiveWidth == width && manager.RendererCount == 1 &&
                        live != null && live.Alive && manager.PreviewFrame == live.Handle &&
                        GetClientRect(live.Handle, out area) && area.Width == width && area.Height == width * 9 / 16)
                        return live;
                }
                Thread.Sleep(100);
            } while (timer.ElapsedMilliseconds < 18000);
            throw new TimeoutException("GPU runtime: preview did not settle at width " + width);
        }

        private static void CheckFrames(EngineWindow source, int width)
        {
            int output = width == 3840 ? 3840 : 1280;
            int count = 0, changes = 0, blue = -1;
            var timer = Stopwatch.StartNew();
            using (var stop = new ManualResetEvent(false))
            using (var frames = new PageFrames(source, 30))
            {
                while ((count < 30 || changes < 3) && timer.ElapsedMilliseconds < 8500)
                {
                    frames.Wait(stop, 100);
                    var packet = frames.Next();
                    if (packet.Count == 0) continue;
                    Require(packet.Count <= PageJpeg.MaxBytes, "oversize page frame");
                    if (count++ % 5 != 0) continue;
                    // Distinguish a healthy web renderer from repeated captures
                    // of a frozen surface. Skip the black CEF startup frames.
                    using (var data = new MemoryStream(packet.Array, packet.Offset, packet.Count, false))
                    using (var image = (Bitmap)Image.FromStream(data))
                    {
                        Require(image.Width == output && image.Height == output * 9 / 16, "wrong page size");
                        var pixel = image.GetPixel(output / 2, image.Height / 2);
                        if (pixel.R < pixel.G + 80) continue;
                        if (blue >= 0 && Math.Abs(pixel.B - blue) > 10) ++changes;
                        blue = pixel.B;
                    }
                }
            }
            Console.WriteLine("  WE {0}x{1}, page {2}x{3}: {4} frames, {5} color changes in {6} ms",
                width, width * 9 / 16, output, output * 9 / 16, count, changes, timer.ElapsedMilliseconds);
            Require(source.Alive && count >= 30 && changes >= 3, "page stalled at width " + width);
        }

        internal static void Run()
        {
            var engine = RunningEngine();
            var existing = Popouts(engine.Id);
            var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "LumaPane GPU " + Guid.NewGuid().ToString("N"))).FullName;
            string project = Path.Combine(root, "project.json"), html = Path.Combine(root, "index.html");
            try
            {
                File.WriteAllText(project, @"{""type"":""web"",""title"":""LumaPane GPU test"",""file"":""index.html""}");
                File.WriteAllText(html, @"<!doctype html><meta charset=utf-8><body><script>
                    let b=0; setInterval(()=>{b=(b+47)%199;
                    document.body.style.background='rgb(232,40,'+b+')';},40);</script></body>");
                var item = Library.Inspect(project, "custom");
                Require(item != null && item.CanPlay && item.RequiresWebConsent, "invalid local web fixture");
                var library = new Library { Engine = engine.Path };
                library.Items.Add(item);
                var settings = new Preferences { Resolution = 3840, AutoBalance = false };
                using (var manager = new BackdropManager(settings))
                {
                    manager.Catalog(library);
                    manager.Accept(item);
                    manager.Preview(item);
                    EngineWindow previous = null;
                    foreach (int width in new[] { 3840, 1920, 2560, 3840, 3840 })
                    {
                        // The final pass interrupts several openings without
                        // waiting for them. The last request must win.
                        if (previous != null && settings.Resolution == width)
                            foreach (int rapid in new[] { 1920, 3840, 2560, 1920 })
                            {
                                settings.Resolution = rapid;
                                Refresh(manager);
                            }
                        settings.Resolution = width;
                        var live = WaitFor(manager, width);
                        if (previous != null)
                            Require(!previous.Alive && FindWindow(Popout, previous.Name) == IntPtr.Zero,
                                "previous named pop-out survived a resolution change");
                        var active = Popouts(engine.Id);
                        active.ExceptWith(existing);
                        Require(active.SetEquals(new[] { live.Handle }), "unexpected pop-out after switch");
                        CheckFrames(live, width);
                        previous = live;
                    }
                    manager.Preview(null);
                    WaitFor(manager, 0);
                    Require(!previous.Alive && FindWindow(Popout, previous.Name) == IntPtr.Zero,
                        "last named pop-out survived preview close");
                }
                Require(engine.IsCurrent() && EngineWindow.WaitForLateCleanup(TimeSpan.Zero) &&
                    Popouts(engine.Id).SetEquals(existing), "engine changed or a pop-out was left behind");
                Console.WriteLine("  Rapid resolution changes and preview cleanup passed.");
            }
            finally
            {
                File.Delete(html);
                File.Delete(project);
                Directory.Delete(root);
            }
        }

        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out Rectangle area);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    }
}
