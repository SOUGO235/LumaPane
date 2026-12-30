using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LumaPane.Tests
{
    internal static partial class LightPainterTests
    {
        // A gap can have strokes above, below and on both sides. In R2 this
        // pattern could expose a patch of the native panel through the wallpaper.
        private static void ReadingGaps(LightPainter painter)
        {
            var frame = new Size(803, 269);
            var view = new Rectangle(5, 3, 791, 261);
            var page = new byte[frame.Width * frame.Height * 4];
            var backdrop = new byte[page.Length];
            IntPtr client = IntPtr.Zero, wall = IntPtr.Zero, target = IntPtr.Zero, stage = IntPtr.Zero, rtv = IntPtr.Zero;
            using (var map = new LightPainter.InkMap())
            using (var bitmap = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bitmap))
            using (var body = new Font("Microsoft YaHei UI", 26, GraphicsUnit.Pixel))
            using (var code = new Font("Consolas", 26, GraphicsUnit.Pixel))
            using (var title = new Font("Segoe UI", 28, FontStyle.Bold, GraphicsUnit.Pixel))
            try
            {
                client = Texture(frame, 8, 87, false);
                wall = Texture(frame, 8, 87, false);
                target = Texture(view.Size, 32, 87, false);
                stage = Texture(view.Size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out rtv), "Reading gaps RTV");
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                foreach (bool light in new[] { false, true })
                {
                    int panel = light ? 237 : 18;
                    int glyph = light ? 11 : 244;
                    using (var brush = new SolidBrush(Color.FromArgb(glyph, glyph, glyph)))
                    for (int phase = 0; phase < 4; ++phase)
                    {
                        g.ResetTransform();
                        g.Clear(Color.FromArgb(panel, panel, panel));
                        g.TranslateTransform(view.Left + phase, view.Top - phase);
                        // Fixed bars make the regression independent of installed fonts.
                        foreach (int pitch in new[] { 48, 66 })
                        {
                            g.FillRectangle(brush, 94 - pitch, 115, 4, 22);
                            g.FillRectangle(brush, 94 + pitch, 115, 4, 22);
                            g.FillRectangle(brush, 85, 124 - pitch, 22, 4);
                            g.FillRectangle(brush, 85, 124 + pitch, 22, 4);
                        }
                        g.DrawString("最近会话", body, brush, 24, 8);
                        g.DrawString("Session 07", title, brush, 14, 206);
                        g.DrawString("Reading notes and lists", title, brush, 207, 4);
                        g.DrawString("中英文混排、项目列表与数字  2026", body, brush, 207, 52);
                        g.DrawString("const gap = panel.width / 2;", code, brush, 207, 100);
                        g.DrawString("File names, code and folders", body, brush, 207, 148);
                        g.DrawString("侧栏与正文    12 / 16    文字间距", body, brush, 207, 214);
                        var bits = bitmap.LockBits(new Rectangle(Point.Empty, frame), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                        try { Marshal.Copy(bits.Scan0, page, 0, page.Length); }
                        finally { bitmap.UnlockBits(bits); }
                        WritePixels(client, page, frame);
                        for (int mode = 0; mode < 3; ++mode)
                        {
                            bool auto = mode == 2;
                            var profile = new Profile { Strength = 85, Fit = "stretch", ProtectText = mode != 0,
                                TextColor = auto ? "" : light ? "#111111" : "#FFFFFF", AutoText = auto };
                            int color = light && !auto ? Color.FromArgb(17, 17, 17).ToArgb() : Color.White.ToArgb();
                            var style = new ReadingStyle(profile, view, frame, color);
                            foreach (bool strong in new[] { false, true })
                            {
                                int gray = strong ? 233 : 76;
                                byte shade = (byte)(light ? 255 - gray : gray);
                                for (int i = 0; i < backdrop.Length; i += 4)
                                {
                                    backdrop[i] = backdrop[i+1] = backdrop[i+2] = shade;
                                    backdrop[i+3] = 255;
                                }
                                WritePixels(wall, backdrop, frame);
                                painter.PaintReading(wall, client, frame, rtv, style, map, !strong && mode == 0);
                                var result = ReadPixels(target, stage, view.Size);
                                // The midtone needs no adaptive outline. On an extreme
                                // backdrop allow the normal two-pixel fringe around ink.
                                int radius = strong && profile.ProtectText ? 3 : 0;
                                int paper = (int)Math.Round(shade * 0.85 + panel * 0.15);
                                int checkedPaper = 0, stains = 0, cores = 0, hits = 0;
                                for (int y = 4; y < view.Height - 4; y++)
                                for (int x = 4; x < view.Width - 4; x++)
                                {
                                    int src = 4 * ((y + view.Top) * frame.Width + x + view.Left) + 1;
                                    int dst = 4 * (y * view.Width + x) + 1;
                                    if (page[src] == glyph)
                                    {
                                        cores++;
                                        if (light ? result[dst] < 80 : result[dst] > 175) hits++;
                                    }
                                    if (page[src] != panel) continue;
                                    checkedPaper++;
                                    int drop = light ? result[dst] - paper : paper - result[dst];
                                    if (drop <= 4) continue;
                                    bool near = false;
                                    for (int dy = -radius; dy <= radius && !near; dy++)
                                    for (int dx = -radius; dx <= radius; dx++)
                                        if (page[src + 4 * (dy * frame.Width + dx)] != panel) { near = true; break; }
                                    if (!near) stains++;
                                }
                                string where = " light=" + light + " phase=" + phase + " mode=" + mode + " strong=" + strong;
                                Require(checkedPaper > 100000 && stains == 0, "paper stained between glyphs " + stains + where);
                                Require(cores > 1000 && hits > cores * .97, "text lost in gap test " + hits + "/" + cores + where);
                            }
                        }
                    }
                }
                Console.WriteLine("Reading gaps: aligned strokes, mixed paragraphs, code, both themes and scroll offsets OK");
            }
            finally
            {
                Release(ref rtv); Release(ref target); Release(ref client); Release(ref wall); Release(ref stage);
            }
        }
    }
}
