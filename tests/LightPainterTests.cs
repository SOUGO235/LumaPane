using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LumaPane;

namespace LumaPane.Tests
{
    // Pure offscreen calibration. All source pixels are generated locally. No
    // desktop, capture API, real wallpaper, window, or user files are involved.
    internal static class LightPainterTests
    {
        private static IntPtr device, context;
        private static int maxError, total;
        private static int maxReadError, maxScaledError;
        private static readonly Random Random = new Random(7491);

        internal static void Run()
        {
            Run(5); // WARP software rasterizer
        }

        internal static void Run(uint driver)
        {
            maxError = total = maxReadError = maxScaledError = 0;
            uint feature;
            Check(D3D11CreateDevice(IntPtr.Zero, driver, IntPtr.Zero, 0x20,
                IntPtr.Zero, 0, 7, out device, out feature, out context), "Create D3D11 device");
            Console.WriteLine("Feature level 0x{0:X}, driver {1}, platform {2}",feature,driver,IntPtr.Size*8);
            var start = Stopwatch.StartNew();
            try
            {
                int initialDevice = Count(device), initialContext = Count(context);
                using (var painter = new LightPainter(device, context))
                {
                    foreach (uint bind in new uint[] { 0, 8, 32, 40 })
                    {
                        foreach (float strength in new[] { -1f, 0f, .18f, .5f, 1f, 2f })
                            Case(painter, bind, 87, new Size(17, 11), new Size(17, 11), Rectangle.Empty, new Size(17, 11), strength);
                        Case(painter, bind, 87, new Size(10, 9), new Size(7, 8),
                            new Rectangle(2, 1, 5, 6), new Size(5, 6), .7f);
                        Case(painter, bind, 87, new Size(14, 8), new Size(14, 8),
                            new Rectangle(4, 4, 1, 1), new Size(21, 17), 1f);
                        Case(painter, bind, 87, new Size(13,11), new Size(12,9),
                            new Rectangle(1, 3, 8, 5), new Size(39, 26), .96f);
                        Case(painter, bind, 87, new Size(37,23), new Size(37,23),
                            new Rectangle(1, 2, 33, 21), new Size(12, 8), .7f);
                    }
                    foreach (uint mode in new uint[] {90,91})
                        Case(painter, 0, mode, new Size(16,8), new Size(16,8), Rectangle.Empty, new Size(16,8), .65f);
                    foreach (int mode in new[] { 1, -1 })
                    {
                        Case(painter, 8, 87, new Size(19,11), new Size(19,11), Rectangle.Empty, new Size(19,11), .92f, mode);
                        Case(painter, 8, 87, new Size(21,14), new Size(21,14), new Rectangle(3, 2, 12, 11), new Size(27,18), .61f, mode);
                    }
                    Console.WriteLine("Static Upload positive/negative pitch and source disposal OK");
                    foreach (bool dark in new[] { false, true })
                    {
                        BaseCase(painter, dark, true);
                        BaseCase(painter, dark, false);
                        RegionCase(painter, dark, false);
                        RegionCase(painter, dark, true);
                        InkCase(painter, dark);
                    }
                    Console.WriteLine("PaintBase light/dark antialias, ink, zero halo, opacity, crop and softness OK");
                    Console.WriteLine("Region opacity, full client alignment, corner priority and zero-size edges OK");
                    Console.WriteLine("Neutral text, antialias, code colours, image and panel protection OK");
                    OverlayInk(painter);
                    Console.WriteLine("Calibration channels={0}, max error={1}, unscaled={2}, scaled={3}",
                        total,maxError,maxReadError,maxScaledError);
                }
                Method<Flush>(context,111)(context);
                Console.WriteLine("Initial references device/context={0}/{1}, after initial pass {2}/{3}",
                    initialDevice, initialContext, Count(device),Count(context));
                int stableDevice = Count(device), stableContext = Count(context);
                for (int round=0; round<3; ++round)
                {
                    for (int i=0;i<15;++i)
                    {
                        var p = new LightPainter(device,context);
                        try
                        {
                            Case(p, 0, 87, new Size(10+i,13), new Size(10+i,13), Rectangle.Empty, new Size(10+i,13), .4f);
                            Case(p, 8, 87, new Size(17,9), new Size(17,9), Rectangle.Empty, new Size(17,9), .7f);
                            Case(p, 8, 87, new Size(11,7), new Size(11,7), Rectangle.Empty, new Size(11,7), .5f, 1);
                            if (i == 0) BaseCase(p, round % 2 == 0, false);
                            if (i == 1) RegionCase(p, round % 2 == 0, false);
                        }
                        finally { p.Dispose(); p.Dispose(); }
                    }
                    Method<Flush>(context,111)(context);
                    int a=Count(device), b=Count(context);
                    Console.WriteLine("Disposal round {0}: {1}/{2}",round+1,a,b);
                    Require(a <= stableDevice+1 && b <= stableContext, "COM reference count grew");
                }
            }
            finally
            {
                Release(ref context);
                var count=Marshal.Release(device);
                device=IntPtr.Zero;
                Console.WriteLine("Released D3D11 device: {0} refs, elapsed={1}ms",count,start.ElapsedMilliseconds);
                Require(count==0,"device retained after releasing the last owner");
            }
        }

        private static void OverlayInk(LightPainter painter)
        {
            using (var history = new LightPainter.InkHistory()) OverlayInk(painter, history);
        }

