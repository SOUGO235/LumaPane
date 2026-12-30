using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPane
{
    internal static class Theme
    {
        internal const string ZeroHint = "壁纸不透明度为 0%，无需导出。请调高后再导出静态主题。";

        // Static themes expose a single wallpaper opacity. Prefer the current
        // mode's overall shade or main area over a hidden compatibility slider.
        internal static int Level(Profile profile)
        {
            int amount = profile.PageOnly || profile.PageLayer ? 100 - profile.Shade :
                profile.UseBase ? 100 - profile.PanelOpacity : profile.Strength;
            return Math.Min(85, Math.Max(0, amount));
        }

        internal static string HiddenHint(Profile profile)
        {
            if (profile.PageOnly || profile.PageLayer) return "请调低壁纸遮罩后再导出静态主题。";
            if (profile.UseBase) return profile.BaseRegions ? "请调低主区底色不透明度后再导出静态主题。" :
                "请调低界面底色不透明度后再导出静态主题。";
            return ZeroHint;
        }
        private const string ImagePath = "assets/preview.png";
        private const string Logo = @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 40 40"" width=""256"" height=""256"">
<rect x=""2"" y=""2"" width=""36"" height=""36"" rx=""9"" fill=""#F5F7FF""/>
<g transform=""translate(4.5 4)"">
<path fill=""#8CA5FF"" d=""M1 13Q1 10 4 9L17 3Q21 1 21 5V19Q21 22 18 23L5 29Q1 31 1 27Z""/>
<path fill=""#3159DA"" d=""M10 13Q10 10 13 9L26 3Q30 1 30 5V19Q30 22 27 23L14 29Q10 31 10 27Z""/>
<path fill=""#172E80"" d=""M10 23Q16 15 21 15V19Q21 22 18 23L10 27Z""/>
</g></svg>";

        // Export only a local preview frame. Never copy HTML, scripts, project
        // metadata or original paths into the theme archive.
        internal static void Write(Stream destination, Wallpaper item, int percent)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (item == null) throw new ArgumentNullException("item");
            // Antigravity ignores zero opacity and can display the cover at its
            // default strength. Do not package a wallpaper the user has hidden.
            if (percent <= 0) throw new InvalidDataException(ZeroHint);
            if (!destination.CanWrite || (destination.CanSeek &&
                (destination.Position != 0 || destination.Length != 0)))
                throw new ArgumentException("请选择空白的输出文件。", "destination");

            var fresh = Library.Inspect(item.Project, item.Source, item.DependencyProject);
            if (String.IsNullOrEmpty(fresh.Preview))
                throw new InvalidDataException("项目没有可读取的本地封面。");
            if (String.IsNullOrEmpty(item.Revision) || fresh.Revision != item.Revision)
                throw new InvalidDataException("项目在选择后发生变化，请刷新壁纸库再导出。");
            var picture = Pictures.Read(fresh.Preview, 2560);
            if (picture == null) throw new InvalidDataException("无法解码封面，请检查图像格式。");
            var json = new JavaScriptSerializer();
            decimal level = Math.Min(85, percent) / 100m;
            // WPF's PNG encoder requires a seekable stream. A ZIP entry is
            // write-only. Finish encoding before writing even the first entry.
            using (var png = new MemoryStream())
            {
                Pictures.Png(PixelsOnly(picture), png);
                using (var zip = new ZipArchive(destination, ZipArchiveMode.Create, true, Encoding.UTF8))
                {
                    Add(zip, "plugin.json", json.Serialize(new {
                        name = "lumapane-local", displayName = "LumaPane Local", version = "0.2.3", logo = "assets/logo.svg",
                        description = "A local dark theme with a wallpaper cover for Home and Chat. For personal use on this computer."
                    }));
                    Add(zip, "assets/logo.svg", Logo);
                    Add(zip, "themes/lumapane-local.json", json.Serialize(new {
                        id = "lumapane-local", mode = "dark", label = "LumaPane Local",
                        wallpapers = new {
                            home = new { src = ImagePath, opacity = Math.Min(1m, level * 1.5m) },
                            chat = new { src = ImagePath, opacity = level }
                        }
                    }));
                    using (Stream target = Entry(zip, ImagePath, CompressionLevel.NoCompression))
                        png.WriteTo(target);
                }
            }
        }

        // Construct a fresh raster without embedded comments, profiles, EXIF
        // fields, thumbnails, source DPI or hidden RGB under zero alpha.
        internal static BitmapSource PixelsOnly(BitmapSource image)
        {
            if (image.Format != PixelFormats.Bgra32)
                image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = checked(image.PixelWidth * 4);
            var pixels = new byte[checked(stride * image.PixelHeight)];
            image.CopyPixels(pixels, stride, 0);
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 3] == 0) pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
            return BitmapSource.Create(image.PixelWidth, image.PixelHeight, 96, 96,
                PixelFormats.Bgra32, null, pixels, stride);
        }

        private static Stream Entry(ZipArchive zip, string name, CompressionLevel compression)
        {
            var entry = zip.CreateEntry(name, compression);
            entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            return entry.Open();
        }

        private static void Add(ZipArchive zip, string name, string content)
        {
            using (var w = new StreamWriter(Entry(zip, name, CompressionLevel.Optimal), new UTF8Encoding(false)))
                w.Write(content);
        }
    }
}
