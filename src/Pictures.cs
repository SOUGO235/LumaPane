using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace LumaPane
{
    internal static class Pictures
    {
        private const long FileLimit = 32L * 1024 * 1024;
        private const long PixelLimit = 64L * 1024 * 1024;

        private static bool ValidSize(int width, int height)
        {
            return width > 0 && height > 0 && width <= 16384 && height <= 16384 &&
                   (long)width * height <= PixelLimit;
        }

        // Use a common scale for both axes. WinForms otherwise clamps each
        // side independently when a portrait source exceeds the desktop height.
        internal static Size Fit(Size original, Size maximum)
        {
            if (original.Width <= 0 || original.Height <= 0) throw new ArgumentOutOfRangeException("original");
            if (maximum.Width <= 0 || maximum.Height <= 0) throw new ArgumentOutOfRangeException("maximum");
            if (original.Width <= maximum.Width && original.Height <= maximum.Height) return original;
            if ((long)original.Width * maximum.Height >= (long)original.Height * maximum.Width)
                return new Size(maximum.Width, Scaled(original.Height, maximum.Width, original.Width));
            return new Size(Scaled(original.Width, maximum.Height, original.Height), maximum.Height);
        }

        private static int Scaled(int value, int numerator, int denominator)
        {
            return Math.Max(1, (int)(((long)value * numerator + denominator / 2) / denominator));
        }

        internal static BitmapSource Read(string path, int width)
        {
            return Read(path, width, PixelLimit);
        }

        // Preserve portrait and square art without stretching it to 16:9.
        // A cover can use one UHD frame's pixels at most, even if both axes
        // of the source are 3840 or larger. Never upscale a small preview.
        internal static BitmapSource Cover(string path, int width)
        {
            return Read(path, Math.Min(width, 3840), 3840L * 2160);
        }

        private static BitmapSource Read(string path, int width, long maxPixels)
        {
            if (String.IsNullOrWhiteSpace(path) || width < 1) return null;
            try
            {
                // Hold a single file open across the metadata and pixel reads.
                // Allow replacement by the updater, but no concurrent in-place writes.
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                           FileShare.Read | FileShare.Delete))
                {
                    if (file.Length == 0 || file.Length > FileLimit) return null;
                    var dec = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation |
                        BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (dec.Frames.Count == 0) return null;
                    var first = dec.Frames[0];
                    int w = first.PixelWidth, h = first.PixelHeight;
                    if (!ValidSize(w, h) || (long)w * h * first.Format.BitsPerPixel > PixelLimit * 32) return null;
                    Size size = Fit(new Size(w, h), new Size(width, width));
                    long pixels = (long)size.Width * size.Height;
                    if (pixels > maxPixels)
                    {
                        double scale = Math.Sqrt((double)maxPixels / pixels);
                        size = new Size(Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
                    }
                    file.Position = 0;
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.StreamSource = file;
                    image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (w != size.Width || h != size.Height)
                    {
                        image.DecodePixelWidth = size.Width;
                        image.DecodePixelHeight = size.Height;
                    }
                    // Make the result independent of both the stream and the
                    // decoding worker before handing it back to the WPF thread.
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    if (!ValidSize(image.PixelWidth, image.PixelHeight) ||
                        (long)image.PixelWidth * image.PixelHeight > maxPixels || !image.CanFreeze) return null;
                    image.Freeze();
                    return image;
                }
            }
            // WIC exposes different exception types for damaged, truncated and
            // unsupported images. A broken preview should not interrupt the catalog.
            catch (Exception) { return null; }
        }

        // Only invoked on a selected catalog cover. Claude receives 240 RGB
        // swatches, no image payload, file name, metadata or wallpaper code.
        internal static string[] ColorGrid(string cover)
        {
            const int w=20,h=12;
            var result=new string[w*h];
            using(var source=ToBitmap(Read(cover,400)))
            using(var tiny=new Bitmap(w,h,PixelFormat.Format24bppRgb))
            using(var g=Graphics.FromImage(tiny))
            using(var edge=new ImageAttributes())
            {
                g.Clear(Color.FromArgb(28,30,38));
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                edge.SetWrapMode(WrapMode.TileFlipXY);
                float scale=Math.Min(source.Width/(float)w,source.Height/(float)h);
                float sw=w*scale,sh=h*scale;
                g.DrawImage(source,new Rectangle(0,0,w,h),(source.Width-sw)*.5f,(source.Height-sh)*.5f,
                    sw,sh,GraphicsUnit.Pixel,edge);
                g.Flush();
                for(int y=0;y<h;y++)
                    for(int x=0;x<w;x++)
                        result[y*w+x]="#"+(tiny.GetPixel(x,y).ToArgb()&0xFFFFFF).ToString("X6");
            }
            return result;
        }

        internal static Bitmap ToBitmap(BitmapSource source)
        {
            if (source == null || !ValidSize(source.PixelWidth, source.PixelHeight))
                throw new InvalidDataException("项目没有可读取的本地封面。");
            // WPF Pbgra32 and GDI+ 32bppPArgb have the same byte order and
            // premultiplied alpha. Copy once, without a PNG encode/decode cycle.
            var pixels = source.Format == PixelFormats.Pbgra32 ? source :
                new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
            var bitmap = new Bitmap(pixels.PixelWidth, pixels.PixelHeight, PixelFormat.Format32bppPArgb);
            try
            {
                var bounds = new Rectangle(Point.Empty, bitmap.Size);
                var bits = bitmap.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    if (bits.Stride < bounds.Width * 4) throw new InvalidDataException("封面像素布局不受支持。");
                    pixels.CopyPixels(System.Windows.Int32Rect.Empty, bits.Scan0,
                        checked(bits.Stride * bounds.Height), bits.Stride);
                }
                finally { bitmap.UnlockBits(bits); }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        internal static void Png(BitmapSource source, Stream output)
        {
            if (source == null) throw new InvalidDataException("项目没有可读取的本地封面。");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source, null, null, null));
            encoder.Save(output);
        }
    }

    // One entry per selected project revision and resolution in the renderer
    // pool. A page-only selection needs neither a Form nor a persistent bitmap.
    internal sealed class CatalogCover
    {
        private readonly string project, source, dependency, revision, preview;
        private readonly bool uhd;
        private readonly object gate = new object();
        private WeakReference<BitmapSource> image;
        private int imageLimit;
        private WeakReference<PageCover> page;

        internal CatalogCover(Wallpaper item, int width)
        {
            project = item.Project;
            source = item.Source;
            dependency = item.DependencyProject;
            revision = item.Revision;
            preview = item.Preview;
            uhd = width == 3840;
        }

        // Only the coordinator requests a page lease. Its lifetime follows the
        // active page streams, even when an ordinary overlay keeps this entry.
        internal PageCover ForPage()
        {
            PageCover result;
            if (page == null || !page.TryGetTarget(out result))
            {
                result = new PageCover(this);
                page = new WeakReference<PageCover>(result);
            }
            return result;
        }

        internal void Verify()
        {
            var fresh = Library.Inspect(project, source, dependency);
            if (String.IsNullOrEmpty(revision) || fresh.Revision != revision || String.IsNullOrEmpty(preview) ||
                !String.Equals(fresh.Preview, preview, StringComparison.OrdinalIgnoreCase))
            {
                lock (gate) image = null;
                throw new InvalidDataException("壁纸封面已变化，请刷新壁纸库。");
            }
        }

        internal BitmapSource Read(bool forPage)
        {
            int limit = uhd ? 3840 : forPage ? 1920 : 2560;
            // A frozen WIC image can serve an overlay and a page concurrently.
            // Hold it weakly so neither consumer pins a second UHD pixel buffer.
            lock (gate)
            {
                Verify();
                BitmapSource bitmap;
                if (imageLimit == limit && image != null && image.TryGetTarget(out bitmap)) return bitmap;
                bitmap = Pictures.Cover(preview, limit);
                if (bitmap == null) throw new InvalidDataException("项目没有可读取的本地封面。");
                // PageCover checks again after the JPEG encode. An overlay
                // publishes this image directly, so check its revision now.
                if (!forPage) Verify();
                imageLimit = limit;
                image = new WeakReference<BitmapSource>(bitmap);
                return bitmap;
            }
        }
    }

    // Preview-only mode never launches code, video or a browser from a project.
    internal sealed class StillWindow : Form
    {
        private readonly Bitmap image;
        internal Bitmap Original { get { return image; } }
        internal StillWindow(Wallpaper wallpaper, int width = 2560) : this(new CatalogCover(wallpaper, width)) { }
        internal StillWindow(CatalogCover cover)
        {
            var img = cover.Read(false);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            var size = Pictures.Fit(new Size(img.PixelWidth, img.PixelHeight), SystemInformation.MaxWindowTrackSize);
            Bounds = new Rectangle(Point.Empty, size);
            Text = "LumaPane cover";
            BackColor = Color.Black;
            image = Pictures.ToBitmap(img);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x080800A0; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!SetLayeredWindowAttributes(Handle, 0, 0, 2))
                throw new InvalidOperationException("无法创建静态预览窗口。");
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x213);
        }
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, int flags);
        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize == image.Size) e.Graphics.DrawImageUnscaled(image, Point.Empty);
            else
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(image, ClientRectangle, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) image.Dispose();
            base.Dispose(disposing);
        }
    }
}