        private static void OverlayInk(LightPainter painter, LightPainter.InkHistory history)
        {
            // Both themes on one synthetic client. A transparent frame outside
            // the crop must not influence estimates near the client edges.
            var size = new Size(392, 168);
            var area = new Rectangle(4, 4, 384, 160);
            var chart = new byte[size.Width * size.Height * 4];
            for (int y = 0; y < area.Height; ++y)
                for (int x = 0; x < area.Width; ++x)
                {
                    int row = y % 80, i = ((y+4)*size.Width+x+4)*4;
                    for (int k = 0; k < 3; ++k)
                    {
                        int v = 255;
                        if (x == 12) v = 0;
                        if (x == 30 || x == 31) v = 35;
                        if (x == 48) v = 113;
                        if (x == 66) v = 170;
                        if (x == 84) v = 210;
                        if (x == 102) v = k == 0 ? 225 : 22;
                        if (x >= 118 && x < 150 && row >= 16 && row < 64) v = 25;
                        if (x >= 180 && x < 290) v = k == 1 ? (x*43+y*77)%256 : k == 0 ? 25 : 214;
                        if (x >= 330) v = 30; // single panel edge
                        if ((x == 164 && row >= 36 && row <= 44) ||
                            (row == 40 && x >= 160 && x <= 168)) v = 0; // plus icon
                        chart[i+k] = (byte)(y >= 80 ? 255-v : v);
                    }
                    chart[i+3] = 255;
                }
            IntPtr client = IntPtr.Zero, target = IntPtr.Zero, view = IntPtr.Zero, stage = IntPtr.Zero;
            try
            {
                client = Texture(size, 8, 87, false);
                WritePixels(client, chart, size);
                target = Texture(area.Size, 32, 87, false);
                stage = Texture(area.Size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Ink overlay RTV");
                int first = Count(client), second = Count(view);
                foreach (var color in new[] { Color.Black, Color.White, Color.Gray, Color.FromArgb(219, 36, 147) })
                {
                    int argb = color.ToArgb();
                    painter.PaintInk(client, view, area, size, area.Size, argb, history, 125);
                    var pixels = ReadPixels(target, stage, area.Size);
                    foreach (int y in new[] { 40, 120 })
                    {
                        int row = y*area.Width*4+3;
                        Require(pixels[row+12*4]==255 && pixels[row+30*4]==255 && pixels[row+48*4]>220,
                            "black, white or grey text missed");
                        Require(pixels[row+48*4]>pixels[row+66*4] && pixels[row+66*4]>pixels[row+84*4] &&
                            pixels[row+84*4]>0, "lost antialias ramp");
                        Require(pixels[row+164*4]==255, "crossing stroke missed");
                    }
                    for (int y=0; y<area.Height; ++y)
                        for (int x=0; x<area.Width; ++x)
                        {
                            int i=(y*area.Width+x)*4, alpha=pixels[i+3];
                            if (x!=12 && x!=30 && x!=31 && x!=48 && x!=66 && x!=84 && (x<160 || x>168))
                                Require(alpha==0, "ink contaminated background, code, panel edge or image");
                            for (int k=0;k<3;++k)
                                Require(Math.Abs(pixels[i+k]-((argb>>(k*8))&255)*alpha/255.0)<=1.01 &&
                                    pixels[i+k]<=alpha, "ink is not the premultiplied selected colour");
                        }
                }
                painter.PaintInk(IntPtr.Zero, view, Rectangle.Empty, Size.Empty, area.Size, 0, history, 125);
                foreach (byte value in ReadPixels(target, stage, area.Size)) Require(value==0, "ink reset left stale pixels");
                Glyphs(painter, client, target, view, stage, size, area, history);
                Scroll(painter, client, target, view, stage, size, area, history);
                Require(Count(client)==first && Count(view)==second, "ordinary ink retained a client or target");
            }
            finally
            {
                Release(ref view); Release(ref stage); Release(ref target); Release(ref client);
            }
        }

        private static void Glyphs(LightPainter painter, IntPtr client, IntPtr target, IntPtr view, IntPtr stage,
                                   Size size, Rectangle area, LightPainter.InkHistory history)
        {
            // Rasterize real letterforms in memory. No screen DC or live client.
            var data = new byte[size.Width*size.Height*4];
            using (var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var latin = new Font("Segoe UI", 18, GraphicsUnit.Pixel))
            using (var han = new Font("Microsoft YaHei UI", 19, GraphicsUnit.Pixel))
            {
                graphics.Clear(Color.White);
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString("Edit code 0123  Aa  Bb  Hello, ink!", latin, Brushes.Black, 12, 18);
                graphics.DrawString("普通模式  客户端文字颜色", han, Brushes.Black, 12, 50);
                graphics.DrawString("while (ready) draw();", latin, Brushes.Black, 12, 90);
                var bits = bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try { Marshal.Copy(bits.Scan0, data, 0, data.Length); }
                finally { bitmap.UnlockBits(bits); }
            }
            foreach (bool dark in new[] { false, true })
            {
                if (dark) for (int i=0;i<data.Length;++i) if (i%4!=3) data[i]=(byte)(255-data[i]);
                WritePixels(client, data, size);
                var timer = Stopwatch.StartNew();
                for (int i=0; i<8; ++i) painter.PaintInk(client, view, area, size, area.Size, Color.Teal.ToArgb(), history, 33);
                var pixels=ReadPixels(target, stage, area.Size);
                timer.Stop();
                int cores=0, hits=0, fringes=0, bleed=0;
                for (int y=0;y<area.Height;++y)
                    for (int x=0;x<area.Width;++x)
                    {
                        int c=data[((y+area.Top)*size.Width+x+area.Left)*4];
                        if (dark) c=255-c;
                        int alpha=pixels[(y*area.Width+x)*4+3];
                        if (c<55) { ++cores; if (alpha>=128) ++hits; }
                        if (c>75 && c<210 && alpha>0 && alpha<255) ++fringes;
                        if (c==255 && alpha!=0) ++bleed;
                    }
                Console.WriteLine("Overlay ink dark={0}, core={1}/{2}, AA={3}, spill={4}, 8 draws+read={5:F1} ms",
                    dark,hits,cores,fringes,bleed,timer.Elapsed.TotalMilliseconds);
                Require(cores>150 && hits>cores*.98 && fringes>90 && bleed<cores*.02,
                    "poor letter coverage or excessive background spill");
            }
        }

        // Each pass has a fixed navigation column and a dense moving column.
        // Only in-memory fixtures reach the CPU readback used in this test.
        private static void Scroll(LightPainter painter, IntPtr client, IntPtr target, IntPtr view, IntPtr stage,
                                   Size size, Rectangle area, LightPainter.InkHistory history)
        {
            var buffer = new byte[size.Width * size.Height * 4];
            var frame = new byte[buffer.Length];
            using (var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var han = new Font("Microsoft YaHei UI", 21, GraphicsUnit.Pixel))
            using (var title = new Font("Segoe UI", 32, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var paper = new SolidBrush(Color.FromArgb(246,247,249)))
            using (var pen = new SolidBrush(Color.FromArgb(15,17,21)))
            {
                graphics.Clear(paper.Color);
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                graphics.DrawString("Aa", title, pen, 10, 19);
                graphics.DrawString("侧栏", han, pen, 8, 64);
                graphics.DrawString("DeepSeek", title, pen, 103, 6);
                for (int y=48; y<153; y+=27)
                    graphics.DrawString("输入区设置 自动化任务", han, pen, 98, y);
                var bits = bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try { Marshal.Copy(bits.Scan0, buffer, 0, buffer.Length); }
                finally { bitmap.UnlockBits(bits); }
            }
            foreach (bool dark in new[] { false, true })
            {
                history.Dispose();
                if (dark) for (int i=0;i<buffer.Length;++i) if (i%4!=3) buffer[i]=(byte)(255-buffer[i]);
                int steady = 0, missed = 0, moving = 0, leaked = 0;
                int n = 0, fixedSum = 0;
                foreach (int shift in new[] { 0, 2, 9, 15, 34, 39, 45, 46, 46, 46 })
                {
                    ++n;
                    for (int y=0; y<size.Height; ++y)
                    {
                        int bytes = size.Width * 4;
                        Buffer.BlockCopy(buffer, y*bytes, frame, y*bytes, 88*4);
                        Buffer.BlockCopy(buffer, ((y+shift)%size.Height)*bytes+88*4, frame, y*bytes+88*4, bytes-88*4);
                    }
                    WritePixels(client, frame, size);
                    painter.PaintInk(client, view, area, size, area.Size, Color.Teal.ToArgb(), history, n==10 ? 125 : 33);
                    var pixels = ReadPixels(target, stage, area.Size);
                    int sum = 0, spill = 0;
                    for (int y=0; y<area.Height; ++y)
                        for (int x=0; x<area.Width; ++x)
                        {
                            int i=((y+area.Top)*size.Width+x+area.Left)*4;
                            int c=(frame[i]+2*frame[i+1]+frame[i+2])/4;
                            if (dark) c=255-c;
                            int alpha=pixels[(y*area.Width+x)*4+3];
                            if (x < 75) sum += alpha;
                            if (c >= 245 && alpha > 0) ++spill;
                            if (x<90 || c>60) continue;
                            if (n==1 || n==10) { ++steady; if (alpha<128) ++missed; }
                            else { ++moving; if (alpha>0) ++leaked; }
                        }
                    if (n==1) fixedSum = sum;
                    Require(sum==fixedSum && sum>160*255, "a stationary column flashed while scrolling");
                    Require(spill==0, "dense text bled onto blank paper");
                }
                Console.WriteLine("Scroll dark={0}, steady={1}/{2}, residual={3}/{4}, fixed column stable",
                    dark,steady-missed,steady,leaked,moving);
                Require(steady>500 && missed < steady*.04, "dense text coverage or final settle");
                Require(moving>2000 && leaked < moving*.01, "left old text on scrolling rows");
            }
        }

        private static void RegionCase(LightPainter painter, bool dark, bool inset)
        {
            // The captured frame includes a non-client border. A fitted image
            // can also show just a scaled middle portion of that client.
            var maskSize = new Size(110, 92);
            var area = new Rectangle(5, 7, 100, 80);
            var visible = inset ? new Rectangle(17, 15, 76, 64) : area;
            var dst = inset ? new Size(114, 96) : visible.Size;
            var source = new Size(13, 11);
            var crop = new Rectangle(3, 2, 9, 7);
            var image = new byte[source.Width * source.Height * 4];
            for (int i = 0; i < image.Length; i += 4)
            {
                image[i] = 64;
                image[i+1] = 113;
                image[i+2] = 206;
                image[i+3] = 255;
            }
            var narrow = new BaseRegionLayout(area, 0, 100, 0, 100, 70, 25, 45, 0, 100, 15, 20, 45);
            Require(narrow.ToolsPercent == 20, "left and right areas left less than 10% for the body");
            var layouts = new[] {
                new BaseRegionLayout(area, 12, 81, 34, 62, 24, 20, 25),
                new BaseRegionLayout(area, 100, 0, 100, 0, 24, 20, 25),
                new BaseRegionLayout(area, 0, 100, 100, 100, 70, 25, 45),
                new BaseRegionLayout(area, 0, 100, 100, 100, 0, 0, 0),
                new BaseRegionLayout(area, 100, 0, 0, 0, 0, 0, 0),
                new BaseRegionLayout(area, 100, 0, 0, 0, 0, 8, 18),
                new BaseRegionLayout(area, 35, 100, 0, 0, 19, 0, 0),
                new BaseRegionLayout(area, 39, 39, 39, 39, 11, 19, 29),
                new BaseRegionLayout(area, 10, 21, 35, 42, 23, 14, 22, 51, 64, 14, 58, 18),
                new BaseRegionLayout(area, 100, 100, 100, 0, 25, 0, 18, 100, 100, 8, 40, 15),
                new BaseRegionLayout(area, 100, 100, 100, 100, 0, 0, 0, 0, 0, 4, 20, 25),
                narrow,
                new BaseRegionLayout(area, 20, 70, 35, 10, 17, 11, 27, 68, 84, 6, 100, 13),
                new BaseRegionLayout(area, 0, 100, 100, 100, 0, 0, 0, 100, 100, 0, 20, 0),
                default(BaseRegionLayout)
            };
            IntPtr texture = IntPtr.Zero, client = IntPtr.Zero, target = IntPtr.Zero, view = IntPtr.Zero, stage = IntPtr.Zero;
            try
            {
                texture = Uploaded(painter, source, image, false);
                client = Texture(maskSize, 8, 87, false);
                WritePixels(client, MakeMask(maskSize, area, dark), maskSize);
                target = Texture(dst, 32, 87, false);
                stage = Texture(dst, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Region RTV");
                int a = Count(texture), b = Count(client), d = Count(view);
                painter.PaintBase(texture, client, view, crop, source, visible, maskSize, dst, 1f, dark);
                byte[] normal = ReadPixels(target, stage, dst);
                Require(normal[normal.Length-1] > 100, "Region comparison needs a visible wallpaper");
                foreach (BaseRegionLayout layout in layouts)
                {
                    painter.PaintBase(texture, client, view, crop, source, visible, maskSize, dst, 1f, dark, 3, layout);
                    byte[] result = ReadPixels(target, stage, dst);
                    for (int y = 0; y < dst.Height; ++y)
                        for (int x = 0; x < dst.Width; ++x)
                        {
                            double weight = RegionWeight(layout, visible, dst, x, y);
                            int i = (y * dst.Width + x) * 4;
                            if (!inset && (x == 3 || x == 16 || x == 42))
                                Require(result[i+3] == 0, "Region changed foreground text or a button");
                            for (int k = 0; k < 4; ++k)
                            {
                                Require(result[i+k] <= result[i+3], "Region output exceeded alpha");
                                double delta = Math.Abs(result[i+k] - normal[i+k] * weight);
                                Require(delta <= (weight == 0 || weight == 1 ? 0 : 1.01),
                                    "Region position, blend, priority or effective opacity mismatch");
                            }
                        }
                }
                Require(Count(texture) == a && Count(client) == b && Count(view) == d,
                    "Region switching retained a frame or target");
            }
            finally
            {
                Release(ref view); Release(ref stage); Release(ref target); Release(ref client); Release(ref texture);
            }
        }

        private static double RegionWeight(BaseRegionLayout layout, Rectangle visible, Size dst, int x, int y)
        {
            if (!layout.Enabled) return 1;
            // Independent client-space reference. Each transition spans one
            // destination pixel on either side of the exact percentage.
            double dx = (double)visible.Width / dst.Width, dy = (double)visible.Height / dst.Height;
            double u = visible.Left - layout.Client.Left + (x + .5) * dx;
            double v = visible.Top - layout.Client.Top + (y + .5) * dy;
            double side = layout.SidePercent == 0 ? 0 :
                Smooth(.5 + (layout.Client.Width * layout.SidePercent / 100.0 - u) / (2 * dx));
            double top = layout.TopPercent == 0 ? 0 :
                Smooth(.5 + (layout.Client.Height * layout.TopPercent / 100.0 - v) / (2 * dy));
            double tools = layout.ToolsPercent == 0 ? 0 :
                Smooth(.5 + (u - layout.Client.Width * (100-layout.ToolsPercent) / 100.0) / (2 * dx));
            double footer = layout.FooterPercent == 0 ? 0 :
                Smooth(.5 + (v - layout.Client.Height * (100-layout.FooterPercent) / 100.0) / (2 * dy));
            double bottom = layout.BottomPercent == 0 ? 0 :
                Smooth(.5 + (v - layout.Client.Height * (100-layout.BottomPercent-layout.FooterPercent) / 100.0) / (2 * dy));
            if (layout.InputWidth != 100)
            {
                double center = layout.Client.Width * (100 + layout.SidePercent - layout.ToolsPercent) / 200.0;
                double half = layout.Client.Width * (100 - layout.SidePercent - layout.ToolsPercent) * layout.InputWidth / 20000.0;
                bottom *= Smooth(.5 + (u - center + half) / (2 * dx)) * Smooth(.5 + (center + half - u) / (2 * dx));
            }
            double opacity = layout.Panel * (1-bottom) + layout.Bottom * bottom;
            opacity = opacity * (1-footer) + layout.Footer * footer;
            opacity = opacity * (1-top) + layout.Top * top;
            opacity = opacity * (1-side) + layout.Side * side;
            return 1 - (opacity * (1-tools) + layout.Tools * tools) / 100;
        }

        private static BaseRegionLayout InkLayout(Rectangle client, bool split, int color)
        {
            return split ? new BaseRegionLayout(client, 63, 100, 31, 12, 24, 13, 20, 75, 8, 6, 50, 15, color) :
                new BaseRegionLayout(client, 63, 100, 100, 100, 0, 0, 0, textArgb: color);
        }

        // Only the test's synthetic surfaces are staged. Keep these fixtures
        // independent of WGC, any real wallpaper and all client applications.
        private static void InkCase(LightPainter painter, bool dark)
        {
            var size = new Size(100, 62);
            var area = new Rectangle(2, 3, 96, 56);
            var mask = new byte[size.Width * size.Height * 4];
            var wall = new byte[] { 53, 123, 221, 255 };
            for (int y = 0; y < area.Height; ++y)
                for (int x = 0; x < area.Width; ++x)
                {
                    int i = ((y+area.Top) * size.Width + x+area.Left) * 4;
                    for (int k = 0; k < 3; ++k)
                    {
                        int value = 255;
                        if (x == 4 || x == 85 || x == 86) value = 0;
                        if (x == 11 || (x >= 25 && x <= 31 && y == 24)) value = 32;
                        if ((x == 53 && y >= 4 && y <= 10) || (y == 7 && x >= 50 && x <= 56)) value = 10;
                        if (x == 18 || x == 92) value = 128;
                        // Coloured code strokes, a filled neutral rectangle and
                        // a patterned colour image with a black line through it.
                        if (x == 36 || x == 41) value = k == (x == 36 ? 0 : 2) ? 210 : 26;
                        if (x >= 46 && x <= 59 && y >= 14 && y <= 40) value = 22;
                        if (x >= 63 && x <= 80)
                            value = x == 70 ? 0 : k == 0 ? 235 : k == 1 ? (x*17+y*51)%256 : 58;
                        mask[i+k] = (byte)(dark ? 255-value : value);
                    }
                    mask[i+3] = 255;
                }

            IntPtr texture = IntPtr.Zero, client = IntPtr.Zero, target = IntPtr.Zero, view = IntPtr.Zero, stage = IntPtr.Zero;
            try
            {
                var source = new Size(1,1);
                texture = Texture(source, 8, 87, false);
                client = Texture(size, 8, 87, false);
                WritePixels(texture, wall, source);
                WritePixels(client, mask, size);
                target = Texture(area.Size, 32, 87, false);
                stage = Texture(area.Size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Ink RTV");
                int a = Count(texture), b = Count(client), d = Count(view);
                foreach (bool split in new[] { false, true })
                {
                    var plain = InkLayout(area, split, 0);
                    painter.PaintBase(texture, client, view, Rectangle.Empty, source, area, size, area.Size, 1, dark, 0, plain);
                    var normal = ReadPixels(target, stage, area.Size);
                    if (!split)
                    {
                        painter.PaintBase(texture, client, view, Rectangle.Empty, source, area, size, area.Size, .37f, dark, 0);
                        var uniform = ReadPixels(target, stage, area.Size);
                        for (int i = 0; i < uniform.Length; ++i)
                            Require(Math.Abs(normal[i]-uniform[i]) <= 1, "single panel lost its opacity");
                    }
                    foreach (int color in new[] { Color.Black.ToArgb(), Color.White.ToArgb(), Color.FromArgb(211, 51, 145).ToArgb() })
                    {
                        var layout = InkLayout(area, split, color);
                        Require(!plain.Matches(layout) && layout.Matches(InkLayout(area, split, color)), "cached tint did not change");
                        painter.PaintBase(texture, client, view, Rectangle.Empty, source, area, size, area.Size, 1, dark, 0, layout);
                        var pixels = ReadPixels(target, stage, area.Size);
                        for (int y = 0; y < area.Height; ++y)
                            for (int x = 0; x < area.Width; ++x)
                            {
                                int i = (y * area.Width + x) * 4;
                                bool soft = x == 18 || x == 92;
                                bool stroke = soft || x == 4 || x == 11 || x == 85 || x == 86 ||
                                    (x >= 25 && x <= 31 && y == 24) || (x == 53 && y >= 4 && y <= 10) ||
                                    (y == 7 && x >= 50 && x <= 56);
                                if (!stroke)
                                {
                                    for (int k = 0; k < 4; ++k)
                                        Require(pixels[i+k] == normal[i+k], "tint altered a panel, code colour or image");
                                    continue;
                                }
                                double amount = RegionWeight(layout, area, area.Size, x, y);
                                double paper = soft ? (128 / 255.0 - .16) / .84 : 0;
                                Require(pixels[i+3] == 255, "neutral text not covered");
                                for (int k = 0; k < 3; ++k)
                                {
                                    int chosen = (color >> (8*k)) & 255;
                                    double backdrop = wall[k] * amount + (dark ? 0 : 255) * (1-amount);
                                    double expected = chosen * (1-paper) + backdrop * paper;
                                    Require(Math.Abs(pixels[i+k]-expected) <= 1.01, "tint hue or text antialias mismatch");
                                }
                            }
                    }
                    painter.PaintBase(texture, client, view, Rectangle.Empty, source, area, size, area.Size, 1, dark, 0, plain);
                    var restored = ReadPixels(target, stage, area.Size);
                    for (int i = 0; i < restored.Length; ++i)
                        Require(restored[i] == normal[i], "reset did not restore the original colour");
                }
                Require(Count(texture) == a && Count(client) == b && Count(view) == d,
                    "text colour changes retained a texture");
            }
            finally
            {
                Release(ref view); Release(ref stage); Release(ref target); Release(ref client); Release(ref texture);
            }
        }

        // One-pixel strokes, an anti-aliased ramp, coloured controls and two
        // neutral fills. Invert the same chart to verify both UI themes.
        private static byte[] MakeMask(Size size, Rectangle visible, bool dark)
        {
            byte[] data = new byte[size.Width * size.Height * 4];
            for (int y = 0; y < size.Height; ++y)
                for (int x = 0; x < size.Width; ++x)
                {
                    int column = x - visible.Left, i = (y * size.Width + x) * 4;
                    for (int channel = 0; channel < 3; ++channel)
                    {
                        int value = 255;
                        if (!visible.Contains(x, y) || column == 16) value = 0;
                        else if (column == 3) value = channel == 0 ? 40 : channel == 1 ? 35 : 31;
                        else if (column >= 5 && column <= 7) value = channel == 0 ? 218 : 255;
                        else if (column >= 21 && column <= 37) value = (int)Math.Round((column - 21) * 255.0 / 16);
                        else if (column == 38) value = 239;
                        else if (column == 39) value = channel == 2 ? 254 : 229;
                        else if (column == 40) value = 40;
                        else if (column == 41) value = 41;
                        else if (column == 42) value = channel == 1 ? 234 : 73;
                        data[i + channel] = (byte)(dark ? 255 - value : value);
                    }
                    data[i + 3] = 255;
                }
            return data;
        }

        private static void BaseCase(LightPainter painter, bool dark, bool patterned)
        {
            var wallSize = new Size(23, 17);
            var maskSize = new Size(55, 29);
            var wallCrop = new Rectangle(2, 4, 17, 11);
            var maskCrop = new Rectangle(3, 4, 47, 19);
            Size dst = maskCrop.Size;
            var fixedWall = new byte[] { 96, 144, 206 };
            var image = new byte[wallSize.Width * wallSize.Height * 4];
            byte[] mask = MakeMask(maskSize, maskCrop, dark);
            for (int y = 0; y < wallSize.Height; ++y)
                for (int x = 0; x < wallSize.Width; ++x)
                {
                    int i = (y * wallSize.Width + x) * 4;
                    for (int c = 0; c < 3; ++c)
                    {
                        int visible = patterned ? (37*x + 67*y + 59*c) % 256 : fixedWall[c];
                        // A high-contrast border catches taps outside the crop.
                        image[i+c] = (byte)(wallCrop.Contains(x,y) ? visible : (c == 1 ? 255 : 0));
                    }
                    image[i+3] = 255;
                }
            IntPtr texture = IntPtr.Zero, client = IntPtr.Zero, target = IntPtr.Zero, view = IntPtr.Zero, stage = IntPtr.Zero;
            try
            {
                texture = Texture(wallSize, patterned ? 0u : 8u, 87, false);
                client = Texture(maskSize, 8, 87, false);
                WritePixels(texture, image, wallSize);
                WritePixels(client, mask, maskSize);
                target = Texture(dst, 32, 87, false);
                stage = Texture(dst, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Base RTV");
                int a = Count(texture), b = Count(client), d = Count(view);
                byte[] normal = null;
                bool blurChanged = false;
                // -1 exercises the optional argument, all others are explicit.
                foreach (int softness in new[] { -1, 0, 1, 3, 7 })
                    foreach (float amount in new[] { 1f, -.1f, 0f, .73f, 1.2f })
                    {
                        if (softness < 0)
                            painter.PaintBase(texture, client, view, wallCrop, wallSize, maskCrop,
                                new Size(53, 27), dst, amount, dark);
                        else
                            painter.PaintBase(texture, client, view, wallCrop, wallSize, maskCrop,
                                new Size(53, 27), dst, amount, dark, softness);
                        byte[] pixels = ReadPixels(target, stage, dst);
                        if (amount == 1f)
                        {
                            if (softness < 0) normal = pixels;
                            if (softness == 0 || softness == 3)
                                for (int i = 0; i < pixels.Length; ++i)
                                {
                                    if (softness == 3) Require(pixels[i] == normal[i], "Default blur must be 3 px");
                                    else if (Math.Abs(pixels[i] - normal[i]) > 3) blurChanged = true;
                                }
                        }
                        CheckBase(pixels, image, wallSize, wallCrop, mask, maskSize, maskCrop, dark,
                            patterned, Clamp(amount), softness < 0 ? 3 : softness);
                    }
                Require(blurChanged == patterned, "Softness had no effect or crossed a wallpaper crop edge");
                Require(Count(texture) == a && Count(client) == b && Count(view) == d,
                    "PaintBase held a client frame, wallpaper or output view");
            }
            finally
            {
                Release(ref view); Release(ref stage); Release(ref target); Release(ref client); Release(ref texture);
            }
        }

        private static byte[] ReadPixels(IntPtr target, IntPtr stage, Size size)
        {
            int stride = size.Width * 4;
            var pixels = new byte[stride * size.Height];
            Method<CopyResource>(context, 47)(context, stage, target);
            Mapped mapped;
            Check(Method<Map>(context, 14)(context, stage, 0, 1, 0, out mapped), "Base readback");
            try
            {
                for (int y = 0; y < size.Height; ++y)
                    Marshal.Copy(IntPtr.Add(mapped.Bytes, (int)mapped.RowPitch * y), pixels, stride * y, stride);
                return pixels;
            }
            finally { Method<Unmap>(context, 15)(context, stage, 0); }
        }

        private static double WallSample(byte[] image, Size size, Rectangle crop, Size dst,
                                         double x, double y, int channel)
        {
            double u = crop.Left + (x + .5) * crop.Width / dst.Width - .5;
            double v = crop.Top + (y + .5) * crop.Height / dst.Height - .5;
            return Sample(image, size, Math.Max(crop.Left, Math.Min(crop.Right - 1, u)),
                Math.Max(crop.Top, Math.Min(crop.Bottom - 1, v)), channel);
        }

        private static void CheckBase(byte[] result, byte[] image, Size wallSize, Rectangle crop,
                                      byte[] mask, Size maskSize, Rectangle area, bool dark,
                                      bool patterned, double amount, int softness)
        {
            Size dst = area.Size;
            var wall = new double[3];
            double radius = softness * .5;
            for (int y = 0; y < dst.Height; ++y)
            {
                double previous = dark ? 256 : -1;
                for (int x = 0; x < dst.Width; ++x)
                {
                    int i = (y * dst.Width + x) * 4;
                    int j = ((y + area.Y) * maskSize.Width + x + area.X) * 4;
                    double c = (.0722 * mask[j] + .7152 * mask[j+1] + .2126 * mask[j+2]) / 255;
                    int high = Math.Max(mask[j], Math.Max(mask[j+1], mask[j+2]));
                    int low = Math.Min(mask[j], Math.Min(mask[j+1], mask[j+2]));
                    double v = dark ? 1-c : c;
                    double b = Clamp((v-.16)/.84);
                    double h = amount * (1 - Smooth(((high-low)/255.0 - .068)/.062)) * b / Math.Max(.0001, v);
                    for (int k = 0; k < 3; ++k)
                    {
                        wall[k] = WallSample(image, wallSize, crop, dst, x, y, k);
                        if (softness == 0) continue;
                        wall[k] = .375 * wall[k] + .15625 * (
                            WallSample(image, wallSize, crop, dst, x-radius, y-radius, k) +
                            WallSample(image, wallSize, crop, dst, x-radius, y+radius, k) +
                            WallSample(image, wallSize, crop, dst, x+radius, y-radius, k) +
                            WallSample(image, wallSize, crop, dst, x+radius, y+radius, k));
                    }
                    double lo = Math.Min(wall[0], Math.Min(wall[1], wall[2]));
                    double hi = Math.Max(wall[0], Math.Max(wall[1], wall[2]));
                    int alpha = result[i+3];
                    double tolerance = patterned ? 2.6 : 1.01;
                    Require(Math.Abs(alpha - h * (dark ? hi : 1-lo) * 255) < tolerance,
                        "Incorrect PaintBase minimum alpha");
                    if (x == 3 || x == 16 || x == 40 || x == 42 || (x >= 5 && x <= 7) || amount == 0)
                        Require(alpha == 0, "PaintBase changed foreground ink or button");
                    for (int k = 0; k < 3; ++k)
                    {
                        int actual = result[i+k];
                        Require(actual <= alpha, "PaintBase RGB exceeds premultiplied alpha");
                        double expected = h * (dark ? wall[k] + c*(hi-wall[k]) : c*(wall[k]-lo));
                        Require(Math.Abs(actual - expected*255) < tolerance, "PaintBase channel mismatch");
                        if (low == high)
                        {
                            // Independent check after a hypothetical DWM window opacity of 63%.
                            double composed = actual*.63 + mask[j+k]*(1 - .63*alpha/255);
                            double ideal = mask[j+k] + 255*.63*amount*b*(dark ? wall[k] : wall[k]-1);
                            Require(Math.Abs(composed-ideal) < 2, "Incorrect antialias or panel opacity");
                        }
                    }
                    if (!patterned && x >= 12 && x <= 20 && x != 16)
                        for (int k = 0; k < 4; ++k)
                            Require(result[i+k] == result[y*dst.Width*4+k], "Halo next to a one-pixel stroke");
                    if (!patterned && x >= 21 && x <= 37)
                    {
                        double value = result[i+1] + mask[j+1]*(1-alpha/255.0);
                        Require(dark ? value < previous : value > previous, "Antialias ramp was not smooth");
                        previous = value;
                    }
                }
            }
        }

        private static double Smooth(double t)
        {
            t=Clamp(t);
            return t*t*(3-2*t);
        }

        private static void WritePixels(IntPtr texture, byte[] data, Size size)
        {
            var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            try
            {
                Method<UpdateBuffer>(context,48)(context,texture,0,IntPtr.Zero,
                    pin.AddrOfPinnedObject(),(uint)size.Width*4,0);
            }
            finally { pin.Free(); }
        }

        private static void Case(LightPainter painter, uint sourceBind, uint format, Size textureSize,
                                 Size contentSize, Rectangle crop, Size dst, float strength, int upload=0)
        {
            byte[] data = new byte[textureSize.Width * textureSize.Height * 4];
            Random.NextBytes(data);
            // A small grid includes white, black, primary colours, grays, tints,
            // and transparent input texels to catch channel order bugs.
            byte[] fixedColors = { 255,255,255,255, 0,0,0,255, 0,0,255,255, 0,255,0,255,
                255,0,0,255, 127,127,127,255, 140,230,115,255, 20,132,200,0 };
            Buffer.BlockCopy(fixedColors,0,data,0,Math.Min(fixedColors.Length,data.Length));
            IntPtr texture=IntPtr.Zero, target=IntPtr.Zero, view=IntPtr.Zero, staging=IntPtr.Zero;
            try
            {
                texture=upload == 0 ? Texture(textureSize, sourceBind, format, false) :
                    Uploaded(painter, textureSize, data, upload < 0);
                target=Texture(dst,32,87,false);
                staging=Texture(dst,0,87,true);
                Check(Method<CreateView>(device,9)(device,target,IntPtr.Zero,out view),"RTV");
                if (upload == 0)
                {
                    var pinned=GCHandle.Alloc(data,GCHandleType.Pinned);
                    try
                    {
                        Method<UpdateBuffer>(context,48)(context,texture,0,IntPtr.Zero,
                            pinned.AddrOfPinnedObject(), (uint)textureSize.Width*4, 0);
                    }
                    finally { pinned.Free(); }
                }
                else
                {
                    TextureDesc desc;
                    Method<DescribeTexture>(texture,10)(texture, out desc);
                    Require(desc.Width == textureSize.Width && desc.Height == textureSize.Height &&
                        desc.Format == 87 && desc.Samples == 1 && (desc.Bind & 8) != 0, "incorrect uploaded texture");
                    painter.Paint(texture, view, crop, contentSize, dst, 0f);
                }
                int beforeTexture=Count(texture), beforeView=Count(view);
                painter.Paint(texture,view,crop,contentSize,dst,strength);
                Method<CopyResource>(context,47)(context,staging,target);
                Mapped mapped;
                Check(Method<Map>(context,14)(context,staging,0,1,0,out mapped),"Map readback");
                try
                {
                    if(crop==Rectangle.Empty) crop=new Rectangle(Point.Empty,contentSize);
                    var row=new byte[dst.Width*4];
                    for (int y=0;y<dst.Height;y++)
                    {
                        Marshal.Copy(IntPtr.Add(mapped.Bytes,(int)mapped.RowPitch*y),row,0,row.Length);
                        for (int x=0;x<dst.Width;x++)
                        {
                            int index=x*4;
                            double u=crop.Left+(x+.5)*crop.Width/dst.Width-.5;
                            double v=crop.Top+(y+.5)*crop.Height/dst.Height-.5;
                            u=Math.Max(crop.Left,Math.Min(u,crop.Right-1));
                            v=Math.Max(crop.Top,Math.Min(v,crop.Bottom-1));
                            double b=Sample(data,textureSize,u,v,0),g=Sample(data,textureSize,u,v,1),r=Sample(data,textureSize,u,v,2);
                            double luma=.2126*r+.7152*g+.0722*b;
                            b=Tone(b,luma);
                            g=Tone(g,luma);
                            r=Tone(r,luma);
                            double m=Math.Min(b,Math.Min(g,r));
                            double height=.2126*(r-m)+.7152*(g-m)+.0722*(b-m);
                            double t=Clamp((height-.32)/(.94-.32));
                            double k=1-.21*t*t*(3-2*t);
                            int channel=0;
                            bool scaled = crop.Size!=dst;
                            foreach (double c in new[]{b,g,r,1.0})
                            {
                                int expected=(int)Math.Round(255*Clamp(strength)*k*(c-m));
                                int actual=row[index+channel];
                                int error=Math.Abs(actual-expected);
                                maxError=Math.Max(maxError,error);
                                if(scaled)maxScaledError=Math.Max(maxScaledError,error);
                                else maxReadError=Math.Max(maxReadError,error);
                                ++total;
                                if(error>(scaled ? 4 : 1))throw new InvalidOperationException(
                                    String.Format("Pixel mismatch bind={0}, fmt={1}, p={2},{3}, channel={4}, actual={5}, expected={6}, strength={7}, crop={8}, target={9}",
                                    sourceBind,format,x,y,channel,actual,expected,strength,crop,dst));
                                Require(actual<=row[index+3],"RGB not premultiplied");
                                ++channel;
                            }
                        }
                    }
                }
                finally{Method<Unmap>(context,15)(context,staging,0);}
                Require(Count(texture)==beforeTexture && Count(view)==beforeView, "source or RTV retained");
            }
            finally { Release(ref view); Release(ref target); Release(ref texture); Release(ref staging); }
        }

        private static IntPtr Uploaded(LightPainter painter, Size size, byte[] data, bool negative)
        {
            int stride=size.Width*4;
            for (int i=0;i<data.Length;i+=4)
            {
                int alpha=data[i+3];
                for (int c=0;c<3;c++) data[i+c]=(byte)((data[i+c]*alpha+127)/255);
            }
            if (!negative)
            {
                using (var bitmap=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb))
                {
                    BitmapData bits=bitmap.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                    try { for(int y=0;y<size.Height;y++) Marshal.Copy(data,y*stride,IntPtr.Add(bits.Scan0,y*bits.Stride),stride); }
                    finally { bitmap.UnlockBits(bits); }
                    return painter.Upload(bitmap);
                }
            }
            byte[] reversed=new byte[data.Length];
            for(int y=0;y<size.Height;y++)
                Buffer.BlockCopy(data,y*stride,reversed,(size.Height-y-1)*stride,stride);
            GCHandle pin=GCHandle.Alloc(reversed,GCHandleType.Pinned);
            try
            {
                using(var bitmap=new Bitmap(size.Width,size.Height,-stride,PixelFormat.Format32bppPArgb,
                    IntPtr.Add(pin.AddrOfPinnedObject(),(size.Height-1)*stride)))
                    return painter.Upload(bitmap);
            }
            finally { pin.Free(); }
        }
        private static double Tone(double c, double luma)
        {
            double s=Clamp((c-luma)*1.82+luma);
            return s*(.67+.33*s);
        }
        private static double Clamp(double x) { return Math.Max(0,Math.Min(1,x)); }
        private static double Sample(byte[] data, Size size, double u, double v, int channel)
        {
            int x=(int)u,y=(int)v,x1=Math.Min(size.Width-1,x+1),y1=Math.Min(size.Height-1,y+1);
            double dx=u-x,dy=v-y;
            double top=data[(y*size.Width+x)*4+channel]*(1-dx)+data[(y*size.Width+x1)*4+channel]*dx;
            double bottom=data[(y1*size.Width+x)*4+channel]*(1-dx)+data[(y1*size.Width+x1)*4+channel]*dx;
            return (top*(1-dy)+bottom*dy)/255.0;
        }
        private static IntPtr Texture(Size size, uint bind, uint format, bool readback)
        {
            var desc=new TextureDesc { Width=(uint)size.Width,Height=(uint)size.Height,
                Mips=1,ArraySize=1,Format=format,Samples=1,Bind=bind,Usage=readback?3u:0u,Cpu=readback?0x20000u:0u };
            IntPtr result;
            Check(Method<CreateTexture>(device,5)(device,ref desc,IntPtr.Zero,out result),"Create texture");
            return result;
        }
        private static int Count(IntPtr obj) { Marshal.AddRef(obj);return Marshal.Release(obj); }
        private static void Release(ref IntPtr obj){if(obj!=IntPtr.Zero){Marshal.Release(obj);obj=IntPtr.Zero;}}
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
        private static void Check(int hr,string what){if(hr<0)throw new InvalidOperationException(what+" error "+hr.ToString("X8"));}
        private static T Method<T>(IntPtr ptr,int slot) where T:class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),slot*IntPtr.Size),typeof(T));
        }
        [StructLayout(LayoutKind.Sequential)] private struct TextureDesc
        {internal uint Width,Height,Mips,ArraySize,Format,Samples,Quality,Usage,Bind,Cpu,Misc;}
        [StructLayout(LayoutKind.Sequential)] private struct Mapped
        {internal IntPtr Bytes;internal uint RowPitch,DepthPitch;}
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTexture(IntPtr d,ref TextureDesc desc,IntPtr init,out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DescribeTexture(IntPtr tex,out TextureDesc desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateView(IntPtr d,IntPtr tex,IntPtr desc,out IntPtr view);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void CopyResource(IntPtr c,IntPtr dst,IntPtr src);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void UpdateBuffer(IntPtr c,IntPtr dst,uint sub,IntPtr box,IntPtr src,uint row,uint depth);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Map(IntPtr c,IntPtr tex,uint sub,uint mode,uint flags,out Mapped result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Unmap(IntPtr c,IntPtr tex,uint sub);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Flush(IntPtr c);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("d3d11.dll",ExactSpelling=true)] private static extern int D3D11CreateDevice(IntPtr adapter,uint driver,IntPtr software,uint flags,
            IntPtr levels,uint count,uint sdk,out IntPtr device,out uint level,out IntPtr context);
    }
}
