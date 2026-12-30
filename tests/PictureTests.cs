using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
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
            string manifest = Path.Combine(root, "project.json");
            try
            {
                Decode(path);
                File.WriteAllText(manifest, @"{""preview"":""synthetic.png""}");
                PageCovers(path, manifest);
                SharedCover(path, manifest);
                ReleaseFrameBuffers();
                NoisyPageFrames();
                AnimatedGif(path);
                InvalidFiles(path);
            }
            finally
            {
                File.Delete(manifest);
                File.Delete(path);
                Directory.Delete(root);
            }
        }

        private static void PagePacket(ArraySegment<byte> bytes, Size expected)
        {
            Check(bytes.Array != null && bytes.Offset == 0 && bytes.Count >= 4 && bytes.Count <= PageJpeg.MaxBytes &&
                bytes.Array[0] == 0xff && bytes.Array[1] == 0xd8 &&
                bytes.Array[bytes.Count - 2] == 0xff && bytes.Array[bytes.Count - 1] == 0xd9,
                "complete JPEG packet within the page transport limit");
            using (var input = new MemoryStream(bytes.Array, bytes.Offset, bytes.Count, false))
            using (var image = Image.FromStream(input))
                Check(image.RawFormat.Guid == ImageFormat.Jpeg.Guid && image.Size == expected,
                    "page packet dimensions " + expected);
        }

        private static void PageCovers(string path, string manifest)
        {
            Check(PageJpeg.MaxBytes == 3 * 1024 * 1024, "UHD must not raise the packet ceiling");
            var uhd = new Size(3840, 2160);
            // Blank, indexed synthetic inputs keep these tests small on 32-bit Windows.
            foreach (var size in new[] { uhd, new Size(2160, 3840), new Size(3840, 3840), new Size(177, 84) })
            {
                using (var image = new Bitmap(size.Width, size.Height, PixelFormat.Format1bppIndexed))
                    image.Save(path, ImageFormat.Bmp);
                var project = Library.Inspect(manifest, "custom");
                // A square cover is limited to the UHD pixel count, never stretched or enlarged.
                PagePacket(new CatalogCover(project, 3840).ForPage().Read(),
                    size.Width == size.Height ? new Size(2880, 2880) : size);
                if (size == uhd)
                {
                    PagePacket(new CatalogCover(project, 1920).ForPage().Read(), new Size(1920, 1080));
                    PagePacket(new CatalogCover(project, Int32.MaxValue).ForPage().Read(), new Size(1920, 1080));
                }
            }
        }

        private static void RejectCover(PageCover page, string reason)
        {
            try { page.Read(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Pictures: " + reason);
        }

        private static void SharedCover(string path, string manifest)
        {
            var project = Library.Inspect(manifest, "custom");
            var source = new CatalogCover(project, 3840);
            var window = source.Read(false);
            var first = source.ForPage();
            var second = source.ForPage();
            Check(ReferenceEquals(first, second), "page views must share an active source");
            var one = Task.Run(() => first.Read());
            var two = Task.Run(() => second.Read());
            Task.WaitAll(one, two);
            var packet = one.Result;
            Check(ReferenceEquals(packet.Array, two.Result.Array) && packet.Count == packet.Array.Length,
                "a single compact JPEG for both pages");
            Check(ReferenceEquals(window, source.Read(true)), "reuse the same frozen UHD decode for an overlay");

            string original = File.ReadAllText(manifest);
            File.WriteAllText(manifest, @"{""preview"":""synthetic.png"",""title"":""changed""}");
            RejectCover(first, "stale JPEG after project change");
            Check(!second.HasPacket, "all views must observe invalidation");
            File.WriteAllText(manifest, original);
            Check(!ReferenceEquals(packet.Array, second.Read().Array), "invalidation must release the old packet");
            var retry = new CatalogCover(project, 3840).ForPage();
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                RejectCover(retry, "inaccessible cover");
            PagePacket(retry.Read(), new Size(177, 84));
            File.Delete(path);
            RejectCover(second, "removed cover");
        }

        private static void ReleaseFrameBuffers()
        {
            var chars = new char[512 * 1024];
            var bytes = new byte[chars.Length + 64];
            var oldChars = chars;
            var oldBytes = bytes;
            chars[chars.Length - 1] = 'Z';
            bytes[bytes.Length - 1] = 1;
            CodexStyle.ReleasePacket(ref chars, ref bytes);
            Check(chars == null && bytes == null && oldChars[oldChars.Length - 1] == 0 &&
                oldBytes[oldBytes.Length - 1] == 0, "drop page packet capacity after hide or still draw");
            CodexStyle.ReleasePacket(ref chars, ref bytes);
        }

        private static void AddNoise(Bitmap image)
        {
            var random = new Random(7843);
            byte[] row = new byte[image.Width * 3];
            var bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.WriteOnly,
                PixelFormat.Format24bppRgb);
            try
            {
                for (int y = 0; y < image.Height; ++y)
                {
                    random.NextBytes(row);
                    Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, bits.Stride * y), row.Length);
                }
            }
            finally { image.UnlockBits(bits); }
        }

        private static void NoisyPageFrames()
        {
            // Nothing from a display or a real wallpaper is read or stored.
            using (var encoder = new PageJpeg())
            using (var buffer = new MemoryStream())
            {
                using (var image = new Bitmap(3840, 2160, PixelFormat.Format24bppRgb))
                {
                    AddNoise(image);
                    image.Save(buffer, ImageFormat.Jpeg);
                    Check(buffer.Length > PageJpeg.MaxBytes, "exercise the oversize JPEG path");
                    PagePacket(encoder.Encode(image, buffer), image.Size);
                    PagePacket(encoder.Encode(image, buffer), image.Size);
                }
                using (var small = new Bitmap(320, 180, PixelFormat.Format24bppRgb))
                {
                    AddNoise(small);
                    int reduced = encoder.Encode(small, buffer).Count;
                    for (int i = 0; i < 72; ++i) encoder.Encode(small, buffer);
                    var recovered = encoder.Encode(small, buffer);
                    Check(recovered.Count > reduced, "quality recovers after sustained packet headroom");
                    PagePacket(recovered, small.Size);
                }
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
