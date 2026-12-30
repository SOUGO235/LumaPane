using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace LumaPane
{
    // Use local, registered package artwork or an installed desktop executable's
    // icon resource. No logo files are bundled and no client needs to be started.
    internal static class AppIcons
    {
        // The picker and desktop can ask for the same icon many times. Keep
        // only frozen, successful reads in memory. Hits never wait on disk I/O.
        private static readonly Dictionary<string, BitmapSource> Cache =
            new Dictionary<string, BitmapSource>(StringComparer.Ordinal);
        private static readonly object LoadGate = new object();

        internal static string Png(string id)
        {
            try
            {
                var source = Get(id, 64);
                if (source == null) return "";
                using (var png = new MemoryStream())
                {
                    Pictures.Png(source, png);
                    return Convert.ToBase64String(png.ToArray());
                }
            }
            catch (Exception) { return ""; }
        }

        internal static BitmapSource Get(string app, int pixels)
        {
            if (pixels < 1 || !PluginApi.Host(app)) return null;
            pixels = Math.Min(256, pixels);
            string key = app + pixels.ToString(CultureInfo.InvariantCulture);
            BitmapSource cached;
            lock (Cache) if (Cache.TryGetValue(key, out cached)) return cached;
            // Concurrent resource reads of a large desktop EXE can exhaust the
            // 32-bit address space. Serialize misses and recheck after waiting.
            lock (LoadGate)
            {
                lock (Cache) if (Cache.TryGetValue(key, out cached)) return cached;
                var image = Load(app, pixels);
                if (image == null || !image.IsFrozen) return null;
                try { image = StandardDpi(image); }
                catch (Exception) { return null; } // A failed conversion must not prevent opening the picker.
                lock (Cache)
                {
                    if (Cache.Count >= 12) Cache.Clear();
                    Cache.Add(key, image);
                }
                return image;
            }
        }

        private static BitmapSource StandardDpi(BitmapSource image)
        {
            // MSIX assets report different DPI values. Preserve the original
            // pixels, palette and transparent insets while matching WPF units.
            if (image.DpiX == 96 && image.DpiY == 96) return image;
            int stride = (image.PixelWidth * image.Format.BitsPerPixel + 31) / 32 * 4;
            var bytes = new byte[checked(stride * image.PixelHeight)];
            image.CopyPixels(bytes, stride, 0);
            var source = BitmapSource.Create(image.PixelWidth, image.PixelHeight, 96, 96,
                image.Format, image.Palette, bytes, stride);
            source.Freeze();
            return source;
        }

        private static BitmapSource Load(string app, int pixels)
        {
            if (app == "codex" || app == "claude")
            {
                try
                {
                    string family = app == "codex" ? "OpenAI.Codex_2p2nqsd0c76g0" : "Claude_pzs8sxrjxfjjc";
                    BitmapSource packaged = FromPackage(app, family, pixels);
                    if (packaged != null) return packaged;
                }
                catch (Exception) { } // Older Windows release or an app being updated.
            }

            string name = app == "codex" ? "Codex" : app == "claude" ? "Claude" :
                app == "deepseek" ? "DeepSeek Harness" : "Antigravity";
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var root in new[] { Path.Combine(local, "Programs"), programs, local })
            {
                try
                {
                    if (!Local(root)) continue;
                    string path = Path.Combine(root, name, name + ".exe");
                    if (!File.Exists(path)) continue;
                    var info = FileVersionInfo.GetVersionInfo(path);
                    string host;
                    if (Targets.Identify("Chrome_WidgetWin_1", Path.GetFileName(path), null,
                        info.ProductName, info.CompanyName, out host) != app) continue;
                    var icon = Extract(path, pixels);
                    if (icon != null) return icon;
                }
                catch (Exception) { } // Missing, inaccessible or malformed resource.
            }
            return null;
        }

        private static bool Local(string root)
        {
            return !String.IsNullOrEmpty(root) && root.Length > 2 && root[1] == ':' && root[2] == '\\';
        }

        private static BitmapSource FromPackage(string app, string family, int pixels)
        {
            // Resolve the registered version, including installations on a secondary
            // drive, without searching WindowsApps or depending on a version suffix.
            const int insufficientBuffer = 122;
            uint count = 0, chars = 0;
            if (GetPackagesByPackageFamily(family, ref count, null, ref chars, IntPtr.Zero) != insufficientBuffer ||
                count == 0 || count > 128 || chars == 0 || chars > 65536) return null;
            var names = new IntPtr[count];
            IntPtr buffer = Marshal.AllocHGlobal((int)chars * 2);
            try
            {
                if (GetPackagesByPackageFamily(family, ref count, names, ref chars, buffer) != 0) return null;
                for (int i = 0; i < count; i++)
                {
                    string fullName = Marshal.PtrToStringUni(names[i]);
                    uint size = 0;
                    if (GetPackagePathByFullName(fullName, ref size, null) != insufficientBuffer ||
                        size < 2 || size > 32768) continue;
                    var path = new StringBuilder((int)size);
                    if (GetPackagePathByFullName(fullName, ref size, path) != 0 || !Local(path.ToString())) continue;
                    string root = path.ToString();
                    // "lightunplated" is the original dark mark for a light taskbar.
                    foreach (int edge in new[] { pixels, 256 })
                    {
                        string asset = Path.Combine(root, "Assets", "Square44x44Logo.targetsize-" +
                            edge + "_altform-lightunplated.png");
                        if (!File.Exists(asset)) continue;
                        var image = Pictures.Read(asset, pixels);
                        if (image != null && image.PixelWidth == image.PixelHeight) return image;
                    }
                    string exe = Path.Combine(root, "app", app == "codex" ? "ChatGPT.exe" : "Claude.exe");
                    if (!File.Exists(exe) && app == "codex") exe = Path.Combine(root, "app", "Codex.exe");
                    if (File.Exists(exe))
                    {
                        BitmapSource result = Extract(exe, pixels);
                        if (result != null) return result;
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return null;
        }

        private static BitmapSource Extract(string file, int pixels)
        {
            IntPtr icon;
            uint resource;
            if (PrivateExtractIcons(file, 0, pixels, pixels, out icon, out resource, 1, 0) != 1 ||
                icon == IntPtr.Zero) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DestroyIcon(icon); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagesByPackageFamily(string family, ref uint count,
            [Out] IntPtr[] names, ref uint chars, IntPtr buffer);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagePathByFullName(string fullName, ref uint chars, StringBuilder path);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int width, int height,
            out IntPtr icon, out uint resource, uint count, uint flags);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    }
}
