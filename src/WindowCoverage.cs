using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace LumaPane
{
    // Called only by the slow visibility poll. We inspect window metadata,
    // never pixels, text, accessibility trees or another application's UI.
    internal static class WindowCoverage
    {
        private const int MaxWindows = 256, MaxPieces = 256, MaxMonitors = 64;
        private const int Unsupported = unchecked((int)0x80070057); // E_INVALIDARG on earlier Windows
        private const int NoRedirection = 0x200000; // WS_EX_NOREDIRECTIONBITMAP
        private const uint Previous = 3; // GW_HWNDPREV

        internal static bool FullyCovered(IntPtr target)
        {
            return Check(target, null);
        }

        // Pass the current Targets.List() snapshot only for the desktop clients.
        internal static bool FullyCovered(IntPtr target, IList<TargetWindow> clients)
        {
            return Check(target, null, clients);
        }

        // The rectangle is in physical screen pixels, e.g. a clipped preview.
        internal static bool FullyCovered(IntPtr target, Rectangle screenArea)
        {
            return Valid(screenArea) && Check(target, screenArea);
        }

        private static bool Valid(Rectangle r)
        {
            return r.Width > 0 && r.Height > 0 && (long)r.X + r.Width <= Int32.MaxValue &&
                (long)r.Y + r.Height <= Int32.MaxValue;
        }

        // Subtract rectangles from the on-monitor parts of the client. No
        // native region handles, per-pixel grids or bounding-box approximations.
        internal sealed class VisibleArea
        {
            private readonly List<Rectangle> pieces = new List<Rectangle>();
            internal bool Known { get; private set; }
            internal bool Covered { get { return Known && pieces.Count == 0; } }

            internal VisibleArea(Rectangle area, IEnumerable<Rectangle> displays)
            {
                if (!Valid(area) || displays == null) return;
                int count = 0;
                foreach (var screen in displays)
                {
                    if (++count > MaxMonitors || !Valid(screen)) return;
                    var visible = Rectangle.Intersect(area, screen);
                    if (Valid(visible)) pieces.Add(visible);
                }
                // Off-screen and minimized windows have separate lifetime rules.
                Known = pieces.Count != 0;
            }

            internal bool Subtract(Rectangle cover, int radius = 0)
            {
                if (!Known || !Valid(cover) || radius < 0) return false;
                if (radius == 0) return Cut(cover);
                if (radius > (cover.Width - 1) / 2 || radius > (cover.Height - 1) / 2) return false;
                // Leave the entire corner squares visible on rounded windows.
                bool changed = Cut(Rectangle.Inflate(cover, -radius, 0));
                if (Known) changed |= Cut(Rectangle.Inflate(cover, 0, -radius));
                return changed;
            }

            private bool Cut(Rectangle cover)
            {
                bool changed = false;
                for (int i = pieces.Count - 1; i >= 0; --i)
                {
                    var r = pieces[i];
                    var cut = Rectangle.Intersect(r, cover);
                    if (!Valid(cut)) continue;
                    changed = true;
                    pieces.RemoveAt(i);
                    if (r.Top < cut.Top) pieces.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, cut.Top));
                    if (r.Bottom > cut.Bottom) pieces.Add(Rectangle.FromLTRB(r.Left, cut.Bottom, r.Right, r.Bottom));
                    if (r.Left < cut.Left) pieces.Add(Rectangle.FromLTRB(r.Left, cut.Top, cut.Left, cut.Bottom));
                    if (r.Right > cut.Right) pieces.Add(Rectangle.FromLTRB(cut.Right, cut.Top, r.Right, cut.Bottom));
                    if (pieces.Count > MaxPieces) { Known = false; return false; }
                }
                return changed;
            }
        }

        private struct Blocker
        {
            internal IntPtr Handle;
            internal uint Process, Thread;
            internal Rectangle Frame;
            internal int Radius;
        }

        private static bool Check(IntPtr target, Rectangle? requested, IList<TargetWindow> clients = null)
        {
            if (target == IntPtr.Zero) return false;
            try
            {
                long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 50;
                uint owner, thread = GetWindowThreadProcessId(target, out owner);
                Rectangle client;
                if (thread == 0 || owner == 0 || !Client(target, out client)) return false;
                var area = requested.HasValue ? Rectangle.Intersect(client, requested.Value) : client;
                if (!Valid(area)) return false;
                var screens = new List<Rectangle>();
                bool complete = true;
                if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                    delegate(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr value)
                    {
                        if (screens.Count >= MaxMonitors || !Valid(bounds.Area)) { complete = false; return false; }
                        screens.Add(bounds.Area);
                        return true;
                    }, IntPtr.Zero) || !complete) return false;
                var left = new VisibleArea(area, screens);
                if (!left.Known) return false;
                var used = new List<Blocker>();
                uint self = GetCurrentProcessId();
                IntPtr window = target;
                for (int i = 0; i < MaxWindows && left.Known && !left.Covered; ++i)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) return false;
                    window = GetWindow(window, Previous);
                    if (window == IntPtr.Zero || window == target) return false;
                    Blocker b;
                    if (Opaque(window, self, area, clients, out b) && left.Subtract(b.Frame, b.Radius)) used.Add(b);
                }
                if (!left.Covered) return false;

                // Do not combine stale bounds from windows that moved, closed,
                // changed owners or slipped behind the client during this poll.
                window = target;
                int found = 0;
                for (int i = 0; i < MaxWindows && found < used.Count; ++i)
                {
                    if (Stopwatch.GetTimestamp() >= deadline) return false;
                    window = GetWindow(window, Previous);
                    if (window == IntPtr.Zero || window == target) return false;
                    var old = used[found];
                    if (old.Handle != window) continue;
                    Blocker now;
                    if (!Opaque(window, self, area, clients, out now) || now.Process != old.Process ||
                        now.Thread != old.Thread || now.Frame != old.Frame || now.Radius != old.Radius) return false;
                    ++found;
                }
                Rectangle final;
                uint pid;
                return found == used.Count && Client(target, out final) && final == client &&
                    GetWindowThreadProcessId(target, out pid) == thread && pid == owner;
            }
            catch (Exception) { return false; } // A failed check can only leave playback running.
        }

        private static bool Frame(IntPtr window, out Rectangle frame)
        {
            frame = Rectangle.Empty;
            int hidden;
            Rect bounds;
            if (!IsWindowVisible(window) || IsIconic(window) ||
                DwmGetWindowAttribute(window, 14, out hidden, 4) != 0 || hidden != 0 ||
                DwmGetWindowAttribute(window, 9, out bounds, 16) != 0) return false;
            frame = bounds.Area;
            return Valid(frame);
        }

        private static bool Client(IntPtr window, out Rectangle client)
        {
            client = Rectangle.Empty;
            Rectangle frame;
            Rect bounds;
            if (GetAncestor(window, 2) != window || !Frame(window, out frame) ||
                !GetClientRect(window, out bounds) || !Valid(bounds.Area)) return false;
            var a = new Point(bounds.Left, bounds.Top);
            var b = new Point(bounds.Right, bounds.Bottom);
            if (!ClientToScreen(window, ref a) || !ClientToScreen(window, ref b)) return false;
            var area = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            if (!Valid(area)) return false;
            client = Rectangle.Intersect(frame, area);
            return Valid(client);
        }

        internal static bool MayCover(uint process, uint self, int style)
        {
            // WS_EX_TRANSPARENT, TOOLWINDOW, LAYERED, NOREDIRECTIONBITMAP, NOACTIVATE.
            const int skip = 0x20 | 0x80 | 0x80000 | NoRedirection | 0x08000000;
            return process != 0 && process != self && (style & skip) == 0;
        }

        internal static TargetWindow MainClient(IList<TargetWindow> clients, IntPtr window, uint process, uint thread)
        {
            if (clients == null || window == IntPtr.Zero || process == 0 || thread == 0) return null;
            foreach (var c in clients)
            {
                if (c != null && c.Handle == window && c.Pid == process && c.Thread == thread &&
                    c.ProcessStart > 0 && (c.App == "codex" || c.App == "claude" || c.App == "antigravity"))
                    return c;
            }
            return null;
        }

        internal static bool DirectStyle(int extended, bool maximized, int backdrop)
        {
            // Only the observed Electron styles: WINDOWEDGE with optional APPWINDOW.
            // NONE and MAINWINDOW (opaque Mica) on verified maximized clients.
            // Still reject acrylic, automatic backdrops and any extra style bits.
            const int direct = NoRedirection | 0x100;
            return maximized && (backdrop == 1 || backdrop == 2) &&
                (extended == direct || extended == (direct | 0x40000));
        }

        private static bool Opaque(IntPtr window, uint self, Rectangle area, IList<TargetWindow> clients, out Blocker b)
        {
            b = new Blocker { Handle = window };
            b.Thread = GetWindowThreadProcessId(window, out b.Process);
            if (b.Thread == 0 || b.Process == 0 || b.Process == self) return false;
            SetLastError(0);
            int extended = GetWindowLong(window, -20);
            if (extended == 0 && Marshal.GetLastWin32Error() != 0) return false;
            TargetWindow client = null;
            if (!MayCover(b.Process, self, extended))
            {
                if ((extended & NoRedirection) == 0) return false;
                client = MainClient(clients, window, b.Process, b.Thread);
                if (client == null) return false;
            }
            if (!Frame(window, out b.Frame) || !b.Frame.IntersectsWith(area)) return false;

            // Standard windows have no application-defined region. Ignore
            // all custom shapes, including clipped and empty regions.
            Rect region;
            SetLastError(0);
            if (GetWindowRgnBox(window, out region) != 0 || Marshal.GetLastWin32Error() != 0) return false;
            int value;
            int hr = DwmGetWindowAttribute(window, 38, out value, 4); // System backdrop
            if (client != null)
                return hr == 0 && DirectStyle(extended, IsZoomed(window), value) &&
                    GetAncestor(window, 2) == window && GetWindow(window, 4) == IntPtr.Zero && Targets.Alive(client);
            if ((hr != 0 && hr != Unsupported) || (hr == 0 && (value < 0 || value == 3 || value > 4)))
                return false; // Acrylic or an unknown backdrop
            if (IsZoomed(window)) return true;
            hr = DwmGetWindowAttribute(window, 33, out value, 4); // Window corner preference
            if (hr == Unsupported) return true;
            if (hr != 0 || value < 0 || value > 3) return false;
            if (value == 1) return true;
            if (value == 0)
            {
                int style = GetWindowLong(window, -16);
                if (style == 0) return false;
                if ((style & 0xC40000) == 0) return true;
            }
            uint dpi = GetDpiForWindow(window);
            if (dpi == 0 || dpi > 960) return false;
            b.Radius = ((value == 3 ? 4 : 8) * (int)dpi + 95) / 96;
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Area { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, ref Rect rect, IntPtr data);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] private static extern void SetLastError(uint error);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint relation);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint relation);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowRgnBox(IntPtr window, out Rect rect);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int id, out int result, int bytes);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int id, out Rect result, int bytes);
    }
}
