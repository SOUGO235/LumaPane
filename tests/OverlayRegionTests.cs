using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LumaPane.Tests
{
    internal static class OverlayRegionTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Overlay zones: " + message);
        }

        private static Profile Options()
        {
            return new Profile {
                Enabled = true, OverlayRegions = true, Fit = "stretch", Strength = 25,
                OverlaySide = 10, OverlayTools = 85, OverlayTop = 40, OverlayBottom = 55, OverlayFooter = 70,
                SidePercent = 20, ToolsPercent = 20, TopPercent = 10, BottomPercent = 20,
                FooterPercent = 10, InputWidth = 50
            };
        }

        private static int Alpha(int strength, bool enhanced)
        {
            return ((enhanced ? LightTone.Weight(strength) : strength) * 255 + 50) / 100;
        }

        private static void VerifyTiles(OverlayRegions.Tile[] tiles, int count, Rectangle image, Rectangle crop)
        {
            var bounds = new Rectangle(Point.Empty, image.Size);
            long area = 0;
            for (int i = 0; i < count; i++)
            {
                Rectangle dst = tiles[i].Destination, src = tiles[i].Source;
                Check(tiles[i].Alpha > 0 && bounds.Contains(dst) && dst.Width > 0 && dst.Height > 0 &&
                    crop.Contains(src) && src.Width > 0 && src.Height > 0, "clip to visible wallpaper");
                for (int j = 0; j < i; j++)
                    Check(!dst.IntersectsWith(tiles[j].Destination), "no double opacity");
                area += (long)dst.Width * dst.Height;
                Check(Math.Abs((src.Left - crop.Left) - dst.Left * (double)crop.Width / image.Width) <= 1 &&
                    Math.Abs((src.Right - crop.Left) - dst.Right * (double)crop.Width / image.Width) <= 1 &&
                    Math.Abs((src.Top - crop.Top) - dst.Top * (double)crop.Height / image.Height) <= 1 &&
                    Math.Abs((src.Bottom - crop.Top) - dst.Bottom * (double)crop.Height / image.Height) <= 1,
                    "each crop follows the global mapping within one source texel");
            }
            Check(area == (long)image.Width * image.Height, "no uncovered seams");
        }

        internal static void RunLayout()
        {
            var p = Options();
            var tiles = new OverlayRegions.Tile[OverlayRegions.Capacity];
            var whole = new Rectangle(-621, 81, 200, 120);
            foreach (bool enhanced in new[] { false, true })
            {
                int count = new OverlayRegions(p, enhanced).Layout(whole, whole, new Rectangle(0, 0, 200, 120), tiles);
                Check(count == 8, "six regions and both composer margins");
                VerifyTiles(tiles, count, whole, new Rectangle(0, 0, 200, 120));
                for (int y = 0; y < whole.Height; ++y)
                for (int x = 0; x < whole.Width; ++x)
                {
                    int value = x < 40 ? 10 : x >= 160 ? 85 : y < 12 ? 40 : y >= 108 ? 70 :
                        y >= 84 && x >= 70 && x < 130 ? 55 : 25;
                    int result = 0;
                    for (int i=0; i<count; i++)
                        if (tiles[i].Destination.Contains(x,y)) result = tiles[i].Alpha;
                    Check(result == Alpha(value, enhanced), "sidebar priority and independent composer/footer");
                }
            }
            var random = new Random(945);
            foreach (string fit in new[] { "cover", "stretch", "contain" })
            for (int n = 0; n < 200; n++)
            {
                p.SidePercent = random.Next(71);
                p.ToolsPercent = random.Next(46);
                p.TopPercent = random.Next(26);
                p.BottomPercent = random.Next(46);
                p.FooterPercent = random.Next(16);
                p.InputWidth = random.Next(20, 101);
                var client = new Rectangle(-1200, -311, random.Next(1, 4097), random.Next(1, 2161));
                var source = new Size(n % 3 == 0 ? 1 : random.Next(1, 3841), n % 7 == 0 ? 1 : random.Next(1, 2161));
                Rectangle image, crop;
                Overlay.Layout(client, source, fit, out image, out crop);
                int count = new OverlayRegions(p, false).Layout(client, image, crop, tiles);
                VerifyTiles(tiles, count, image, crop);
            }
            p = Options();
            p.OverlayRegions = false;
            Check(!new OverlayRegions(p, true).Split && new OverlayRegions(p, true).Peak == LightTone.Weight(25),
                "disabled regions inherit main");
            p.OverlayRegions = true;
            p.Strength = p.SidePercent = p.ToolsPercent = p.BottomPercent = p.TopPercent = p.FooterPercent = 0;
            Check(!new OverlayRegions(p, false).Split && new OverlayRegions(p, false).Peak == 0,
                "absent regions cannot keep a hidden background active");
            p.SidePercent = 30;
            var leftOnly = new OverlayRegions(p, false);
            Check(leftOnly.Peak == 10 && leftOnly.Split, "a transparent main area can leave a sidebar visible");
            var middle = new Rectangle(whole.X + 60, whole.Y, 80, 120);
            Check(!leftOnly.Intersects(whole, middle) && leftOnly.Intersects(whole, whole) &&
                leftOnly.Layout(whole, middle, new Rectangle(0, 0, 80, 120), tiles) == 0,
                "contain may exclude the only visible region");
            p = Options();
            p.OverlayBottom = p.OverlayTop = p.OverlayFooter = p.OverlayTools = p.OverlaySide = p.Strength;
            Check(!new OverlayRegions(p, false).Split, "uniform settings need just one ordinary thumbnail");
        }

        // Only sample disposable, non-activating calibration windows. No user
        // wallpaper, app handle, file or renderer is involved.
        internal static void Run()
        {
            RunLayout();
            var work = Screen.PrimaryScreen.WorkingArea;
            var box = new Rectangle(work.Left + work.Width / 4, work.Top + work.Height / 4, 200, 120);
            using (var source = new Chart(box, Color.Lime))
            using (var target = new Chart(box, Ground))
            {
                source.Show();
                target.Show();
                OverlayTests.PlaceFixture(target);
                Settle();
                Pixel(target, 110, 60, 0);
                foreach (bool enhanced in new[] { false, true })
                {
                    var p = Options();
                    IntPtr popup;
                    using (var overlay = new Overlay(target.Handle, source.Handle))
                    {
                        popup = overlay.Handle;
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Check(overlay.Presented && GetWindow(target.Handle, 3) == popup, "single z-order anchor");
                        Pixel(target, 39, 5, 10, enhanced);
                        Pixel(target, 40, 5, 40, enhanced);
                        Pixel(target, 159, 11, 40, enhanced);
                        Pixel(target, 160, 11, 85, enhanced);
                        Pixel(target, 110, 12, 25, enhanced);
                        Pixel(target, 80, 83, 25, enhanced);
                        Pixel(target, 69, 84, 25, enhanced);
                        Pixel(target, 70, 84, 55, enhanced);
                        Pixel(target, 129, 107, 55, enhanced);
                        Pixel(target, 130, 107, 25, enhanced);
                        Pixel(target, 129, 108, 70, enhanced);
                        Pixel(target, 160, 108, 85, enhanced);
                        source.Stripes = true;
                        source.Refresh();
                        Settle();
                        Pixel(target, 185, 60, 85, enhanced, true);
                        Pixel(target, 100, 60, 25, enhanced);
                        target.Width = 100;
                        p.Fit = "cover";
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Pixel(target, 90, 60, 85, enhanced);
                        source.Stripes = false;
                        source.Refresh();
                        target.Bounds = box;
                        p.Strength = 0;
                        overlay.SyncRegions(p, enhanced);
                        target.Left += 5;
                        target.Width = 250;
                        Settle();
                        Pixel(target, 100, 60, 0);
                        Pixel(target, 150, 96, 55, enhanced);
                        Pixel(target, 100, 114, 70, enhanced);
                        p.OverlayBottom = 35;
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Pixel(target, 150, 96, 35, enhanced);
                        Pixel(target, 100, 114, 70, enhanced);
                        p.Fit = "contain";
                        target.Width = 300;
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Pixel(target, 25, 25, 0);
                        Pixel(target, 55, 25, 10, enhanced);
                        Pixel(target, 245, 25, 85, enhanced);
                        Pixel(target, 275, 25, 0);
                        p.SidePercent = 10;
                        p.OverlayBottom = p.OverlayTools = p.OverlayTop = p.OverlayFooter = 0;
                        overlay.SyncRegions(p, enhanced);
                        overlay.SyncRegions(p, enhanced);
                        Check(!overlay.Visible && !overlay.Presented, "nonzero tile entirely outside the fitted image");
                        p = Options();
                        overlay.SyncRegions(p, enhanced);
                        overlay.Sync(25, "cover", false);
                        Settle();
                        Pixel(target, 25, 25, 25);
                        Pixel(target, 165, 96, 25);
                        Pixel(target, 275, 25, 25);
                        target.Bounds = box;
                        p.Fit = "cover";
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Pixel(target, 10, 60, 10, enhanced);
                        overlay.Hide();
                        Settle();
                        Check(!overlay.Presented && !overlay.Visible, "all tiles suspended");
                        Pixel(target, 10, 60, 0);
                        overlay.SyncRegions(p, enhanced);
                        Settle();
                        Pixel(target, 10, 60, 10, enhanced);
                    }
                    Check(!IsWindow(popup), "popup released");
                }
            }
        }

        private static readonly Color Ground = Color.FromArgb(100, 100, 100);

        private sealed class Chart : Form
        {
            internal bool Stripes;

            internal Chart(Rectangle box, Color color)
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = color;
                Bounds = box;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (!Stripes) return;
                int width = ClientSize.Width / 4;
                e.Graphics.FillRectangle(Brushes.Cyan, 0, 0, width, ClientSize.Height);
                e.Graphics.FillRectangle(Brushes.Cyan, ClientSize.Width - width, 0, width, ClientSize.Height);
            }
            protected override CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x08000080; return cp; }
            }
        }

        private static void Settle()
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(4); } while (watch.ElapsedMilliseconds < 100);
            Check(DwmFlush() == 0, "desktop compositor unavailable");
        }

        private static void Pixel(Form target, int x, int y, int strength, bool enhanced = false, bool cyan = false)
        {
            var pt = target.PointToScreen(new Point(x, y));
            Check(WindowFromPoint(pt) == target.Handle, "test swatch covered or pointer blocked");
            IntPtr dc = GetDC(IntPtr.Zero);
            Check(dc != IntPtr.Zero, "missing display DC");
            int rgb;
            try { rgb = GetPixel(dc, pt.X, pt.Y); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            int a = Alpha(strength, enhanced);
            int r = (Ground.R * (255 - a) + 127) / 255;
            Check(rgb >= 0 && Math.Abs((rgb & 255) - r) <= 4 && Math.Abs(((rgb >> 8) & 255) - (r + a)) <= 4 &&
                Math.Abs(((rgb >> 16) & 255) - (cyan ? r + a : r)) <= 4, "unexpected tile at " + x + ", " + y);
        }

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
    }
}
