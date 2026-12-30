using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LumaPane.Tests
{
    internal static partial class LightPainterTests
    {
        // A grey one-pixel stroke cannot expose a hollow tinted glyph or a
        // broken solid button. Exercise both with the final composite.
        private static void CompactToolbar(LightPainter painter)
        {
            var size = new Size(534, 152);
            var area = new Rectangle(3, 5, 525, 143);
            var page = new byte[size.Width * size.Height * 4];
            var backing = new byte[page.Length];
            IntPtr client = IntPtr.Zero, wall = IntPtr.Zero, target = IntPtr.Zero, stage = IntPtr.Zero, view = IntPtr.Zero;
            using (var map = new LightPainter.InkMap())
            using (var canvas = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(canvas))
            using (var font = new Font("Microsoft YaHei UI", 26, GraphicsUnit.Pixel))
            try
            {
                client = Texture(size, 8, 87, false);
                wall = Texture(size, 8, 87, false);
                target = Texture(area.Size, 32, 87, false);
                stage = Texture(area.Size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Toolbar RTV");
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var panel = Color.FromArgb(50, 50, 49);
                using (var warm = new SolidBrush(Color.FromArgb(227, 197, 185)))
                using (var cool = new SolidBrush(Color.FromArgb(185, 197, 227)))
                using (var grey = new SolidBrush(Color.FromArgb(125, 125, 125)))
                using (var fill = new SolidBrush(Color.FromArgb(217, 217, 216)))
                using (var glyph = new SolidBrush(panel))
                using (var pen = new Pen(panel, 3.5f))
                for (int phase = 0; phase < 8; phase++)
                {
                    // Walk all eight phases of the coarser grid in both axes.
                    int y = 88 + phase, disk = 395 + phase, gear = 267 - phase;
                    g.ResetTransform();
                    g.Clear(panel);
                    g.TranslateTransform(area.Left, area.Top);
                    g.DrawString("完全访问", font, warm, 18 + phase, y - 19);
                    g.DrawString("Aa", font, cool, 153 + phase, y - 19);
                    g.FillEllipse(grey, gear - 21, y - 21, 42, 42);
                    g.FillEllipse(glyph, gear - 10, y - 10, 20, 20);
                    g.FillEllipse(fill, disk - 28, y - 28, 56, 56);
                    if (phase % 2 == 0)
                    {
                        for (int i = -2; i <= 2; ++i)
                        {
                            int half = 14 - Math.Abs(i) * 4;
                            g.DrawLine(pen, disk + i * 7, y - half, disk + i * 7, y + half);
                        }
                    }
                    else
                    {
                        g.DrawLines(pen, new[] { new Point(disk - 13, y), new Point(disk, y - 13), new Point(disk + 13, y) });
                        g.FillRectangle(glyph, disk - 2, y - 12, 4, 27);
                    }
                    // The 28-pixel version has little flat area left next to
                    // the symbol. Check its fill and cutout independently.
                    int small = 326 + phase;
                    g.FillEllipse(fill, small-14, y-14, 28, 28);
                    g.FillRectangle(glyph, small-1, y-6, 2, 13);
                    using (var stem = new Pen(panel, 2))
                        g.DrawLines(stem, new[] { new Point(small-6,y), new Point(small,y-6), new Point(small+6,y) });
                    // A solid full-width strip should still receive the wallpaper.
                    g.FillRectangle(fill, 0, 0, area.Width, 18);
                    g.FillRectangle(Brushes.DodgerBlue, 476, y - 10, 3, 20);
                    var bits = canvas.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, canvas.PixelFormat);
                    try { Marshal.Copy(bits.Scan0, page, 0, page.Length); }
                    finally { canvas.UnlockBits(bits); }
                    foreach (bool light in new[] { false, true })
                    {
                        for (int i = 0; i < page.Length; i += 4)
                        {
                            if (light) for (int k = 0; k < 3; ++k) page[i+k] = (byte)(255 - page[i+k]);
                            backing[i] = 22;
                            backing[i+1] = 31;
                            backing[i+2] = 201;
                            backing[i+3] = 255;
                        }
                        WritePixels(wall, backing, size);
                        WritePixels(client, page, size);
                        var profile = new Profile { Strength = 85, Fit = "stretch", BottomFade = 73, TextColor = light ? "#111111" : "#FFFFFF" };
                        int choice = light ? Color.FromArgb(17,17,17).ToArgb() : Color.White.ToArgb();
                        for (int mode = 0; mode < 3; mode++)
                        {
                            profile.ProtectText = mode != 0;
                            profile.AutoText = mode == 2;
                            if (profile.AutoText) { profile.TextColor = ""; choice = Color.White.ToArgb(); }
                            var style = new ReadingStyle(profile, area, size, choice);
                            painter.PaintReading(wall, client, size, view, style, map, mode == 0);
                            var output = ReadPixels(target, stage, area.Size);
                            int smallFill = 0, smallBody = 0, smallStem = 0, smallHits = 0;
                            int centers = 0, filled = 0, ring = 0, ringHits = 0, body = 0, bodyHits = 0, holes = 0, holeHits = 0;
                            for (int dy = -26; dy <= 26; ++dy)
                            for (int x = 4; x <= disk + 26; ++x)
                            {
                                int src = 4 * ((y + dy + area.Top) * size.Width + x + area.Left);
                                int dst = 4 * ((y + dy) * area.Width + x);
                                int value = light ? 255 - page[src+1] : page[src+1];
                                int painted = light ? 255 - output[dst+1] : output[dst+1];
                                if (x < 214 && value >= 186) { centers++; if (painted >= 192) filled++; }
                                if (Math.Abs(x - gear) <= 21 && value >= 120) { ring++; if (painted >= 110) ringHits++; }
                                if ((x-small)*(x-small) + dy*dy <= 12*12)
                                {
                                    if (value >= 210) { smallBody++; if (painted >= 185) smallFill++; }
                                    if (value <= 56) { smallStem++; if (painted <= 87) smallHits++; }
                                }
                                if ((x-disk)*(x-disk) + dy*dy > 26*26) continue;
                                if (value >= 210) { body++; if (painted >= 185) bodyHits++; }
                                if (value <= 56) { holes++; if (painted <= 87) holeHits++; }
                            }
                            string where = " phase=" + phase + " light=" + light + " mode=" + mode;
                            Require(centers > 80 && filled >= centers * .98, "hollow tinted text " + filled + "/" + centers + where);
                            Require(ring > 800 && ringHits >= ring * .98, "broken icon " + ringHits + "/" + ring + where);
                            Require(smallBody > 300 && smallFill >= smallBody * .96,
                                "compact button fill " + smallFill + "/" + smallBody + where);
                            Require(smallStem > 15 && smallHits >= smallStem * .95,
                                "compact symbol " + smallHits + "/" + smallStem + where);
                            Require(body > 1200 && bodyHits >= body * .98, "missing button fill " + bodyHits + "/" + body + where);
                            Require(holes > 90 && holeHits >= holes * .98, "arrow or voice symbol lost " + holeHits + "/" + holes + where);
                            int strip = (8 * area.Width + 250) * 4, link = (y * area.Width + 477) * 4;
                            Require(output[strip+2] - output[strip] >= 140, "strip mistaken for a button" + where);
                            if (profile.ProtectText)
                                Require(Math.Abs(output[link+2] - output[link]) >= 185, "accent recoloured" + where);
                        }
                    }
                }
                Console.WriteLine("Warm/cool glyph cores, round buttons, inner symbols, accent and strip across both themes and all grid phases OK");
            }
            finally
            {
                Release(ref view); Release(ref target); Release(ref client); Release(ref wall); Release(ref stage);
            }
        }
    }
}
