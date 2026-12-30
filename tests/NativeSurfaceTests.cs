using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LumaPane.Tests
{
    internal static partial class LightPainterTests
    {
        // All pixels in this test come from these drawing commands. The nested
        // preview uses the result of the first pass as an ordinary bitmap.
        private static byte[] SamplePage(Size size, int phase, bool light, byte[] preview)
        {
            var area = new Rectangle(Point.Empty, size);
            var page = new byte[size.Width * size.Height * 4];
            using (var canvas = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(canvas))
            using (var bg = new SolidBrush(light ? Color.FromArgb(238,238,240) : Color.FromArgb(21,21,24)))
            using (var fg = new SolidBrush(light ? Color.FromArgb(26,26,31) : Color.FromArgb(242,242,245)))
            using (var dim = new SolidBrush(light ? Color.FromArgb(218,218,220) : Color.FromArgb(41,41,44)))
            using (var face = new Font("Segoe UI", 23, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.Clear(bg.Color);
                g.TranslateTransform(phase, -phase);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString("Profile    /    Image preview", face, fg, 30, 16);
                if (preview != null)
                {
                    using (var source = new Bitmap(size.Width, size.Height, canvas.PixelFormat))
                    {
                        var bits = source.LockBits(area, ImageLockMode.WriteOnly, source.PixelFormat);
                        try { Marshal.Copy(preview, 0, bits.Scan0, preview.Length); }
                        finally { source.UnlockBits(bits); }
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(source, new Rectangle(106, 76, 786, 530), area, GraphicsUnit.Pixel);
                    }
                }
                else
                {
                    // Neutral face, eyes in the panel colour, badge, caption,
                    // light/dark action pill and a low-contrast activity chart.
                    g.FillEllipse(Brushes.Gray, 80, 78, 200, 200);
                    g.FillEllipse(fg, 106, 98, 148, 158);
                    g.FillEllipse(bg, 132, 146, 26, 34);
                    g.FillEllipse(bg, 202, 146, 26, 34);
                    using (var line = new Pen(bg, 6)) g.DrawArc(line, 144, 160, 72, 60, 14, 152);
                    g.FillEllipse(Brushes.OrangeRed, 233, 83, 43, 43);
                    g.DrawString("Sample name", face, fg, 105, 295);
                    for (int i = 0; i < 3; ++i)
                    {
                        g.FillRectangle(Brushes.Gainsboro, 41 + i*92, 353, 88, 64);
                        g.FillRectangle(i == 0 ? Brushes.CadetBlue : Brushes.DimGray, 46 + i*92, 358, 78, 23);
                        g.FillRectangle(Brushes.Gray, 46 + i*92, 387, 33, 23);
                    }
                    g.FillRectangle(fg, 80, 454, 200, 58);
                    g.FillEllipse(fg, 51, 454, 58, 58);
                    g.FillEllipse(fg, 251, 454, 58, 58);
                    g.DrawString("View profile    >", face, bg, 93, 466);
                    for (int x = 0; x < 11; ++x)
                    for (int y = 0; y < 3; ++y)
                        g.FillEllipse(x < 8 ? (Brush)dim : Brushes.DodgerBlue, 30 + 28*x, 558 + 28*y, 22, 22);

                    var card = new Rectangle(370, 78, 592, 554);
                    using (var sky = new LinearGradientBrush(card, Color.FromArgb(87,82,108),
                        Color.FromArgb(238,205,184), 53f))
                        g.FillRectangle(sky, card);
                    g.FillEllipse(Brushes.LightGray, 720, 124, 163, 163);
                    g.FillPolygon(Brushes.DarkSlateBlue, new[] { new Point(381,478),
                        new Point(568,185), new Point(755,478) });
                    g.FillRectangle(Brushes.SteelBlue, 370, 478, 592, 154);
                    g.FillRectangle(bg, 510, 401, 25, 151);
                    g.FillEllipse(bg, 449, 311, 149, 146);
                    for (int i = 0; i < 8; ++i)
                        g.FillRectangle(Brushes.LightGray, 644 + 7*i, 496 + 15*i, 220 - 12*i, 4);
                    g.DrawString("Image 42", face, Brushes.White, 822, 576);
                }
                var data = canvas.LockBits(area, ImageLockMode.ReadOnly, canvas.PixelFormat);
                try { Marshal.Copy(data.Scan0, page, 0, page.Length); }
                finally { canvas.UnlockBits(data); }
            }
            return page;
        }

        private static void CheckNativeArea(string name, Size size, int phase, Rectangle zone,
            byte[] source, byte[] result, double tolerance)
        {
            int changed = 0;
            zone.Offset(phase, -phase);
            for (int y = zone.Top; y < zone.Bottom; ++y)
            for (int x = zone.Left; x < zone.Right; ++x)
            {
                int at = 4 * (size.Width*y + x);
                for (int k = 0; k < 3; ++k)
                    if (Math.Abs(source[at+k] - result[at+k]) > 12) { ++changed; break; }
            }
            int count = zone.Width * zone.Height;
            Require(changed <= count * tolerance, name + " mixed with wallpaper " + changed + "/" + count + " phase=" + phase);
        }

        private static void NativeSurfaces(LightPainter painter)
        {
            var size = new Size(997, 673);
            var area = new Rectangle(Point.Empty, size);
            var paper = new byte[size.Width * size.Height * 4];
            IntPtr client = IntPtr.Zero, wall = IntPtr.Zero, target = IntPtr.Zero, stage = IntPtr.Zero, rtv = IntPtr.Zero;
            using (var map = new LightPainter.InkMap())
            try
            {
                client = Texture(size, 8, 87, false);
                wall = Texture(size, 8, 87, false);
                target = Texture(size, 32, 87, false);
                stage = Texture(size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out rtv), "Native graphics RTV");
                foreach (bool light in new[] { false, true })
                for (int phase = 0; phase < 8; ++phase)
                {
                    bool auto = (phase & 1) != 0;
                    var profile = new Profile { Strength = 85, Fit = "stretch", ProtectText = true,
                        AutoText = auto, TextColor = auto ? "" : "#F1BE56", LeftFade = 32, BottomFade = 50 };
                    int ink = (auto ? Color.White : Color.FromArgb(241,190,86)).ToArgb();
                    var style = new ReadingStyle(profile, area, size, ink);
                    byte[] original = SamplePage(size, phase, light, null), content = original;
                    int reloaded = 0;
                    for (int pass = 0; pass <= 2; ++pass)
                    {
                        for (int i = 0; i < paper.Length; i += 4)
                        {
                            int x = i / 4 % size.Width, y = i / 4 / size.Width;
                            byte shade = (byte)(((x + y / 3 + pass * 40) % 80 < 40) ? 204 : 32);
                            paper[i] = shade;
                            paper[i+1] = (byte)(pass == 0 ? 182 : 70);
                            paper[i+2] = (byte)(244 - shade);
                            paper[i+3] = 255;
                        }
                        WritePixels(wall, paper, size);
                        if (pass != 2) WritePixels(client, content, size);
                        painter.PaintReading(wall, client, size, rtv, style, map, pass != 2);
                        var result = ReadPixels(target, stage, size);
                        if (pass == 0)
                        {
                            CheckNativeArea("avatar", size, phase, new Rectangle(115,113,130,130), original, result, .025);
                            CheckNativeArea("button", size, phase, new Rectangle(82,460,196,46), original, result, .025);
                            for (int i = 0; i < 3; ++i)
                                CheckNativeArea("thumbnail" + i, size, phase,
                                    new Rectangle(46 + 92*i, 360, 78, 50), original, result, .02);
                            CheckNativeArea("poster", size, phase, new Rectangle(378,86,576,538), original, result, .005);
                            int visible = 0;
                            for (int x = 0; x < 8; ++x)
                            for (int y = 0; y < 3; ++y)
                            {
                                int at = 4 * ((569 + 28*y - phase) * size.Width + 41 + 28*x + phase) + 1;
                                if (Math.Abs(result[at] - result[at+56]) >= 6) ++visible;
                            }
                            Require(visible >= 20, "chart cells vanished " + visible + "/24 phase=" + phase);
                            content = SamplePage(size, phase, light, result);
                        }
                        else CheckNativeArea("reopened image", size, phase,
                            new Rectangle(114, 84, 770, 514), content, result, .005);

                        // A wallpaper-only change updates the panel while the
                        // centre of the same preview keeps its native colour.
                        int outside = 4 * (size.Width*180 + 12);
                        Require(Math.Abs(result[outside] - result[outside+2]) > 65, "outer panel lost its wallpaper");
                        if (pass == 1) reloaded = result[outside];
                        if (pass == 2) Require(Math.Abs(result[outside]-reloaded) > 60, "outer panel frozen");
                    }
                }
                Console.WriteLine("Native graphics, buttons, charts and reopened previews over moving wallpaper OK");
            }
            finally
            {
                Release(ref rtv); Release(ref target); Release(ref client); Release(ref wall); Release(ref stage);
            }
        }
    }
}
