using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LumaPane.Tests
{
    internal static class OverlayInkTests
    {
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Overlay ink: " + reason);
        }

        private sealed class Chart : Form
        {
            internal Chart(Rectangle bounds, Color color)
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = bounds;
                BackColor = color;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; }
            }
            internal int Stroke = 40;
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (BackColor == Color.White)
                    e.Graphics.FillRectangle(Brushes.Black, Stroke, 12, 2, 90);
            }
        }

        private static void Pump(int ms)
        {
            var timer = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (timer.ElapsedMilliseconds < ms);
            Check(DwmFlush() == 0, "DWM unavailable");
        }

        // Only individual pixels from this process's disposable calibration chart.
        private static Color Swatch(Form chart, int x, int y)
        {
            Point pt = chart.PointToScreen(new Point(x, y));
            Check(WindowFromPoint(pt) == chart.Handle, "chart covered or mouse blocked");
            IntPtr dc = GetDC(IntPtr.Zero);
            Check(dc != IntPtr.Zero, "no display DC");
            int c;
            try { c = GetPixel(dc, pt.X, pt.Y); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            Check(c >= 0, "unavailable swatch");
            return Color.FromArgb(c & 255, (c >> 8) & 255, (c >> 16) & 255);
        }

        // No periodic polling here. Exercise the actual free-threaded WinRT
        // handler, including late callbacks across focus loss and revocation.
        private static void Arrival(Chart chart, Profile p, LightLayer wallpaper)
        {
            using (var sink = new Form { ShowInTaskbar = false })
            using (var view = new InkView(sink.Handle, chart, p, wallpaper.Gpu))
            {
                var owner = Thread.CurrentThread;
                int notifications = 0;
                Action draw = () =>
                {
                    Check(Thread.CurrentThread == owner, "capture used the wrong renderer");
                    ++notifications;
                    view.Draw(chart.Bounds, chart.Bounds, wallpaper);
                };
                foreach (bool protect in new[] { false, true })
                {
                    p.ProtectText = protect;
                    Check(view.Listen(draw), "FrameArrived registration");
                    int before = view.Draws;
                    var timer = Stopwatch.StartNew();
                    do
                    {
                        chart.Stroke = chart.Stroke == 75 ? 33 : 75;
                        chart.Refresh();
                        Pump(20);
                    } while (view.Draws <= before + 2 && timer.ElapsedMilliseconds < 3000);
                    Check(view.Draws > before + 2, "client refresh required the wallpaper pulse");
                    view.Listen(null);
                    int paused = notifications;
                    chart.Refresh();
                    Pump(60);
                    Check(notifications == paused, "queued frame after leaving foreground");
                }
                Check(view.Listen(draw), "resubscribe");
                chart.Refresh();
                int atStop = notifications;
                p.TextAllowed = false;
                view.Dispose();
                Pump(50);
                Check(notifications == atStop, "callback after revocation");
            }
        }

        // A low-strength thumbnail must not be swapped out for a captured
        // copy when a reading slider crosses zero, including on HDR desktops.
        private static void FadeSweep(Overlay overlay, Chart target, Profile p, LightLayer wallpaper)
        {
            p.Fit = "cover";
            p.Strength = 18;
            p.BottomFade = p.LeftFade = 0;
            overlay.Sync(p.Strength, p.Fit, false);
            overlay.SyncInk(target, p, wallpaper);
            bool caption = p.UseInk;
            if (caption)
            {
                var timer = Stopwatch.StartNew();
                while (!overlay.InkShown && timer.ElapsedMilliseconds < 2400)
                {
                    Pump(25);
                    overlay.SyncInk(target, p, wallpaper);
                }
                Check(overlay.InkShown, "automatic contrast did not start with an empty colour");
            }
            Pump(50);
            var anchor = overlay.Anchor;
            Color middle = Swatch(target, 84, 57), left = Swatch(target, 2, 57), bottom = Swatch(target, 84, 117);
            foreach (bool horizontal in new[] { true, false })
            foreach (int value in new[] { 0, 1, 94, 100, 7, 0 })
            {
                if (horizontal) p.LeftFade = value;
                else p.BottomFade = value;
                overlay.Sync(p.Strength, p.Fit, false);
                overlay.SyncInk(target, p, wallpaper);
                Pump(28);
                bool shade = caption || value != 0;
                Check(overlay.HasInk == caption && overlay.ReadingShown == shade &&
                    wallpaper.Gpu.Users == (shade ? 2 : 1), "unexpected capture or missing shade");
                if (caption) Check(overlay.Anchor == anchor, "slider restarted text capture");
                Color c = Swatch(target, 84, 57), x = Swatch(target, 2, 57), y = Swatch(target, 84, 117);
                Check(Math.Abs(c.R - middle.R) <= 2 && Math.Abs(c.G - middle.G) <= 2 &&
                    Math.Abs(c.B - middle.B) <= 2, "shade replaced the centre of the thumbnail");
                if (!horizontal || value == 0) Check(Math.Abs(x.G - left.G) <= 2, "bottom changed the left");
                if (horizontal || value == 0) Check(Math.Abs(y.G - bottom.G) <= 2, "left changed the bottom");
                if (value == 100) Check(horizontal ? x.G + 18 < left.G : y.G + 18 < bottom.G, "edge did not darken");
            }
        }

        internal static void Run()
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            var box = new Rectangle(work.Left + work.Width / 3, work.Top + work.Height / 3, 160, 120);
            var p = new Profile { Enabled = true, Strength = 20, Fit = "contain", TextColor = "#FF0000" };
            var gpu = new LightDevice();
            using (var chart = new Bitmap(160, 32))
            using (var source = new Chart(new Rectangle(box.Location, new Size(160, 32)), Color.Lime))
            using (var target = new Chart(box, Color.White))
            {
                source.Show();
                target.Show();
                OverlayTests.PlaceFixture(target);
                Pump(100);
                using (var g = Graphics.FromImage(chart)) g.Clear(Color.Lime);
                using (var wallpaper = new LightLayer(gpu, chart))
                using (var overlay = new Overlay(target.Handle, source.Handle))
                {
                    overlay.Sync(p.Strength, p.Fit, false);
                    overlay.SyncInk(target, p, wallpaper);
                    Pump(100);
                    Check(!overlay.HasInk && overlay.Anchor == overlay.Handle && gpu.Users == 1, "requires consent");
                    Color paper = Swatch(target, 80, 60);
                    Check(paper.G > paper.R + 30 && Swatch(target, 40, 24).R < 20, "ordinary background and black stroke");
                    p.TextAllowed = true;
                    p.Borderless = true;
                    var timer = Stopwatch.StartNew();
                    do
                    {
                        overlay.Sync(p.Strength, p.Fit, false);
                        overlay.SyncInk(target, p, wallpaper);
                        Pump(35);
                    } while (!overlay.InkShown && timer.ElapsedMilliseconds < 4000);
                    Pump(100);
                    IntPtr ink = overlay.Anchor;
                    Check(overlay.InkShown && ink != overlay.Handle && gpu.Users == 2 &&
                        Overlay.IsAnchor(target.Handle, ink) && GetForegroundWindow() != ink,
                        "visible, correctly stacked, non-activating ink");
                    Console.WriteLine("Windows borderless session accepted = " + overlay.BorderlessApplied);
                    Color red = Swatch(target, 40, 24);
                    Check(red.R > 180 && red.G < 60 && red.B < 60, "full-strength stroke outside contain crop");
                    Color after = Swatch(target, 80, 60);
                    Check(Math.Abs(after.R - paper.R) <= 2 && Math.Abs(after.G - paper.G) <= 2 &&
                        Math.Abs(after.B - paper.B) <= 2, "unchanged wallpaper");
                    p.TextColor = "#0000FF";
                    overlay.SyncInk(target, p, wallpaper);
                    Pump(100);
                    Color blue = Swatch(target, 40, 60);
                    Check(blue.B > 180 && blue.R < 60 && overlay.Anchor == ink, "immediate recolor on the same layer");
                    // Reproduce a scroll between the native repaint and the
                    // next WGC poll. The old transparent layer showed BOTH.
                    target.Stroke = 75;
                    target.Refresh();
                    Pump(75);
                    Check(Swatch(target, 40, 60).B > 180 && Swatch(target, 75, 60).R > 145,
                        "next native position leaked through a retained tinted frame");
                    timer.Restart();
                    do
                    {
                        overlay.SyncInk(target, p, wallpaper);
                        Pump(25);
                    } while (Swatch(target, 75, 60).R > 60 && timer.ElapsedMilliseconds < 1200);
                    Check(Swatch(target, 75, 60).B > 180 && Swatch(target, 75, 60).R < 60 &&
                        Swatch(target, 40, 60).R > 145, "old position persisted or new position lost color");
                    // A separate IME candidate window above the editor must
                    // remain above both overlays and retain its own colours.
                    using (var candidate = new Chart(new Rectangle(box.Left+50,box.Top+46,84,36), Color.Magenta))
                    {
                        candidate.Show();
                        OverlayTests.PlaceFixture(candidate);
                        overlay.Sync(p.Strength, p.Fit, false);
                        overlay.SyncInk(target, p, wallpaper);
                        Pump(80);
                        Color top = Swatch(candidate,25,14);
                        Check(top.R>220 && top.B>220 && top.G<30, "candidate popup covered by the reading layer");
                    }
                    bool first = overlay.BorderlessApplied;
                    p.Borderless = false;
                    overlay.SyncInk(target, p, wallpaper);
                    Check(overlay.InkShown && !overlay.BorderlessApplied, "border setting must be reversible");
                    p.Borderless = true;
                    overlay.SyncInk(target, p, wallpaper);
                    Check(overlay.InkShown && first==overlay.BorderlessApplied, "client session ignored border preference");
                    p.TextAllowed = false;
                    overlay.SyncInk(target, p, wallpaper);
                    Pump(80);
                    Check(!overlay.HasInk && !IsWindow(ink) && gpu.Users == 1 && overlay.Presented &&
                        overlay.Anchor == overlay.Handle && Swatch(target, 75, 24).R < 20, "revoke keeps wallpaper");
                    p.BottomFade = 70;
                    p.LeftFade = 80;
                    overlay.SyncInk(target, p, wallpaper);
                    Pump(75);
                    Check(overlay.ReadingShown && !overlay.HasInk && gpu.Users == 2 &&
                        Swatch(target, 5, 60).G < Swatch(target, 127, 60).G, "wallpaper-only fade opened client capture or failed");
                    FadeSweep(overlay, target, p, wallpaper);
                    p.TextAllowed = true;
                    Appearance.Set(p,"overlay","textColor","");
                    Appearance.Set(p,"overlay","protectText",true);
                    FadeSweep(overlay, target, p, wallpaper);
                    Appearance.Set(p,"overlay","textColor","");
                    overlay.SyncInk(target, p, wallpaper);
                    Check(!overlay.HasInk && p.TextAllowed, "reset keeps consent without capture");
                    Appearance.Set(p,"overlay","textColor","#0000FF");
                    overlay.SyncInk(target, p, wallpaper);
                    Check(overlay.HasInk, "restart after consent");
                    overlay.Hide();
                    Check(!overlay.HasInk && !overlay.Visible && gpu.Users == 1, "hide releases the capture before first frame");
                    Arrival(target, p, wallpaper);
                }
                Check(gpu.Users == 0, "no shared device leak");
            }
        }

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
    }
}
