using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LumaPane.Tests
{
    public static class OverlayTests
    {
        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Overlay: " + message);
        }

        public static void RunLayout()
        {
            var client = new Rectangle(-800, 120, 400, 300);
            var landscape = new Size(1600, 900);
            var portrait = new Size(900, 1600);
            Rectangle position, crop;
            Overlay.Layout(client, landscape, "cover", out position, out crop);
            Require(position == client && crop == new Rectangle(200, 0, 1200, 900), "landscape cover");
            Overlay.Layout(client, portrait, "cover", out position, out crop);
            Require(position == client && crop == new Rectangle(0, 462, 900, 675), "portrait cover");
            Overlay.Layout(client, landscape, "contain", out position, out crop);
            Require(position == new Rectangle(-800, 157, 400, 225) && crop.Size == landscape, "letterbox");
            Overlay.Layout(client, portrait, "contain", out position, out crop);
            Require(position == new Rectangle(-685, 120, 169, 300) && crop.Size == portrait, "pillarbox");
            Overlay.Layout(client, portrait, "stretch", out position, out crop);
            Require(position == client && crop == new Rectangle(Point.Empty, portrait), "stretch");
            Overlay.Layout(new Rectangle(-1, -1, 1, 1), new Size(7680, 1), "contain", out position, out crop);
            Require(position.Width == 1 && position.Height == 1, "minimum image size");
        }

        // This part needs an interactive desktop. It uses only controlled
        // calibration windows and never opens a real application or wallpaper.
        public static void Run()
        {
            RunLayout();
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            var box = new Rectangle(work.Left + Math.Min(350, work.Width / 3),
                work.Top + Math.Min(150, work.Height / 3), 128, 128);
            using (var source = new Fixture(true))
            using (var secondary = new Fixture(true))
            using (var target = new Fixture(false))
            using (var other = new Fixture(false))
            using (var nested = new Fixture(false))
            {
                target.Bounds = other.Bounds = nested.Bounds = box;
                var virtualScreen = SystemInformation.VirtualScreen;
                // GDI may skip painting a never-visible window outside every
                // monitor. Draw the source under the target before moving it.
                source.Bounds = new Rectangle(box.Left, box.Top, 128, 64);
                secondary.Bounds = box;
                secondary.Middle = Color.Magenta;
                secondary.Show();
                source.Show();
                target.Show();
                PlaceFixture(target);
                Settle();
                CheckColor(target, 60, 60, Fixture.Ground, "baseline");
                IntPtr popup;
                using (var overlay = new Overlay(target.Handle, source.Handle))
                {
                    popup = overlay.Handle;
                    Require(popup != IntPtr.Zero && !overlay.Visible && !overlay.Presented, "initial state");
                    Require(Overlay.HiddenReason(target.Handle, false).Length == 0, "visible target");
                    overlay.Sync(18, "cover", false);
                    Settle();
                    Require(overlay.Visible && overlay.Presented, "visible on sync");
                    Require((GetWindowLong(popup, -20) & 0x080800A8) == 0x080800A0,
                        "layered, input-transparent, non-activating, non-topmost tool window");
                    Require(GetForegroundWindow() != popup && GetWindow(target.Handle, 3) == popup,
                        "focus and stacking");
                    CheckColor(target, 16, 64, Color.FromArgb(20, 66, 20), "18% cover, left");
                    CheckColor(target, 112, 64, Color.FromArgb(20, 66, 20), "18% cover, right");
                    source.Middle = Color.Cyan;
                    source.Refresh();
                    Settle();
                    CheckColor(target, 64, 64, Color.FromArgb(20, 66, 66), "live update without polling");

                    Rectangle expected = BoundsOf(popup);
                    Require(SetWindowPos(popup, IntPtr.Zero, expected.Left + 12, expected.Top + 8,
                        expected.Width - 24, expected.Height - 16, 0x214), "displace popup only");
                    Require(BoundsOf(popup) != expected && target.Bounds == box, "unchanged target");
                    overlay.Sync(18, "cover", false);
                    Require(BoundsOf(popup) == expected && overlay.Presented, "one sync repairs popup");
                    Settle();
                    CheckColor(target, 6, 64, Color.FromArgb(20, 66, 66), "repaired left edge");

                    overlay.Sync(100, "contain", false);
                    Settle();
                    CheckColor(target, 64, 12, Fixture.Ground, "untouched top margin");
                    CheckColor(target, 64, 116, Fixture.Ground, "untouched bottom margin");
                    CheckColor(target, 16, 64, Color.Red, "contained left stripe");
                    CheckColor(target, 112, 64, Color.Blue, "contained right stripe");
                    overlay.Sync(100, "stretch", false);
                    Settle();
                    CheckColor(target, 16, 12, Color.Red, "stretched corner");
                    CheckColor(target, 112, 116, Color.Blue, "stretched opposite corner");

                    source.Location = new Point(virtualScreen.Left - 600, virtualScreen.Top - 400);
                    overlay.Sync(100, "cover", false);
                    Settle();
                    CheckColor(target, 64, 64, Color.Cyan, "last frame after moving source off-screen");
                    target.Left -= 44;
                    target.Width += 20;
                    overlay.Sync(100, "cover", false);
                    Settle();
                    CheckColor(target, 18, 64, Color.Cyan, "target moved and resized");
                    other.Show();
                    PlaceFixture(other);
                    overlay.Sync(100, "cover", false);
                    Settle();
                    CheckColor(other, 36, 36, Fixture.Ground, "unrelated window remains above");
                    using (var second = new Overlay(other.Handle, secondary.Handle))
                    {
                        // The two layers must remain paired with their own targets
                        // as overlapping windows trade places without activation.
                        for (int i = 0; i < 4; i++)
                        {
                            var front = i % 2 == 0 ? target : other;
                            Require(SetWindowPos(front.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x213),
                                "raise calibration window without focus");
                            second.Sync(100, "cover", false);
                            overlay.Sync(100, "cover", false);
                            Settle();
                            Require(GetWindow(target.Handle, 3) == overlay.Handle &&
                                GetWindow(other.Handle, 3) == second.Handle, "distinct layer pairs");
                            CheckColor(front, 64, 64, i % 2 == 0 ? Color.Cyan : Color.Magenta,
                                "switching between layered targets");
                        }
                    }
                    other.Hide();

                    // Simulate two owned popups on a disabled owner. DWM must
                    // never paint the owner's background across a child dialog.
                    target.Enabled = false;
                    other.Show(target);
                    nested.Show(other);
                    overlay.Sync(100, "cover", false);
                    Settle();
                    Require(overlay.Visible && GetWindow(target.Handle, 3) == popup, "owner adjacency");
                    CheckColor(nested, 36, 36, Fixture.Ground, "nested dialog stays above");
                    nested.Hide();
                    overlay.Sync(100, "cover", false);
                    Settle();
                    CheckColor(other, 36, 36, Fixture.Ground, "parent dialog stays above");
                    other.Hide();
                    target.Enabled = true;

                    overlay.Sync(18, "cover", true);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, true) == "等待应用回到前台",
                        "inactive target");
                    nested.Owner = null;
                    other.Owner = null;
                    Require(SetWindowPos(target.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213),
                        "topmost test chart");
                    Settle();
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, false) == "窗口已置顶",
                        "always-on-top target. Visible=" + overlay.Visible + ", extended styles=" +
                        GetWindowLong(target.Handle, -20).ToString("X") + ", reason=" + Overlay.HiddenReason(target.Handle, false));
                    Require(SetWindowPos(target.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x213),
                        "demote test chart");
                    Settle();
                    target.Hide();
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, false) == "窗口已隐藏",
                        "hidden target");
                    target.Show();
                    target.Left = virtualScreen.Left - target.Width - 5;
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, false) == "窗口在屏幕外",
                        "fully off-screen target");
                    target.Left = work.Left - target.Width / 2;
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Visible && Overlay.HiddenReason(target.Handle, false).Length == 0,
                        "partly on-screen target");
                    // Place only the empty margin of a contained image on the
                    // leftmost monitor. Its vertical offset can differ from primary.
                    foreach (var screen in Screen.AllScreens)
                    {
                        if (screen.Bounds.Left != virtualScreen.Left) continue;
                        target.Bounds = new Rectangle(screen.Bounds.Left - 315, screen.Bounds.Top + 30, 320, 80);
                        overlay.Sync(18, "contain", false);
                        Require(overlay.Visible && !overlay.Presented &&
                            Overlay.HiddenReason(target.Handle, false).Length == 0,
                            "letterbox margin alone does not count as a presented image");
                        break;
                    }
                    target.Bounds = box;
                    overlay.Sync(0, "cover", false);
                    Require(!overlay.Visible, "zero strength");
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Visible, "resumed");
                    ShowWindow(target.Handle, 7); // SW_SHOWMINNOACTIVE
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, false) == "窗口已最小化",
                        "minimized target");
                    ShowWindow(target.Handle, 4); // SW_SHOWNOACTIVATE
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Visible, "restored target");
                    int cloak = 1;
                    Require(DwmSetWindowAttribute(target.Handle, 13, ref cloak, 4) == 0, "cloak test fixture");
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible && Overlay.HiddenReason(target.Handle, false) == "窗口不在当前桌面",
                        "cloaked target");
                    cloak = 0;
                    DwmSetWindowAttribute(target.Handle, 13, ref cloak, 4);
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Visible, "uncloaked target");
                    cloak = 1;
                    Require(DwmSetWindowAttribute(popup, 13, ref cloak, 4) == 0, "cloak overlay");
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Visible && !overlay.Presented, "cloaked overlay remains WS_VISIBLE");
                    cloak = 0;
                    Require(DwmSetWindowAttribute(popup, 13, ref cloak, 4) == 0, "uncloak overlay");
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Presented, "overlay back on current desktop");
                    cloak = 1;
                    Require(DwmSetWindowAttribute(source.Handle, 13, ref cloak, 4) == 0, "cloak source");
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Presented, "cloaked source");
                    cloak = 0;
                    Require(DwmSetWindowAttribute(source.Handle, 13, ref cloak, 4) == 0, "uncloak source");
                    overlay.Sync(18, "cover", false);
                    Require(overlay.Presented, "source back on current desktop");
                    overlay.Hide();
                    Settle();
                    Require(!overlay.Visible, "explicit hide stays hidden");
                    overlay.Sync(18, "cover", false);
                    source.Close();
                    overlay.Sync(18, "cover", false);
                    Require(!overlay.Visible, "closed source");
                    IntPtr oldHandle = target.Handle;
                    target.Close();
                    overlay.Sync(18, "cover", false);
                    Require(Overlay.HiddenReason(oldHandle, false) == "窗口已关闭", "closed target");
                }
                Require(!IsWindow(popup), "popup released");
            }
        }

        private static void Settle()
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (watch.ElapsedMilliseconds < 90);
            Require(DwmFlush() == 0, "desktop composition unavailable");
        }

        // SW_SHOWNOACTIVATE can leave a fixture behind a maximized foreground
        // window. Raise only our disposable test chart, without taking focus.
        internal static void PlaceFixture(Form fixture)
        {
            Require(SetWindowPos(fixture.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213) &&
                SetWindowPos(fixture.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x213), "position test chart");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        private static Rectangle BoundsOf(IntPtr hwnd)
        {
            Rect r;
            Require(GetWindowRect(hwnd, out r), "read calibration window rectangle");
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        private static void CheckColor(Fixture fixture, int x, int y, Color expected, string label)
        {
            Point point = fixture.PointToScreen(new Point(x, y));
            // Verify mouse passthrough AND guard the diagnostic pixel. If a
            // user window obscures a test swatch, abort before reading it.
            Require(WindowFromPoint(point) == fixture.Handle, "test swatch obscured or input blocked: " + label);
            IntPtr dc = GetDC(IntPtr.Zero);
            Require(dc != IntPtr.Zero, "no display DC");
            int rgb;
            try { rgb = GetPixel(dc, point.X, point.Y); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            Require(rgb != -1 && Math.Abs((rgb & 255) - expected.R) <= 4 &&
                Math.Abs(((rgb >> 8) & 255) - expected.G) <= 4 &&
                Math.Abs(((rgb >> 16) & 255) - expected.B) <= 4, label);
        }

        private sealed class Fixture : Form
        {
            internal static readonly Color Ground = Color.FromArgb(24, 24, 24);
            internal Color Middle = Color.Lime;
            private readonly bool stripes;
            internal Fixture(bool stripes)
            {
                this.stripes = stripes;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                DoubleBuffered = true;
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams p = base.CreateParams;
                    p.ExStyle |= 0x08000080;
                    return p;
                }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(stripes ? Middle : Ground);
                if (!stripes) return;
                int w = ClientSize.Width / 4;
                e.Graphics.FillRectangle(Brushes.Red, 0, 0, w, ClientSize.Height);
                e.Graphics.FillRectangle(Brushes.Blue, ClientSize.Width - w, 0, w, ClientSize.Height);
            }
        }

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetPixel(IntPtr dc, int x, int y);
    }
}
