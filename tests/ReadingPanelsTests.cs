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
        // Exercise wide and compact raised surfaces in the same frame as
        // neutral labels. A panel can be close to, but never quite match,
        // the page behind it. Only the actual attachment should stay opaque.
        private static void ReadingPanels(LightPainter painter)
        {
            var size = new Size(1997, 1081);
            var area = new Rectangle(Point.Empty, size);
            var clientPixels = new byte[size.Width * size.Height * 4];
            var wallpaper = new byte[clientPixels.Length];
            IntPtr client = IntPtr.Zero, wall = IntPtr.Zero, target = IntPtr.Zero, stage = IntPtr.Zero, view = IntPtr.Zero;
            using (var map = new LightPainter.InkMap())
            using (var canvas = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(canvas))
            using (var face = new Font("Microsoft YaHei UI", 25, GraphicsUnit.Pixel))
            using (var bold = new Font("Microsoft YaHei UI", 26, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var dim = new SolidBrush(Color.FromArgb(121,121,121)))
            using (var title = new SolidBrush(Color.FromArgb(217,217,216)))
            using (var card = new SolidBrush(Color.FromArgb(42,42,42)))
            using (var edit = new SolidBrush(Color.FromArgb(50,50,49)))
            using (var note = new SolidBrush(Color.FromArgb(150,150,149)))
            try
            {
                client = Texture(size, 8, 87, false);
                wall = Texture(size, 8, 87, false);
                target = Texture(size, 32, 87, false);
                stage = Texture(size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Panel test RTV");
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int phase = 0; phase < 12; ++phase)
                {
                    bool light = (phase & 1) != 0, automatic = (phase & 2) != 0;
                    int width = phase < 4 ? 1468 : phase < 8 ? 658 : 490, left = (size.Width-width)/2;
                    g.ResetTransform();
                    g.Clear(Color.FromArgb(27,27,27));
                    g.TranslateTransform(phase,-phase);
                    g.DrawString("Checking the workspace    /    连续滚动和粗体正文", bold, title, 267, 40);
                    g.DrawString("Completed 24 commands    /    已运行 24 条命令    ·    正在思考", face, dim, 267, 95);
                    g.FillRectangle(card, 264, 174, 1468, 426);
                    g.FillRectangle(edit, 849, 242, 300, 101);
                    g.FillEllipse(Brushes.DeepSkyBlue, 981, 269, 36, 36);
                    g.DrawString("4 projects   /   精选作品", face, note, 848, 367);
                    g.FillRectangle(title, 888, 448, 220, 68);
                    g.DrawString("Open    /    查看", face, card, 914, 464);
                    var field = new Rectangle(left, 679, width, 334);
                    if (phase < 8) g.FillRectangle(edit, field);
                    else
                    {
                        using (var shade = new LinearGradientBrush(field, Color.FromArgb(52,52,56),
                            Color.FromArgb(59,59,63), 28f))
                            g.FillRectangle(shade, field);
                    }
                    var preview = new Rectangle(left+24, 703, 190, 154);
                    using (var sky = new LinearGradientBrush(preview, Color.SlateBlue, Color.SandyBrown, 48f))
                        g.FillRectangle(sky, preview);
                    g.FillEllipse(Brushes.LightYellow, left+66, 750, 52, 52);
                    g.DrawString("Type here    /    输入", face, dim, left+25, 881);
                    g.DrawString("+     Tools     ·     Auto", face, title, left+25, 964);
                    var bits = canvas.LockBits(area, ImageLockMode.ReadOnly, canvas.PixelFormat);
                    try { Marshal.Copy(bits.Scan0, clientPixels, 0, clientPixels.Length); }
                    finally { canvas.UnlockBits(bits); }
                    for (int i=0; i<clientPixels.Length; i+=4)
                    {
                        if (light) for (int k=0; k<3; ++k) clientPixels[i+k] = (byte)(255-clientPixels[i+k]);
                        wallpaper[i] = light ? (byte)46 : (byte)209;
                        wallpaper[i+1] = 126;
                        wallpaper[i+2] = 145;
                        wallpaper[i+3] = 255;
                    }
                    WritePixels(client, clientPixels, size);
                    WritePixels(wall, wallpaper, size);
                    var profile = new Profile { Strength = width > 1000 ? 85 : 43, Fit = "stretch",
                        ProtectText = true, AutoText = automatic, TextColor = automatic ? "" : light ? "#14171D" : "#FFFFFF" };
                    var color = light && !automatic ? Color.FromArgb(20,23,29) : Color.White;
                    var style = new ReadingStyle(profile, area, size, color.ToArgb());
                    painter.PaintReading(wall, client, size, view, style, map, true);
                    var result = ReadPixels(target, stage, size);
                    CheckNativeArea("attached preview", size, phase, Rectangle.Inflate(preview,-6,-6),
                        clientPixels, result, .005);
                    CheckNativeArea("profile action", size, phase, new Rectangle(899,456,199,52),
                        clientPixels, result, .025);
                    int[] total = new int[5], misses = new int[5];
                    for (int y=24; y<1008; ++y)
                    for (int x=267; x<1728; ++x)
                    {
                        int i = ((y-phase)*size.Width+x+phase)*4;
                        int src = light ? 255-clientPixels[i+1] : clientPixels[i+1];
                        int row = -1;
                        if (src == 42 && y>=190 && y<584 && (x<819 || x>1180)) row = 0;
                        if (y>=691 && y<857 && x>=left+230 && x<left+width-12 &&
                            (phase < 8 ? src == 50 : src >= 52 && src <= 59)) row = 1;
                        if (src == 121 && (y<150 || (y>=876 && y<937))) row = 2;
                        if (src == 150 && y>=366 && y<412) row = 3;
                        if (src == 217 && y<85) row = 4;
                        if (row < 0) continue;
                        ++total[row];
                        int delta = row<2 ? Math.Abs(result[i]-clientPixels[i]) :
                            (light ? result[i+1] : 255-result[i+1]);
                        if (row<2 ? delta < 45 : delta > 39) ++misses[row];
                    }
                    for (int i=0; i<total.Length; ++i)
                        Require(total[i]>100 && misses[i]<=total[i]*(i<2 ? .001 : .015),
                            "panel or label " + i + ", phase=" + phase + ", missed " + misses[i] + "/" + total[i]);
                }
                Console.WriteLine("Raised panels, attachments, secondary labels and bold text on both themes OK");
            }
            finally
            {
                Release(ref view); Release(ref target); Release(ref stage); Release(ref wall); Release(ref client);
            }
        }
    }
}
