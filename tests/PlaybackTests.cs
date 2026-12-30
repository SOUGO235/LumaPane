using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LumaPane.Tests
{
    // Opt-in. Only uses our own generated silent test sources and an included WE scene.
    internal static class PlaybackTests
    {
        sealed class Calibration : Form
        {
            internal bool InkPatches;
            internal bool Dark;

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!InkPatches) return;
                using (var ink = new SolidBrush(Dark ? Color.White : Color.FromArgb(31, 35, 40)))
                    for (int i = 0; i < 18; i++)
                    {
                        var p = SamplePoint(i, true);
                        e.Graphics.FillRectangle(ink, p.X - 2, p.Y - 2, 5, 5);
                    }
            }

            internal Calibration()
            {
                Text = "LumaPane · playback test";
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                FormBorderStyle = FormBorderStyle.None;
                BackColor = Color.FromArgb(5, 5, 5);
                Bounds = new Rectangle(212, 180, 224, 126);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; }
            }
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Playback: " + message);
        }

        internal static void Pump(int ms)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(6); } while (watch.ElapsedMilliseconds < ms);
            DwmFlush();
        }

        private static Point SamplePoint(int i, bool ink)
        {
            return new Point(18 + 35 * (i % 6) + (ink ? 5 : 0), 24 + 40 * (i / 6));
        }

        // WindowFromPoint deliberately ignores click-through overlays. Reject any
        // window covering a sample point except this test's own compositor.
        // Only window bounds and visibility are inspected here.
        private static bool ClearStack(IntPtr fixture, Overlay allowed, Point[] points)
        {
            var seen = new HashSet<IntPtr>();
            for (IntPtr h = GetWindow(fixture, 3); h != IntPtr.Zero; h = GetWindow(h, 3))
            {
                if (!seen.Add(h)) return false;
                if ((allowed != null && h == allowed.Handle) || !IsWindowVisible(h) || IsIconic(h)) continue;
                Bounds r;
                if (!GetWindowRect(h, out r)) return false;
                var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                if (!points.Any(bounds.Contains)) continue;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked == 0) return false;
            }
            return true;
        }

        private static int[] Sample(Calibration window, bool ink = false, Overlay allowed = null)
        {
            Require(window.IsHandleCreated && window.Visible && !window.IsDisposed &&
                window.WindowState != FormWindowState.Minimized, "missing calibration window");
            IntPtr fixture = window.Handle;
            var local = Enumerable.Range(0, 18).Select(i => SamplePoint(i, ink)).ToArray();
            Require(local.All(window.ClientRectangle.Contains), "sample outside calibration window");
            var points = Array.ConvertAll(local, window.PointToScreen);
            // Let a transient obstruction disappear before opening the screen DC.
            var waiting = Stopwatch.StartNew();
            while (!ClearStack(fixture, allowed, points))
            {
                Require(waiting.ElapsedMilliseconds < 1500, "calibration chart covered");
                Pump(35);
            }
            var values = new int[points.Length];
            IntPtr dc = GetDC(IntPtr.Zero);
            Require(dc != IntPtr.Zero, "cannot sample calibration fixture");
            try
            {
                for (int i = 0; i < points.Length; ++i)
                {
                    Point p = points[i];
                    Require(window.PointToScreen(local[i]) == p && WindowFromPoint(p) == fixture, "calibration window obscured");
                    int pixel = GetPixel(dc, p.X, p.Y);
                    Require(WindowFromPoint(p) == fixture && window.PointToScreen(local[i]) == p,
                        "calibration window changed while sampling");
                    Require(pixel != -1, "cannot sample fixture pixel");
                    values[i] = pixel;
                }
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            Require(ClearStack(fixture, allowed, points), "calibration chart covered while sampling");
            return values;
        }

        private static double Linear(int channel)
        {
            double c = (channel & 255) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        private static double Luminance(int rgb)
        {
            // GetPixel returns COLORREF, with red in the low byte.
            return 0.2126 * Linear(rgb) + 0.7152 * Linear(rgb >> 8) + 0.0722 * Linear(rgb >> 16);
        }

        private static double LightReading(Calibration target, int[] baseline, int strength, Overlay allowed)
        {
            var paper = Sample(target, false, allowed);
            var ink = Sample(target, true, allowed);
            double difference = 0;
            var contrast = new List<double>();
            for (int i = 0; i < paper.Length; i++)
            {
                for (int shift = 0; shift < 24; shift += 8)
                    difference += Math.Abs(((paper[i] >> shift) & 255) - ((baseline[i] >> shift) & 255));
                double a = Luminance(paper[i]), b = Luminance(ink[i]);
                contrast.Add((Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05));
            }
            difference /= paper.Length * 3;
            Console.WriteLine("  Neon Sunset on light background {0}%: mean absolute RGB change {1:F1}/255, " +
                "nearby ink contrast mean {2:F2}:1, min {3:F2}:1 ({4} pairs)",
                strength, difference, contrast.Average(), contrast.Min(), paper.Length);
            return difference;
        }

        private static void CheckLight(Calibration target, Overlay overlay)
        {
            Color original = target.BackColor;
            try
            {
                overlay.Hide();
                target.InkPatches = true;
                target.BackColor = Color.FromArgb(248, 249, 251);
                target.Refresh();
                Pump(150);
                var baseline = Sample(target);
                Require(baseline.All(c => Luminance(c) > 0.8), "missing light background");
                LightReading(target, baseline, 0, overlay);
                overlay.Sync(18, "stretch", false);
                Pump(225);
                double low = LightReading(target, baseline, 18, overlay);
                overlay.Sync(36, "stretch", false);
                Pump(225);
                double high = LightReading(target, baseline, 36, overlay);
                Console.WriteLine("  Neon Sunset 18% to 36%: additional mean RGB change {0:F1}/255", high - low);
                // Adjacent ink patches indicate local contrast, not a text accessibility guarantee.
                Require(low > 1 && high > low + 1, "light background strength did not visibly increase");
                overlay.Sync(52, "stretch", false);
                Pump(225);
                double rich = LightReading(target, baseline, 52, overlay);
                Require(rich > high + 1, "52% preset did not visibly increase the wallpaper");
            }
            finally
            {
                overlay.Hide();
                target.InkPatches = false;
                target.BackColor = original;
                target.Refresh();
                Pump(100);
            }
        }

        private static void CheckSource(Calibration target, IntPtr source, string kind, bool light = false)
        {
            using (var overlay = new Overlay(target.Handle, source))
            {
                overlay.Sync(100, "stretch", false);
                Require(overlay.Visible, "cannot show " + kind);
                Pump(kind == "still" ? 300 : 1300);
                var initial = Sample(target, false, overlay);
                Pump(375);
                var next = Sample(target, false, overlay);
                int changed = initial.Zip(next, (a, b) => a != b).Count(v => v);
                Console.WriteLine("  {0}: unique samples {1}, changed samples {2}/18", kind, initial.Distinct().Count(), changed);
                if (kind == "still") Require(initial.All(v => (v & 255) > 234 && (v >> 16 & 255) < 20), "static preview color");
                else
                {
                    if (kind == "web") Require(initial.All(v => (v & 255) > 205), "unmodified web property");
                    if (kind == "preset") Require(initial.All(v => (v & 255) < 15 && (v >> 8 & 255) > 205), "directed web preset");
                    Require(changed > 0, kind + " renderer did not animate");
                }
                if (light) CheckLight(target, overlay);
            }
        }

        private static void Live(Calibration target, string engine, Wallpaper item, bool light = false)
        {
            Require(item != null && item.CanPlay, "fixture not recognized");
            string name;
            using (var source = EngineWindow.Open(engine, item, 1280, true))
            {
                name = source.Name;
                Require(source.Alive, "missing renderer");
                source.Park(false);
                CheckSource(target, source.Handle, item.Kind, light);
            }
            Require(FindWindow(null, name) == IntPtr.Zero, "named window leaked");
        }

        private static void PreviewOnly(Calibration target, Library library, Wallpaper item)
        {
            var settings = new Preferences { Resolution = 1280 };
            var test = new Library { Engine = library.Engine };
            test.Items.Add(item);
            using (var manager = new BackdropManager(settings))
            using (var pane = new Overlay.Inset())
            {
                manager.Catalog(test);
                bool blocked = false;
                try { manager.Preview(item); } catch (InvalidOperationException) { blocked = true; }
                Require(blocked && manager.RendererCount == 0, "web preview needs consent");
                manager.Accept(item);
                manager.Preview(item);
                var time = Stopwatch.StartNew();
                while (manager.Busy && time.ElapsedMilliseconds < 11000) { Pump(120); manager.Reconcile(); }
                Require(manager.PreviewFrame != IntPtr.Zero && manager.RendererCount == 1, "single preview renderer");
                var view = target.ClientRectangle;
                pane.Draw(target.Handle, manager.PreviewFrame, view, view, 100, "cover");
                Pump(1300);
                var all = Sample(target);
                Require(all.All(v => (v & 255) > 215), "full in-window live preview");
                var slice = new Rectangle(0, 0, view.Width / 2, view.Height);
                pane.Draw(target.Handle, manager.PreviewFrame, view, slice, 100, "cover");
                Pump(350);
                var half = Sample(target);
                Require(half.Where((v, i) => i % 6 < 3).All(v => (v & 255) > 215) &&
                    half.Where((v, i) => i % 6 >= 3).All(v => (v & 255) < 20), "preview must clip to viewport");
                pane.Draw(target.Handle, manager.PreviewFrame, view, view, 18, "cover");
                Pump(175);
                var faint = Sample(target);
                Require(faint.All(v => (v & 255) >= 35 && (v & 255) < 70), "preview strength");
                pane.Dispose();
                manager.Preview(null);
                Require(manager.RendererCount == 0 && manager.PreviewFrame == IntPtr.Zero &&
                    settings.Profiles.Values.All(p => !p.Enabled), "no app setting or source left after preview");
                Console.WriteLine("  Live preview: consent, playback, clipped viewport, 18% strength and cleanup OK");
            }
        }

        private static void Step(LightLayer source, Overlay output, int opacity, int ms)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                if (source != null) source.Advance();
                if (output != null) output.Sync(100 - opacity, "stretch", false);
                Pump(18);
            }
            while (timer.ElapsedMilliseconds < ms);
        }

        private static double Distance(int[] a, int[] b)
        {
            return a.Zip(b, (x, y) => Math.Abs((x & 255) - (y & 255)) +
                Math.Abs((x >> 8 & 255) - (y >> 8 & 255)) + Math.Abs((x >> 16 & 255) - (y >> 16 & 255))).Average() / 3;
        }

        private static void SetChart(Calibration fixture, Overlay output, Profile mode, bool dark)
        {
            output.Hide();
            mode.DarkBase = fixture.Dark = dark;
            fixture.BackColor = dark ? Color.FromArgb(24, 25, 27) : Color.FromArgb(248, 249, 251);
            fixture.Refresh();
            Pump(160);
        }

        // Virtual Stopwatch ticks, no GPU, timer, wall-clock assertions or sleeps.
        internal static void FrameTiming()
        {
            long second=Stopwatch.Frequency, retry=second*2/1000, idle=second/20;
            foreach (int fps in new[] { 15,24,30,45,60 })
            {
                var schedule=new FramePacer.Schedule();
                long now=second, step=second/fps;
                schedule.Begin(fps,now);
                Require(schedule.Delay(true,now)==retry, "first capture retry");
                now+=second;
                schedule.Begin(fps,now);
                Require(schedule.Delay(true,now)==retry, "slow startup triggered idle backoff");
                schedule.Begin(fps,now+retry);
                Require(schedule.Delay(false,now+retry)==step-retry, "retry moved the frame deadline");

                // Successive live frames keep the selected deadline.
                for (int i=0; i<6; ++i)
                {
                    now+=step;
                    schedule.Begin(fps,now);
                    Require(schedule.Delay(false,now)==step, "live frame drift");
                }
                now+=step;
                schedule.Begin(fps,now);
                Require(schedule.Delay(true,now)==retry, "premature idle wait");
                now+=second/4;
                for (int i=0; i<20; ++i)
                {
                    schedule.Begin(fps,now);
                    Require(schedule.Delay(true,now)==idle, "idle wait reset on a missed deadline");
                    now+=idle;
                }
                schedule.Begin(fps,now);
                Require(schedule.Delay(false,now)==step, "backlog on resume");
                now+=step;
                schedule.Begin(fps,now);
                Require(schedule.Delay(true,now)==retry, "idle state survived a resumed frame");
                now+=second/4;
                int next=fps==60 ? 15 : 60;
                schedule.Begin(next,now);
                Require(schedule.Delay(true,now)==retry, "rate switch kept an idle wait");
                now+=second/4;
                schedule.Reset();
                schedule.Begin(next,now);
                Require(schedule.Delay(true,now)==retry, "interrupted wait did not reset");
            }

            // A 15 fps source polled at 60 fps is live even though most reads miss.
            var slow=new FramePacer.Schedule();
            long time=second, nextFrame=time;
            for (int frame=0; frame<16; ++frame)
            {
                while (time<nextFrame)
                {
                    slow.Begin(60,time);
                    long wait=slow.Delay(true,time);
                    Require(wait>0 && wait<=second/100, "slow source entered idle mode");
                    time+=wait;
                }
                slow.Begin(60,time);
                time+=slow.Delay(false,time);
                nextFrame+=second/15;
            }
        }

        private static ArraySegment<byte> WaitPacket(PageFrames reader)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 4000)
            {
                var next = reader.Next();
                if (next.Count != 0)
                {
                    Require(next.Count > 4 && next.Array[next.Offset] == 255 && next.Array[next.Offset+1] == 216 &&
                        next.Array[next.Offset+next.Count-2] == 255 && next.Array[next.Offset+next.Count-1] == 217,
                        "partial JPEG packet");
                    return next;
                }
                Pump(15);
            }
            throw new InvalidOperationException("Playback: page encoder timeout");
        }

        // Only the dedicated test wallpaper is encoded. Neither a desktop nor
        // a client window is accepted by the encoder.
        private static void SharedFrames(EngineWindow live)
        {
            using (var peer = new PageFrames(live, 15))
            {
                using (var first = new PageFrames(live, 60))
                {
                    Require(peer.SharesStream(first), "duplicated wallpaper encoder");
                    var one = WaitPacket(first);
                    var two = WaitPacket(peer);
                    Require(!ReferenceEquals(one.Array, two.Array) && peer.Received >= first.Received &&
                        (peer.Received != first.Received || one.SequenceEqual(two)),
                        "second page failed to receive its own latest frame");
                    var copy = two.ToArray();
                    long previous = first.Received;
                    for (int i=0; i<5; ++i)
                    {
                        WaitPacket(first);
                        Require(first.Received > previous, "duplicate wallpaper packet");
                        previous = first.Received;
                    }
                    Require(two.SequenceEqual(copy), "producer overwrote a slow consumer's data");
                    WaitPacket(peer);
                    Require(peer.Received>=previous, "a delayed client replayed queued wallpaper frames");
                    first.SetRate(15);
                    peer.SetRate(45);
                    WaitPacket(peer);
                    WaitPacket(first);
                }
                WaitPacket(peer);
                using (var other = new PageFrames(live))
                {
                    Require(other.SharesStream(peer), "late join duplicated the encoder");
                    Require(WaitPacket(other).Count>0 && other.Received>=peer.Received, "late join stale frame");
                }
            }
            Require(live.Alive, "page streams closed the wallpaper renderer");
            Console.WriteLine("  Shared page frames: mixed caps, latest only, rate switch and late join OK");
        }

        internal static void Modes()
        {
            FrameTiming();
            var library = Library.Scan(null, null);
            var project = library.Items.Find(x => x.Source == "default" &&
                Path.GetFileName(Path.GetDirectoryName(x.Project)) == "neon_sunset");
            Require(project != null, "need the built-in Neon Sunset scene");
            int previous = 0;
            for (int i = 0; i <= 100; i++)
            {
                var current = LightTone.Weight(i);
                Require(current >= previous && current <= 100, "monotonic light control");
                previous = current;
            }
            var gpu = new LightDevice();
            using (var fixture = new Calibration { InkPatches = true, BackColor = Color.FromArgb(248, 249, 251) })
            {
                fixture.Show();
                OverlayTests.PlaceFixture(fixture);
                fixture.Refresh();
                Pump(240);
                Sample(fixture); // Abort before starting a renderer if the test chart is obscured.
                using (var live = EngineWindow.Open(library.Engine, project, 1280, false))
                using (var layer = new LightLayer(gpu, live, null))
                {
                    Step(layer, null, 0, 1150);
                    Require(layer.Ready && layer.Frames > 1, "no animated wallpaper texture");
                    SharedFrames(live);
                    var mode = new Profile { BaseAllowed = true, BaseMode = true };
                    using (var output = new Overlay(fixture.Handle, live.Handle, true))
                    {
                        output.UseBase(new BaseView(output.Handle, fixture, mode, layer));
                        // Exercise animation separately. Advance copies each new wallpaper
                        // frame into the same GPU texture, even if its pointer is unchanged.
                        mode.PanelOpacity = 0;
                        foreach (bool dark in new[] { false, true })
                        {
                            SetChart(fixture, output, mode, dark);
                            int start = output.BaseFrames;
                            Step(layer, output, 0, 650);
                            Require(output.BaseFrames > start + 2, "background animation stalled");
                        }

                        // Keep that last texture for every reading. Pumping the compositor
                        // and refreshing the chart mask do not advance the wallpaper.
                        int frame = layer.Frames;
                        SetChart(fixture, output, mode, false);
                        var original = Sample(fixture);
                        layer.Enhance();
                        using (var transformed = new Overlay(fixture.Handle, layer.Handle, true))
                        {
                            foreach (int strength in new[] { 18, 36, 52 })
                            {
                                transformed.Sync(LightTone.Weight(strength), "stretch", false);
                                Pump(300);
                                Console.Write("  Light enhancement: ");
                                Require(LightReading(fixture, original, strength, transformed) > 5, "enhanced wallpaper wasn't visible");
                            }
                        }
                        layer.DropSurface();
                        Pump(100);
                        foreach (bool dark in new[] { false, true })
                        {
                            SetChart(fixture, output, mode, dark);
                            var paper = Sample(fixture);
                            var ink = Sample(fixture, true);
                            double first = 0;
                            foreach (int opacity in new[] { 0, 20, 45, 100 })
                            {
                                mode.PanelOpacity = opacity;
                                Step(null, output, opacity, opacity == 0 ? 650 : 285);
                                Require(layer.Frames == frame, "wallpaper advanced during opacity comparison");
                                var paperShift = Distance(paper, Sample(fixture, false, output));
                                var inkShift = Distance(ink, Sample(fixture, true, output));
                                Console.WriteLine("  {0} panel {1}%: paper shift {2:F1}, ink shift {3:F1}, GPU draws {4}",
                                    dark ? "Dark" : "Light", opacity, paperShift, inkShift, output.BaseFrames);
                                Require(inkShift < 3.0, "background painted over foreground ink");
                                if (opacity == 0) first = paperShift;
                                if (opacity == 100) Require(paperShift <= 2 && !output.Visible, "opaque background changed");
                                else Require(output.Presented && paperShift > 2, "background not presented");
                                if (opacity == 45) Require(paperShift < first * .89, "panel opacity did not attenuate wallpaper");
                            }
                        }
                    }
                }
                Require(gpu.Users == 0, "GPU resources retained");
                using (var still = new StillWindow(project))
                using (var single = new LightLayer(gpu, null, still))
                {
                    single.Enhance(); single.Enhance();
                    Require(single.Ready && single.Frames == 1 && single.Handle != IntPtr.Zero, "static upload once");
                }
                Require(gpu.Users == 0, "static resources retained");
            }
        }

        public static void Run(string video)
        {
            var library = Library.Scan(null, null);
            Require(EngineWindow.Running(library.Engine) > 0, "start Wallpaper Engine before live tests");
            var root = Path.Combine(Path.GetTempPath(), "LumaPane calibration " + Guid.NewGuid().ToString("N"));
            var web = Directory.CreateDirectory(Path.Combine(root, "930000001")).FullName;
            var preset = Directory.CreateDirectory(Path.Combine(root, "930000002")).FullName;
            var movie = Directory.CreateDirectory(Path.Combine(root, "930000003")).FullName;
            try
            {
                File.WriteAllText(Path.Combine(web, "project.json"),
                    @"{""type"":""web"",""title"":""LumaPane fixture"",""file"":""index.html"",""preview"":""cover.png"",""general"":{""properties"":{""green"":{""type"":""bool"",""text"":""Green"",""value"":false}}}}");
                File.WriteAllText(Path.Combine(web, "index.html"),
                    @"<!doctype html><body><script>
                    let green=false;
                    window.wallpaperPropertyListener={applyUserProperties:p=>{if(p.green)green=!!p.green.value;}};
                    function paint(){let n=Math.round(120+100*Math.sin(performance.now()/200));
                    document.body.style.background='rgb('+(green?'0,242,':'242,0,')+n+')';requestAnimationFrame(paint);}
                    paint();</script></body>");
                File.WriteAllText(Path.Combine(preset, "project.json"),
                    @"{""dependency"":""930000001"",""title"":""LumaPane test preset"",""preset"":{""green"":true}}");
                using (var cover = new Bitmap(240, 132))
                {
                    using (var g = Graphics.FromImage(cover)) g.Clear(Color.Red);
                    cover.Save(Path.Combine(web, "cover.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                string webJson = Path.Combine(web, "project.json");
                string presetJson = Path.Combine(preset, "project.json");
                var item = Library.Inspect(webJson, "custom");
                using (var fixture = new Calibration())
                {
                    fixture.Show();
                    OverlayTests.PlaceFixture(fixture);
                    Pump(100);
                    using (var still = new StillWindow(item))
                    {
                        still.Show();
                        still.Refresh();
                        Pump(100);
                        CheckSource(fixture, still.Handle, "still");
                    }
                    var builtIn = library.Items.Find(x => x.Source == "default" &&
                        Path.GetFileName(Path.GetDirectoryName(x.Project)) == "neon_sunset");
                    if (builtIn != null) Live(fixture, library.Engine, builtIn, true);
                    else Console.WriteLine("  SKIP: built-in neon_sunset is absent.");
                    Live(fixture, library.Engine, item);
                    PreviewOnly(fixture, library, item);
                    Live(fixture, library.Engine, Library.Inspect(presetJson, "custom", webJson));
                    if (video != null)
                    {
                        File.WriteAllText(Path.Combine(movie, "project.json"),
                            @"{""type"":""video"",""title"":""Test clip"",""file"":""silent.mp4""}");
                        File.Copy(video, Path.Combine(movie, "silent.mp4"));
                        Live(fixture, library.Engine, Library.Inspect(movie, "custom"));
                    }
                    else Console.WriteLine("  SKIP: silent video not generated (ffmpeg optional).");
                }
            }
            finally { Directory.Delete(root, true); }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [StructLayout(LayoutKind.Sequential)] private struct Bounds { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out int value, int bytes);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc, int x, int y);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
    }
}
