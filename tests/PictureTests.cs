using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace LumaPane.Tests
{
    // Synthetic images only. No Form, HWND, display capture or installed library.
    internal static class PictureTests
    {
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Pictures: " + label);
        }

        internal static void Run()
        {
            Sizing();
            Alpha();
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "LumaPane-Pictures-" + Guid.NewGuid().ToString("N"))).FullName;
            string path = Path.Combine(root, "synthetic.png");
            try
            {
                Decode(path);
                AnimatedGif(path);
                InvalidFiles(path);
            }
            finally
            {
                File.Delete(path);
                Directory.Delete(root);
            }
        }

        private static void AnimatedGif(string path)
        {
            var encoder = new GifBitmapEncoder();
            foreach (var pixel in new[] { new byte[] { 0, 0, 255, 255 }, new byte[] { 255, 0, 0, 255 } })
            {
                var src = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Pbgra32, null, pixel, 4);
                encoder.Frames.Add(BitmapFrame.Create(src));
            }
            using (var file = File.Create(path)) encoder.Save(file);
            using (var bmp = Pictures.ToBitmap(Pictures.Read(path, 64)))
                Check(bmp.GetPixel(0, 0).R > 240, "static preview uses first animated GIF frame");
        }

        private static void Sizing()
        {
            Check(Pictures.Fit(new Size(1440, 2560), new Size(3870, 2430)) == new Size(1367, 2430), "portrait");
            Check(Pictures.Fit(new Size(2560, 1440), new Size(1920, 1080)) == new Size(1920, 1080), "landscape");
            Check(Pictures.Fit(new Size(2, 3), new Size(100, 100)) == new Size(2, 3), "no enlargement");
            Check(Pictures.Fit(new Size(1, 16384), new Size(96, 96)) == new Size(1, 96), "thin strip");
            var random = new Random(1607);
            for (int i = 0; i < 2500; ++i)
            {
                var original = new Size(random.Next(1, 16385), random.Next(1, 16385));
                var limit = new Size(random.Next(1, 4097), random.Next(1, 4097));
                var actual = Pictures.Fit(original, limit);
                Check(actual.Width >= 1 && actual.Height >= 1 && actual.Width <= limit.Width &&
                      actual.Height <= limit.Height && actual.Width <= original.Width &&
                      actual.Height <= original.Height, "fit bounds");
                Check(Math.Abs((long)actual.Width * original.Height - (long)actual.Height * original.Width)
                      <= Math.Max(original.Width, original.Height), "aspect ratio within one pixel");
            }
        }

        private static void Alpha()
        {
            byte[] straight = { 0, 0, 255, 255, 0, 255, 0, 128, 255, 0, 0, 0, 255, 0, 0, 255 };
            byte[] premultiplied = { 0, 0, 255, 255, 0, 128, 0, 128, 0, 0, 0, 0, 255, 0, 0, 255 };
            foreach (bool direct in new[] { false, true })
            {
                var src = BitmapSource.Create(2, 2, 96, 96, direct ? PixelFormats.Pbgra32 : PixelFormats.Bgra32,
                    null, direct ? premultiplied : straight, 8);
                src.Freeze();
                using (var bmp = Pictures.ToBitmap(src))
                {
                    Check(bmp.PixelFormat == PixelFormat.Format32bppPArgb, "premultiplied output");
                    Check(bmp.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb(), "top left");
                    Color c = bmp.GetPixel(1, 0);
                    Check(c.A == 128 && c.R == 0 && c.G >= 254 && c.B == 0, "half alpha");
                    Check(bmp.GetPixel(0, 1).A == 0 && bmp.GetPixel(1, 1).ToArgb() == Color.Blue.ToArgb(),
                          "row order and transparent pixel");
                }
            }
        }

        private static void Decode(string path)
        {
            using (var bmp = new Bitmap(177, 84))
            {
                using (var g = Graphics.FromImage(bmp)) g.Clear(Color.FromArgb(239, 80, 60));
                foreach (var format in new[] { ImageFormat.Bmp, ImageFormat.Gif, ImageFormat.Jpeg, ImageFormat.Png })
                {
                    bmp.Save(path, format);
                    var src = Task.Run(() => Pictures.Read(path, 59)).GetAwaiter().GetResult();
                    Check(src != null && src.IsFrozen && src.PixelWidth == 59 && src.PixelHeight == 28,
                          "worker decode " + format);
                    File.Delete(path);
                    using (var decoded = Pictures.ToBitmap(src))
                        Check(decoded.GetPixel(22, 14).R > 190, "usable after closing the file " + format);
                }
            }
            using (var portrait = new Bitmap(36, 64)) portrait.Save(path, ImageFormat.Png);
            Parallel.For(0, 12, i =>
            {
                var src = Pictures.Read(path, 32);
                Check(src != null && src.PixelWidth == 18 && src.PixelHeight == 32 && src.IsFrozen, "parallel readers");
            });
            using (var stream = new MemoryStream())
            {
                Pictures.Png(Pictures.Read(path, 1000), stream);
                stream.Position = 0;
                using (var exported = new Bitmap(stream))
                    Check(exported.Size == new Size(36, 64), "theme PNG original dimensions");
            }
            Check(Pictures.Read(path, 0) == null && Pictures.Read(path, -1) == null, "invalid requests");
        }

        private static void InvalidFiles(string path)
        {
            File.Delete(path);
            Check(Pictures.Read(path, 64) == null && Pictures.Read(null, 64) == null, "missing");
            File.WriteAllBytes(path, new byte[0]);
            Check(Pictures.Read(path, 64) == null, "empty file");
            File.WriteAllBytes(path, new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72 });
            Check(Pictures.Read(path, 64) == null, "truncated PNG");
            using (var stream = File.Create(path)) stream.SetLength(32L * 1024 * 1024 + 1);
            Check(Pictures.Read(path, 64) == null, "oversized file");
            using (var strip = new Bitmap(16385, 1)) strip.Save(path, ImageFormat.Png);
            Check(Pictures.Read(path, 64) == null, "oversized dimension");
            bool rejected = false;
            try { Pictures.ToBitmap(null); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "null static source");
        }
    }
}
