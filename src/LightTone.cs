using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPane
{
    // The preview uses the same white removal and chroma curve as the GPU pass.
    // Only the wallpaper is processed. Each target then controls its own weight.
    internal static class LightTone
    {
        internal static int Weight(int percent)
        {
            double a = Math.Min(100, Math.Max(0, percent)) / 100.0;
            // Bring out faded colors at low settings. Keep the upper range
            // linear so the strongest presets still have predictable steps.
            return (int)Math.Round(100 * (a + 2.4 * a * (1 - a) * Math.Max(0, .52 - a)));
        }

        private static double Channel(double c, double y)
        {
            double s = Math.Max(0, Math.Min(1, (c - y) * 1.82 + y));
            return s * (.67 + .33 * s);
        }

        internal static void Premultiply(byte[] bgra)
        {
            for (int i = 0; i < bgra.Length; i += 4)
            {
                double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
                double y = r * .2126 + g * .7152 + b * .0722;
                r = Channel(r, y); g = Channel(g, y); b = Channel(b, y);
                double m = Math.Min(r, Math.Min(g, b));
                r -= m; g -= m; b -= m;
                double t = Math.Max(0, Math.Min(1, (r * .2126 + g * .7152 + b * .0722 - .32) / .62));
                double k = bgra[i + 3] * (1 - .21 * t * t * (3 - 2 * t));
                bgra[i] = (byte)(k * b + .5);
                bgra[i + 1] = (byte)(k * g + .5);
                bgra[i + 2] = (byte)(k * r + .5);
                bgra[i + 3] = (byte)(k * (1 - m) + .5);
            }
        }

        internal static BitmapSource Preview(BitmapSource source)
        {
            if (source == null) return null;
            int width = source.PixelWidth, height = source.PixelHeight;
            var input = source.Format == PixelFormats.Bgra32 ? source :
                new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[checked(width * height * 4)];
            input.CopyPixels(pixels, width * 4, 0);
            Premultiply(pixels);
            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
            result.Freeze();
            return result;
        }
    }
}
