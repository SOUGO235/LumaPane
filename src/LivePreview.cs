using System;
using System.Drawing;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Wpf = System.Windows;
using ScreenPoint = System.Drawing.Point;
using ScreenRect = System.Drawing.Rectangle;

namespace LumaPane
{
    public sealed partial class Overlay
    {
        // The in-window preview is a separate DWM registration on our own WPF
        // HWND. It mirrors only the engine source, never the client or desktop.
        internal sealed class Inset : IDisposable
        {
            private IntPtr registration, source, window;
            private Rectangle lastFrame, lastCrop;
            private int lastAlpha;

            internal void Draw(IntPtr destination, IntPtr image, Rectangle bounds, Rectangle viewport, int strength, string fit)
            {
                Rectangle native;
                if (destination == IntPtr.Zero || image == IntPtr.Zero || bounds.Width < 2 || bounds.Height < 2 ||
                    !GetClientBounds(image, out native)) { Dispose(); return; }
                Rectangle frame, crop;
                Layout(bounds, native.Size, fit, out frame, out crop);
                var clipped = Rectangle.Intersect(frame, viewport);
                if (clipped.Width < 2 || clipped.Height < 2) { Dispose(); return; }
                if (clipped != frame)
                {
                    int left = (clipped.Left - frame.Left) * crop.Width / frame.Width;
                    int top = (clipped.Top - frame.Top) * crop.Height / frame.Height;
                    int right = (clipped.Right - frame.Left) * crop.Width / frame.Width;
                    int bottom = (clipped.Bottom - frame.Top) * crop.Height / frame.Height;
                    crop = Rectangle.FromLTRB(crop.Left + left, crop.Top + top, crop.Left + right, crop.Top + bottom);
                    if (crop.Width <= 0 || crop.Height <= 0) { Dispose(); return; }
                }
                if (window != destination || source != image || registration == IntPtr.Zero)
                {
                    Dispose();
                    CheckDwm("DwmRegisterThumbnail", DwmRegisterThumbnail(destination, image, out registration));
                    window = destination;
                    source = image;
                    lastAlpha = -1;
                }
                int alpha = (Math.Max(0, Math.Min(100, strength)) * 255 + 50) / 100;
                if (clipped == lastFrame && crop == lastCrop && alpha == lastAlpha) return;
                var p = new ThumbnailProperties {
                    Flags = 31, Destination = new Rect(clipped), Source = new Rect(crop),
                    Opacity = (byte)alpha, Visible = 1, ClientOnly = 1
                };
                CheckDwm("DwmUpdateThumbnailProperties", DwmUpdateThumbnailProperties(registration, ref p));
                lastFrame = clipped; lastCrop = crop; lastAlpha = alpha;
            }

            public void Dispose()
            {
                if (registration != IntPtr.Zero) DwmUnregisterThumbnail(registration);
                registration = source = window = IntPtr.Zero;
            }
        }
    }

    internal sealed partial class Shell
    {
        private readonly Overlay.Inset inset = new Overlay.Inset();
        private bool livePreview;
        private int readyQueued;

