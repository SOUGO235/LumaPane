using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPane.Tests
{
    // WPF can generate and decode these fixtures without opening a window.
    internal static class ThemeTests
    {
        private const string Private = "PrivateFixture_51826";
        private static readonly string[] Files = {
            "plugin.json", "themes/lumapane-local.json", "assets/logo.svg", "assets/preview.png"
        };

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Theme: " + label);
        }

        internal static void Run()
        {
            Profile profile = new Profile { Strength = 0, PageOnly = true, Shade = 28 };
            Check(Theme.Level(profile) == 72, "page shade takes precedence");
            profile.Shade = 0;
            Check(Theme.Level(profile) == 85, "theme cap");
            profile.Strength = 45;
            profile.Shade = 100;
            Check(Theme.Level(profile) == 0 && Theme.HiddenHint(profile).Contains("遮罩"), "hidden page");
            profile.PageOnly = false;
            profile.BaseMode = profile.BaseAllowed = profile.BaseRegions = true;
            profile.PanelOpacity = 100;
            Check(Theme.Level(profile) == 0 && Theme.HiddenHint(profile).Contains("主区"), "opaque main area");
            profile.BaseAllowed = false;
            Check(Theme.Level(profile) == 45, "normal strength");
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = "LumaPane-" + Private + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(temp + "\\", name));
            Directory.CreateDirectory(root);
            try
            {
                string cover = Path.Combine(root, "source.png");
                var metadata = new BitmapMetadata("png");
                metadata.SetQuery("/tEXt/{str=Comment}", Private);
                var pixels = new byte[] { 24, 45, 219, 255, 39, 148, 77, 0 };
                var image = BitmapSource.Create(2, 1, 144, 144, PixelFormats.Bgra32, null, pixels, 8);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image, null, metadata, null));
                using (var output = File.Create(cover)) encoder.Save(output);
                Check(Encoding.ASCII.GetString(File.ReadAllBytes(cover)).Contains(Private), "fixture metadata");

                string project = Path.Combine(root, "project.json");
                string html = Path.Combine(root, "index.html");
                File.WriteAllText(project, new JavaScriptSerializer().Serialize(new {
                    type = "web", title = Private, description = root, file = "index.html", preview = "source.png"
                }));
                File.WriteAllText(html, "<script>throw new Error('" + Private + "')</script>");
                Wallpaper item = Library.Inspect(project, "custom");
                Check(item.CanPlay && item.RequiresWebConsent, "web fixture");
                Reject(item, "negative opacity", Int32.MinValue);
                Reject(item, "hidden wallpaper", 0);
                CheckArchive(item, 1, 0.01m);
                CheckArchive(item, 18, 0.18m);
                CheckArchive(item, 52, 0.52m);
                CheckArchive(item, 85, 0.85m);
                CheckArchive(item, Int32.MaxValue, 0.85m);

                File.AppendAllText(project, "\n");
                Reject(item, "changed project");
                File.WriteAllText(cover, "not an image");
                Reject(Library.Inspect(project, "custom"), "invalid image");
                File.Delete(cover);
                Reject(Library.Inspect(project, "custom"), "missing image");
            }
            finally
            {
                if (Directory.Exists(root) && Path.GetDirectoryName(root).TrimEnd('\\') == temp &&
                    Path.GetFileName(root) == name && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }

        private static void Reject(Wallpaper item, string label, int percent = 18)
        {
            using (var dest = new MemoryStream())
            {
                try { Theme.Write(dest, item, percent); }
                catch (InvalidDataException ex)
                {
                    Check(dest.CanWrite && dest.Length == 0, "partial output for " + label);
                    if (percent <= 0) Check(ex.Message == Theme.ZeroHint, "unexpected opacity message");
                    return;
                }
                throw new InvalidOperationException("Theme accepted " + label);
            }
        }

        private static void CheckArchive(Wallpaper item, int percent, decimal level)
        {
            using (var dest = new MemoryStream())
            {
                Theme.Write(dest, item, percent);
                Check(dest.CanWrite && dest.Length > 0, "destination stays open");
                dest.Position = 0;
                using (var zip = new ZipArchive(dest, ZipArchiveMode.Read, true))
                {
                    Check(zip.Entries.Count == Files.Length && Files.All(f => zip.GetEntry(f) != null), "fixed filenames only");
                    var data = new Dictionary<string, byte[]>();
                    foreach (var entry in zip.Entries)
                    {
                        using (var input = entry.Open())
                        using (var raw = new MemoryStream())
                        {
                            input.CopyTo(raw);
                            byte[] contents = raw.ToArray();
                            Check(!Encoding.UTF8.GetString(contents).Contains(Private) &&
                                  !Encoding.Unicode.GetString(contents).Contains(Private), "leaked source metadata");
                            data.Add(entry.FullName, contents);
                        }
                    }
                    var parser = new JavaScriptSerializer();
                    var manifest = (Dictionary<string, object>)parser.DeserializeObject(Encoding.UTF8.GetString(data[Files[0]]));
                    Check((string)manifest["name"] == "lumapane-local" && (string)manifest["logo"] == Files[2], "manifest");
                    var theme = (Dictionary<string, object>)parser.DeserializeObject(Encoding.UTF8.GetString(data[Files[1]]));
                    Check((string)theme["mode"] == "dark" && (string)theme["id"] == "lumapane-local", "dark theme");
                    var wallpapers = (Dictionary<string, object>)theme["wallpapers"];
                    foreach (string view in new[] { "home", "chat" })
                    {
                        var style = (Dictionary<string, object>)wallpapers[view];
                        Check((string)style["src"] == Files[3], view + " resource");
                        decimal opacity = Convert.ToDecimal(style["opacity"]);
                        Check(opacity > 0m && opacity <= 1m, view + " supported opacity");
                        Check(opacity == (view == "chat" ? level : Math.Min(1m, level * 1.5m)), view + " opacity");
                    }
                    using (var png = new MemoryStream(data[Files[3]]))
                    {
                        var decoder = new PngBitmapDecoder(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        BitmapSource raster = decoder.Frames[0];
                        Check(raster.PixelWidth == 2 && raster.PixelHeight == 1 && Math.Abs(raster.DpiX - 96) < 0.1,
                            "PNG dimensions and normalized DPI");
                        if (raster.Format != PixelFormats.Bgra32)
                            raster = new FormatConvertedBitmap(raster, PixelFormats.Bgra32, null, 0);
                        byte[] actual = new byte[8];
                        raster.CopyPixels(actual, 8, 0);
                        Check(actual.SequenceEqual(new byte[] { 24, 45, 219, 255, 0, 0, 0, 0 }), "visible pixels only");
                    }
                }
            }
        }
    }
}
