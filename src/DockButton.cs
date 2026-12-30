using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumaPane
{
    /// <summary>
    /// A lightweight, non-activating Win32 icon button docked to a desktop client's
    /// titlebar. Zero DOM injection, zero focus stealing, draggable horizontally.
    /// </summary>
    internal sealed class DockButton : IDisposable
    {
        internal const int MinOffsetDip = 48;
        internal const int MaxOffsetDip = 640;
        internal const int SizeDip = 28;
        private const int ExTopmost = 8;
        private const int NoActivation = 0x10 | 0x200; // SWP_NOACTIVATE | SWP_NOOWNERZORDER
        private const int NoGeometry = 1 | 2;
        private const int NoZOrder = 4;
        private const int ShowWindow = 0x40, HideWindow = 0x80;
        private const int LocationChange = 0x800B, SyncMessage = 0x8000 + 93;

        internal readonly TargetWindow Target;
        private readonly uint targetThread, targetPid;
        private readonly Surface surface;
        private readonly WinEventProc onMove;
        private IntPtr moveHook, lifeHook, cloakHook;
        private IntPtr lastOverlay;
        private int rightOffsetDip;
        private bool active, open, disposed, pending, syncing;
        private bool hovered, pressed, trackingLeave, capturing, dragging;
        private int dragStartX, dragStartOffset, dragCurrentOffset;
        private int lastDpi = 96;
        private Rectangle lastBounds;
        private int lastRenderKey = -1;
        private HudBubble hud;

        internal event Action<TargetWindow> Clicked;
        internal event Action<string, int> OffsetChanged;
        internal event Action<TargetWindow, Point> ContextRequested;
        internal event Action<TargetWindow, int> WheelScrolled;

        internal IntPtr Handle { get { return surface.Handle; } }
        internal bool Visible { get { return !disposed && IsWindowVisible(Handle); } }

        internal DockButton(TargetWindow target, int offsetDip)
        {
            if (target == null || target.Handle == IntPtr.Zero)
                throw new ArgumentException("Expected a valid target window.", "target");
            Target = target;
            targetThread = target.Thread;
            targetPid = unchecked((uint)target.Pid);
            rightOffsetDip = ClampOffset(offsetDip);
            surface = new Surface(this);
            if (targetThread != 0 && targetPid != 0)
            {
                onMove = OnLocationChanged;
                moveHook = SetWinEventHook(LocationChange, LocationChange, IntPtr.Zero,
                    onMove, targetPid, targetThread, 0);
                lifeHook = SetWinEventHook(0x8001, 0x8003, IntPtr.Zero, onMove, targetPid, targetThread, 0);
                cloakHook = SetWinEventHook(0x8017, 0x8018, IntPtr.Zero, onMove, targetPid, targetThread, 0);
            }
        }

        internal static int ClampOffset(int dip)
        {
            return Math.Min(MaxOffsetDip, Math.Max(MinOffsetDip, dip));
        }

        internal static int Scale(int value, int dpi, int baseDpi)
        {
            return Math.Max(1, (int)(((long)value * dpi + baseDpi / 2) / baseDpi));
        }

        internal static int WindowDpi(IntPtr hwnd)
        {
            try
            {
                int dpi = (int)GetDpiForWindow(hwnd);
                return dpi > 0 ? dpi : 96;
            }
            catch (Exception) { return 96; }
        }

        internal static Rectangle TargetFrame(IntPtr hwnd)
        {
            Rect bounds;
            if (DwmGetWindowAttribute(hwnd, 9, out bounds, 16) == 0)
                return bounds.ToRectangle();
            return GetWindowRect(hwnd, out bounds) ? bounds.ToRectangle() : Rectangle.Empty;
        }

        internal static Rectangle ComputeBounds(Rectangle frame, int dpi, int rightOffsetDip, bool maximized)
        {
            int d = dpi > 0 ? dpi : 96;
            int size = Scale(SizeDip, d, 96);
            int topMargin = Scale(maximized ? 10 : 7, d, 96);
            int rightMargin = Scale(ClampOffset(rightOffsetDip), d, 96);
            int minLeft = Scale(48, d, 96);
            int minRight = Scale(12, d, 96);
            int maxLeft = Math.Max(frame.Left + minLeft, frame.Right - size - minRight);
            int x = Math.Max(frame.Left + minLeft, Math.Min(maxLeft, frame.Right - rightMargin - size));
            int y = frame.Top + topMargin;
            return new Rectangle(x, y, size, size);
        }

        private void OnLocationChanged(IntPtr hook, uint ev, IntPtr hwnd, int obj,
                                       int child, uint thread, uint time)
        {
            if (disposed || pending || hwnd != Target.Handle || obj != 0 || child != 0)
                return;
            pending = PostMessage(Handle, SyncMessage, IntPtr.Zero, IntPtr.Zero);
        }

        internal void Sync(IntPtr overlayHwnd, int offsetDip, bool isActive, bool isOpen)
        {
            if (disposed || syncing) return;
            syncing = true;
            try
            {
                lastOverlay = overlayHwnd;
                if (!dragging) rightOffsetDip = ClampOffset(offsetDip);
                active = isActive;
                open = isOpen;

                if (!Targets.Alive(Target) || Overlay.HiddenReason(Target.Handle, false).Length != 0)
                {
                    Suspend();
                    return;
                }

                Rectangle frame = TargetFrame(Target.Handle);
                if (frame.Width <= 0 || frame.Height <= 0)
                {
                    Suspend();
                    return;
                }

                lastDpi = WindowDpi(Target.Handle);
                int effectiveOffset = dragging ? dragCurrentOffset : rightOffsetDip;
                Rectangle bounds = ComputeBounds(frame, lastDpi, effectiveOffset, IsZoomed(Target.Handle));

                // Stack strictly above any active overlay so Overlay.Place()'s
                // GW_HWNDPREV == overlay invariant stays intact.
                IntPtr anchor = overlayHwnd != IntPtr.Zero && GetWindow(Target.Handle, 3) == overlayHwnd
                    ? overlayHwnd : Target.Handle;
                IntPtr prev = GetWindow(anchor, 3); // GW_HWNDPREV
                if (IsTopmost(prev)) prev = IntPtr.Zero;

                IntPtr hwnd = Handle;
                Rect actual;
                bool move = bounds != lastBounds || !GetWindowRect(hwnd, out actual) ||
                            actual.ToRectangle() != bounds;
                bool show = !Visible;
                int renderKey = (bounds.Width << 8) | (active ? 1 : 0) | (open ? 2 : 0) |
                                (hovered ? 4 : 0) | (pressed ? 8 : 0);

                if (move || renderKey != lastRenderKey)
                {
                    Render(bounds, renderKey);
                    lastBounds = bounds;
                }

                if (move || show || prev != hwnd)
                {
                    int flags = NoActivation | (show ? ShowWindow : 0) |
                        (move ? 0 : NoGeometry) | (prev == hwnd ? NoZOrder : 0);
                    if (!SetWindowPos(hwnd, prev, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags))
                    {
                        Suspend();
                        return;
                    }
                    if (IsTopmost(hwnd))
                    {
                        SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, NoActivation | NoGeometry | HideWindow);
                        Suspend();
                        return;
                    }
                }
            }
            catch
            {
                Suspend();
            }
            finally { syncing = false; }
        }

        private void Redraw()
        {
            if (disposed || !Visible || lastBounds.Width <= 0) return;
            int key = (lastBounds.Width << 8) | (active ? 1 : 0) | (open ? 2 : 0) |
                      (hovered ? 4 : 0) | (pressed ? 8 : 0);
            if (key != lastRenderKey) Render(lastBounds, key);
        }

        private void Render(Rectangle bounds, int key)
        {
            int size = Math.Max(1, bounds.Width);
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                float pad = Math.Max(0.75f, size * 0.03f);
                float rectSize = size - pad * 2f;
                float radius = Math.Max(3f, rectSize * 0.27f);
                Color fill = open
                    ? Color.FromArgb(pressed ? 248 : 240, 33, 55, 138)
                    : pressed
                        ? Color.FromArgb(245, 42, 49, 68)
                        : hovered
                            ? Color.FromArgb(236, 34, 40, 56)
                            : Color.FromArgb(212, 24, 27, 36);
                Color border = open || hovered
                    ? Color.FromArgb(235, 108, 140, 255)
                    : Color.FromArgb(52, 255, 255, 255);

                using (var path = RoundRect(pad, pad, rectSize, rectSize, radius))
                using (var brush = new SolidBrush(fill))
                using (var pen = new Pen(border, Math.Max(1f, size / 28f)))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }

                DrawEmblem(g, size);

                if (active)
                {
                    float dot = Math.Max(4f, size * 0.20f);
                    float dx = size - dot - pad * 1.4f;
                    float dy = size - dot - pad * 1.4f;
                    using (var ring = new SolidBrush(Color.FromArgb(240, 20, 24, 34)))
                    using (var emerald = new SolidBrush(Color.FromArgb(255, 34, 197, 139)))
                    {
                        g.FillEllipse(ring, dx - 1f, dy - 1f, dot + 2f, dot + 2f);
                        g.FillEllipse(emerald, dx, dy, dot, dot);
                    }
                }

                CommitBitmap(bmp, bounds);
                lastRenderKey = key;
            }
        }

        private static void DrawEmblem(Graphics g, int size)
        {
            // Scale the LumaPane dual-pane mark from its 32x32 design grid.
            float icon = size * 0.56f;
            float offset = (size - icon) * 0.5f;
            float s = icon / 32f;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(offset, offset);
                g.ScaleTransform(s, s);
                using (var rear = BuildPane(1f, 13f, 17f, 3f, 21f, 19f, 5f, 29f))
                using (var rearBrush = new SolidBrush(Color.FromArgb(245, 155, 178, 255)))
                {
                    g.FillPath(rearBrush, rear);
                }
                using (var front = BuildPane(10f, 13f, 26f, 3f, 30f, 19f, 14f, 29f))
                using (var frontBrush = new SolidBrush(Color.FromArgb(255, 75, 116, 255)))
                {
                    g.FillPath(frontBrush, front);
                }
                using (var shade = new GraphicsPath())
                {
                    shade.StartFigure();
                    shade.AddLine(10f, 23f, 17.5f, 16.5f);
                    shade.AddLine(21f, 15f, 21f, 20f);
                    shade.AddLine(19.5f, 22f, 10f, 27f);
                    shade.CloseFigure();
                    using (var shadeBrush = new SolidBrush(Color.FromArgb(255, 29, 55, 150)))
                        g.FillPath(shadeBrush, shade);
                }
            }
            finally { g.Restore(state); }
        }

        private static GraphicsPath BuildPane(float x0, float y0, float x1, float y1,
                                              float x2, float y2, float x3, float y3)
        {
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddLine(x0, y0, x0, y0 - 2.2f);
            p.AddLine(x0 + 2.2f, y0 - 3.6f, x1 - 1.5f, y1 + 0.6f);
            p.AddLine(x1 + 2.8f, y1, x2, y1 + 2.2f);
            p.AddLine(x2, y2 - 1f, x2 - 2.2f, y2 + 3f);
            p.AddLine(x3 + 1.5f, y3 - 0.6f, x3 - 2.8f, y3);
            p.AddLine(x0, y3 - 2f, x0, y0);
            p.CloseFigure();
            return p;
        }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            float d = r * 2f;
            var path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void CommitBitmap(Bitmap bmp, Rectangle bounds)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                if (memDc == IntPtr.Zero) return;
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                if (hBitmap == IntPtr.Zero) return;
                oldBitmap = SelectObject(memDc, hBitmap);
                var size = new NativeSize { Width = bounds.Width, Height = bounds.Height };
                var src = new NativePoint { X = 0, Y = 0 };
                var dst = new NativePoint { X = bounds.X, Y = bounds.Y };
                var blend = new BlendFunction { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void Suspend()
        {
            if (hud != null) hud.Hide();
            if (Visible)
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoActivation | NoGeometry | NoZOrder | HideWindow);
            lastBounds = Rectangle.Empty;
        }

        private static bool IsTopmost(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && (GetWindowLong(hwnd, -20) & ExTopmost) != 0;
        }

        private void HandleMouseMove()
        {
            if (!hovered)
            {
                hovered = true;
                Redraw();
            }
            if (!trackingLeave)
            {
                var track = new TrackMouse {
                    Size = Marshal.SizeOf(typeof(TrackMouse)),
                    Flags = 2, // TME_LEAVE
                    Window = Handle,
                    HoverTime = 0
                };
                trackingLeave = TrackMouseEvent(ref track);
            }
            if (!capturing) return;
            NativePoint pt;
            if (!GetCursorPos(out pt)) return;
            int dx = pt.X - dragStartX;
            if (!dragging && Math.Abs(dx) > 4) dragging = true;
            if (!dragging) return;
            int deltaDip = (int)Math.Round(dx * 96.0 / Math.Max(96, lastDpi));
            int nextOffset = ClampOffset(dragStartOffset - deltaDip);
            if (nextOffset == dragCurrentOffset) return;
            dragCurrentOffset = nextOffset;
            Sync(lastOverlay, dragCurrentOffset, active, open);
        }

        private void HandleLeftDown()
        {
            NativePoint pt;
            if (!GetCursorPos(out pt)) return;
            pressed = true;
            capturing = true;
            dragging = false;
            dragStartX = pt.X;
            dragStartOffset = dragCurrentOffset = rightOffsetDip;
            SetCapture(Handle);
            Redraw();
        }

        private void HandleLeftUp()
        {
            bool wasCapturing = capturing;
            bool wasDragging = dragging;
            int committed = dragCurrentOffset;
            capturing = false;
            pressed = false;
            dragging = false;
            if (wasCapturing) ReleaseCapture();
            Redraw();
            if (!wasCapturing) return;
            if (wasDragging)
            {
                rightOffsetDip = committed;
                var changed = OffsetChanged;
                if (changed != null) changed(Target.App, committed);
            }
            else
            {
                var clicked = Clicked;
                if (clicked != null) clicked(Target);
            }
        }

        private void HandleCaptureChanged()
        {
            if (!capturing && !pressed && !dragging) return;
            capturing = false;
            pressed = false;
            dragging = false;
            Redraw();
        }

        internal void ShowHud(string text)
        {
            if (disposed || !Visible || lastBounds.Width <= 0 || String.IsNullOrEmpty(text)) return;
            if (hud == null) hud = new HudBubble();
            hud.Display(text, lastBounds, lastDpi, Handle);
        }

        private void HandleWheel(int delta)
        {
            int steps = delta > 0 ? 1 : delta < 0 ? -1 : 0;
            if (steps == 0) return;
            var handler = WheelScrolled;
            if (handler != null) handler(Target, steps);
        }

        private void HandleRightUp()
        {
            NativePoint pt;
            if (!GetCursorPos(out pt)) return;
            var requested = ContextRequested;
            if (requested != null) requested(Target, new Point(pt.X, pt.Y));
        }

        public void Dispose()
        {
            if (disposed) return;
            Suspend();
            disposed = true;
            if (hud != null) { hud.Dispose(); hud = null; }
            if (moveHook != IntPtr.Zero) UnhookWinEvent(moveHook);
            if (lifeHook != IntPtr.Zero) UnhookWinEvent(lifeHook);
            if (cloakHook != IntPtr.Zero) UnhookWinEvent(cloakHook);
            moveHook = lifeHook = cloakHook = IntPtr.Zero;
            surface.DestroyHandle();
        }

        private sealed class Surface : NativeWindow
        {
            private readonly DockButton owner;
            private static readonly IntPtr HandCursor = LoadCursor(IntPtr.Zero, new IntPtr(32649));

            internal Surface(DockButton owner)
            {
                this.owner = owner;
                CreateHandle(new CreateParams {
                    Style = unchecked((int)0x80000000), // WS_POPUP
                    // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED
                    ExStyle = 0x08080080,
                    Width = 1,
                    Height = 1
                });
                int on = 1;
                DwmSetWindowAttribute(Handle, 3, ref on, 4);  // Disable show/hide transitions.
                DwmSetWindowAttribute(Handle, 12, ref on, 4); // Exclude from Peek.
            }

            protected override void WndProc(ref Message message)
            {
                switch (message.Msg)
                {
                    case 0x21: // WM_MOUSEACTIVATE
                        message.Result = new IntPtr(3); // MA_NOACTIVATE
                        return;
                    case 0x20: // WM_SETCURSOR
                        if ((message.LParam.ToInt64() & 0xFFFF) == 1 && HandCursor != IntPtr.Zero)
                        {
                            SetCursor(HandCursor);
                            message.Result = new IntPtr(1);
                            return;
                        }
                        break;
                    case 0x200: // WM_MOUSEMOVE
                        owner.HandleMouseMove();
                        return;
                    case 0x2A3: // WM_MOUSELEAVE
                        owner.trackingLeave = false;
                        owner.hovered = false;
                        if (!owner.capturing) owner.pressed = false;
                        owner.Redraw();
                        return;
                    case 0x201: // WM_LBUTTONDOWN
                        owner.HandleLeftDown();
                        return;
                    case 0x202: // WM_LBUTTONUP
                        owner.HandleLeftUp();
                        return;
                    case 0x215: // WM_CAPTURECHANGED
                        owner.HandleCaptureChanged();
                        return;
                    case 0x205: // WM_RBUTTONUP
                        owner.HandleRightUp();
                        return;
                    case 0x020A: // WM_MOUSEWHEEL
                        int wheelDelta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xFFFF));
                        owner.HandleWheel(wheelDelta);
                        message.Result = IntPtr.Zero;
                        return;
                    case SyncMessage:
                        owner.pending = false;
                        owner.Sync(owner.lastOverlay, owner.rightOffsetDip, owner.active, owner.open);
                        return;
                }
                base.WndProc(ref message);
            }
        }

        // Transient, click-through dark-glass pill shown left of DockButton on wheel/boss-key/mute.
        private sealed class HudBubble : NativeWindow, IDisposable
        {
            private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
            private bool disposed;

            internal HudBubble()
            {
                CreateHandle(new CreateParams {
                    Style = unchecked((int)0x80000000), // WS_POPUP
                    // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT
                    ExStyle = 0x080800A0,
                    Width = 1,
                    Height = 1
                });
                int on = 1;
                DwmSetWindowAttribute(Handle, 3, ref on, 4);
                DwmSetWindowAttribute(Handle, 12, ref on, 4);
                timer.Interval = 1100;
                timer.Tick += (s, e) => { timer.Stop(); Hide(); };
            }

            internal void Display(string text, Rectangle anchor, int dpi, IntPtr ownerButton)
            {
                if (disposed) return;
                int d = dpi > 0 ? dpi : 96;
                int h = Scale(26, d, 96);
                int padX = Scale(11, d, 96);
                int gap = Scale(6, d, 96);
                float fontPx = 11.5f * d / 96f;
                using (var font = new Font("Microsoft YaHei UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    int textW;
                    using (var measure = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
                    using (var mg = Graphics.FromImage(measure))
                    {
                        textW = (int)Math.Ceiling(mg.MeasureString(text, font).Width);
                    }
                    int w = Math.Max(Scale(54, d, 96), textW + padX * 2);
                    int x = anchor.Left - w - gap;
                    if (x < 8) x = anchor.Right + gap;
                    int y = anchor.Top + (anchor.Height - h) / 2;

                    using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        float pad = 0.75f;
                        float r = (h - pad * 2f) * 0.42f;
                        using (var path = RoundRect(pad, pad, w - pad * 2f, h - pad * 2f, r))
                        using (var fill = new SolidBrush(Color.FromArgb(236, 18, 22, 34)))
                        using (var rim = new Pen(Color.FromArgb(215, 108, 140, 255), Math.Max(1f, d / 96f)))
                        {
                            g.FillPath(fill, path);
                            g.DrawPath(rim, path);
                        }
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        using (var textBrush = new SolidBrush(Color.FromArgb(250, 242, 246, 255)))
                        {
                            g.DrawString(text, font, textBrush, new RectangleF(0, 0, w, h), sf);
                        }
                        IntPtr prev = GetWindow(ownerButton, 3);
                        if (IsTopmost(prev)) prev = IntPtr.Zero;
                        SetWindowPos(Handle, prev, x, y, w, h, NoActivation | ShowWindow);
                        IntPtr screenDc = GetDC(IntPtr.Zero);
                        if (screenDc != IntPtr.Zero)
                        {
                            IntPtr memDc = CreateCompatibleDC(screenDc);
                            IntPtr hBmp = IntPtr.Zero;
                            IntPtr oldBmp = IntPtr.Zero;
                            try
                            {
                                if (memDc != IntPtr.Zero)
                                {
                                    hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                                    if (hBmp != IntPtr.Zero)
                                    {
                                        oldBmp = SelectObject(memDc, hBmp);
                                        var sz = new NativeSize { Width = w, Height = h };
                                        var src = new NativePoint { X = 0, Y = 0 };
                                        var dst = new NativePoint { X = x, Y = y };
                                        var blend = new BlendFunction { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                                        UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, 2);
                                    }
                                }
                            }
                            finally
                            {
                                if (oldBmp != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBmp);
                                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                                ReleaseDC(IntPtr.Zero, screenDc);
                            }
                        }
                    }
                }
                timer.Stop();
                timer.Start();
            }

            internal void Hide()
            {
                timer.Stop();
                if (!disposed && IsWindowVisible(Handle))
                    SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoActivation | NoGeometry | NoZOrder | HideWindow);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                timer.Stop();
                timer.Dispose();
                DestroyHandle();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rectangle ToRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeSize { public int Width, Height; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrackMouse
        {
            public int Size, Flags;
            public IntPtr Window;
            public int HoverTime;
        }

        private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj,
                                           int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last,
            IntPtr module, WinEventProc handler, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TrackMouse track);
        [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);
        [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc, ref NativePoint dst,
            ref NativeSize size, IntPtr srcDc, ref NativePoint src, int key, ref BlendFunction blend, int flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out Rect value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);
    }
}