        private void ObserveRenderer()
        {
            // Avoid waiting for the next 130-950ms tick when a renderer completes.
            // Preserve polling as a fallback and keep all WPF operations on this dispatcher.
            var dispatcher = Ui;
            manager.SourceReady += delegate
            {
                if (dispatcher.HasShutdownStarted ||
                    System.Threading.Interlocked.Exchange(ref readyQueued, 1) != 0) return;
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    System.Threading.Interlocked.Exchange(ref readyQueued, 0);
                    if (disposed || quitting || isolated || !manager.Busy) return;
                    manager.Reconcile();
                    RenderLive();
                    Indicate();
                }));
            };
        }

        private void SetupPreview()
        {
            Btn("Live").Click += (sender, e) =>
            {
                if (livePreview) { StopPreview(); return; }
                if (choice == null || !choice.CanPlay || isolated) return;
                if (!manager.Running) { Notify("请先打开 Wallpaper Engine。"); return; }
                if (settings.Paused) { Notify("请先恢复播放，再试动态预览。"); return; }
                var item = choice;
                if (manager.NeedsConsent(item))
                {
                    int ticket = playRequest;
                    if (Wpf.MessageBox.Show(Window, "预览将运行此网页项目，可能联网或播放声音。\n\n" + item.Title +
                        "\n\n是否允许本次运行期间加载此项目？", "LumaPane · 确认网页壁纸",
                        Wpf.MessageBoxButton.YesNo, Wpf.MessageBoxImage.Question, Wpf.MessageBoxResult.No) != Wpf.MessageBoxResult.Yes ||
                        disposed || ticket != playRequest || choice != item) return;
                    manager.Accept(item);
                }
                try
                {
                    manager.Preview(item);
                    livePreview = true;
                    poll.Interval = TimeSpan.FromMilliseconds(130);
                    RenderLive();
                }
                catch (Exception ex) { StopPreview(); Notify(ex.Message); }
            };
            Get<ScrollViewer>("InspectorScroll").ScrollChanged += (s, e) => RenderLive();
            Get<Border>("DemoFrame").SizeChanged += (s, e) => RenderLive();
            Window.SizeChanged += (s, e) => RenderLive();
            Window.StateChanged += (s, e) => { if (Window.WindowState == Wpf.WindowState.Minimized) StopPreview(); };
            Window.IsVisibleChanged += (s, e) => { if (!Window.IsVisible) StopPreview(); };
        }

        private void StopPreview()
        {
            if (!livePreview) return;
            livePreview = false;
            inset.Dispose();
            if (disposed) return;
            manager.Preview(null);
            Get<Border>("DemoArt").Visibility = Wpf.Visibility.Visible;
            Text("LiveLabel").Text = "动态预览";
            Text("LiveGlyph").Text = "\uE768";
            DrawPreview();
        }

        private static ScreenRect PhysicalBox(Wpf.FrameworkElement visual, ScreenPoint origin)
        {
            var a = visual.PointToScreen(new Wpf.Point(0, 0));
            var b = visual.PointToScreen(new Wpf.Point(visual.ActualWidth, visual.ActualHeight));
            return ScreenRect.FromLTRB((int)Math.Round(a.X) - origin.X, (int)Math.Round(a.Y) - origin.Y,
                (int)Math.Round(b.X) - origin.X, (int)Math.Round(b.Y) - origin.Y);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hwnd, ref ScreenPoint origin);

        private void RenderLive()
        {
            if (!livePreview || disposed) return;
            try
            {
                var area = Get<Border>("DemoFrame");
                if (!Window.IsVisible || !area.IsVisible || settings.Paused) { StopPreview(); return; }
                if (manager.PreviewError != null)
                {
                    string error = manager.PreviewError;
                    StopPreview(); Notify(error); return;
                }
                var image = manager.PreviewFrame;
                bool ready = image != IntPtr.Zero;
                Text("LiveLabel").Text = ready ? "停止预览" : "取消加载";
                Text("LiveGlyph").Text = "\uE71A";
                Text("ModeText").Text = Profile.PageOnly || Profile.UseBase || previewMode == 0 ? "动态原画" :
                    previewMode == 1 ? "浅色预览" : "深色预览";
                Get<Border>("DemoArt").Visibility = ready ? Wpf.Visibility.Hidden : Wpf.Visibility.Visible;
                var hwnd = new WindowInteropHelper(Window).Handle;
                var origin = ScreenPoint.Empty;
                if (!ready || !ClientToScreen(hwnd, ref origin)) { inset.Dispose(); return; }
                inset.Draw(hwnd, image, PhysicalBox(area, origin), PhysicalBox(Get<ScrollViewer>("InspectorScroll"), origin),
                    previewMode == 0 || Profile.PageOnly || Profile.UseBase ? 100 : Profile.Strength, Profile.Fit);
            }
            catch (Exception ex)
            {
                StopPreview();
                Notify("预览不可用 · " + ex.Message);
            }
        }
    }
}
