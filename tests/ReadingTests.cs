using System;
using System.Drawing;

namespace LumaPane.Tests
{
    internal static partial class LightPainterTests
    {
        // At high wallpaper strength the old mask lost dim labels, chevrons
        // and the middle of letters on translucent toolbars. These are
        // synthetic premultiplied BGRA samples, not captured client pixels.
        private static void Toolbar(LightPainter painter, IntPtr source, IntPtr wall, IntPtr target,
            IntPtr view, IntPtr stage, Size size, Rectangle crop, LightPainter.InkMap map)
        {
            byte[] sheet = new byte[4*size.Width*size.Height];
            Func<int,int,int> pixel = (x,y) => (y*crop.Width+x)*4;
            var p = new Profile { Strength=85, Fit="stretch" };
            foreach (bool dark in new[] { true,false })
            foreach (int opacity in new[] { 255,112 })
            {
                for (int i=0;i<sheet.Length;i+=4)
                {
                    sheet[i]=8; sheet[i+1]=48; sheet[i+2]=236; sheet[i+3]=255;
                }
                WritePixels(wall, sheet, size);
                for (int i=0;i<sheet.Length;i+=4)
                {
                    int x=i/4%size.Width-crop.Left, y=i/4/size.Width-crop.Top;
                    bool label = y>=36 && y<54 && (x==24 || x==32 || (x>24 && x<32 && y==44));
                    bool arrow = x>=50 && x<=62 && y==46-Math.Abs(x-56);
                    bool accent = y>=36 && y<55 && (x==110 || x==111);
                    bool edge = x==91 && y>=34 && y<56;
                    bool strong = x==90 && y>=34 && y<56;
                    int alpha = label || arrow || accent || edge || strong ? 96+opacity*159/255 : opacity;
                    int gray = strong ? 243 : (label || arrow || edge ? 81 : (x>=145 ? 47 : 29));
                    gray = dark ? gray : 255-gray;
                    for (int k=0;k<3;++k)
                    {
                        int value = accent ? (k==0 ? 252 : k==1 ? 151 : 44) : gray;
                        sheet[i+k]=(byte)((value*alpha+127)/255);
                    }
                    sheet[i+3]=(byte)alpha;
                }
                WritePixels(source,sheet,size);
                p.Strength = 85;
                foreach (bool protect in new[] { false, true })
                {
                    p.ProtectText = protect;
                    var style = new ReadingStyle(p,crop,size,Color.White.ToArgb());
                    painter.PaintReading(wall,source,size,view,style,map,!protect);
                    byte[] result = ReadPixels(target,stage,crop.Size);
                    foreach (int i in new[] {pixel(24,43),pixel(24,44),pixel(28,44),pixel(56,46),pixel(52,42)})
                        Require(result[i]>=190 && result[i+1]>=190 && result[i+3]==255,
                            "dim toolbar label or chevron was erased");
                    int stroke=pixel(90,42);
                    Require(result[stroke]>240 && result[stroke+4]<116, "antialiasing mistaken for a dim stroke");
                    Require(Math.Abs(result[pixel(144,39)+1]-result[pixel(142,39)+1])<=1 &&
                            Math.Abs(result[pixel(145,39)+1]-result[pixel(149,39)+1])<=1,
                            "a panel transition acquired a white border");
                    if (protect)
                    {
                        int link=pixel(110,45);
                        Require(result[link]>242 && result[link+2]<55, "accent washed out or recoloured");
                    }
                }
                // No new client frame between toggles. White and automatic
                // share an ARGB value but need different stroke-map formats.
                var previous = new ReadingStyle(p,crop,size,Color.White.ToArgb());
                Appearance.Set(p, "overlay", "protectText", true);
                foreach (int strength in new[] {85,18})
                {
                    p.Strength = strength;
                    var theme = new ReadingStyle(p,crop,size,Color.White.ToArgb());
                    Require(!previous.Matches(theme) && theme.Automatic, "no-colour switch ignored");
                    painter.PaintReading(wall,source,size,view,theme,map,false);
                    byte[] enhanced = ReadPixels(target,stage,crop.Size);
                    int core=pixel(90,42);
                    Require(dark ? enhanced[core+1] >= 245 : enhanced[core+1] < 33, "wrong auto polarity");
                    int label=pixel(24,43), background=pixel(23,43);
                    Require(dark ? enhanced[label+1] > 180 : enhanced[label+1] < 78, "auto label lost");
                    Require(Math.Abs(enhanced[label+1]-enhanced[background+1]) > 70, "auto contrast lost for dark=" +
                        dark + " alpha=" + opacity + " strength=" + strength + " G=" + enhanced[label+1] + "/" + enhanced[background+1]);
                    if (strength == 18)
                    {
                        p.LeftFade = p.BottomFade = 100;
                        var edge = new ReadingStyle(p,crop,size,Color.White.ToArgb());
                        painter.PaintReading(wall,source,size,view,edge,map,false);
                        byte[] shaded = ReadPixels(target,stage,crop.Size);
                        int corner = pixel(3,crop.Height-4);
                        Require(shaded[corner+1] < enhanced[corner+1] && (dark || shaded[corner+1] > 100),
                            "automatic gradient lost its direction or crushed a light panel");
                        Require(shaded[core+1] == enhanced[core+1], "gradient changed the solid ink");
                        p.LeftFade = p.BottomFade = 0;
                    }
                    var regions = new BaseRegionLayout(crop, 100-strength, 100, 100, 100, 0, 0, 0,
                        textArgb: Color.White.ToArgb());
                    var underlay = new ReadingStyle(p,regions,crop,size,crop);
                    Require(underlay.Automatic, "base theme flag lost");
                    painter.PaintReading(wall,source,size,view,underlay,map,false);
                    byte[] painted = ReadPixels(target,stage,crop.Size);
                    Require(dark ? painted[core+1] >= 245 : painted[core+1] < 33, "wrong base polarity");
                }
                Appearance.Set(p,"overlay","textColor","#FFFFFF");
                painter.PaintReading(wall,source,size,view,previous,map,false);
                Require(ReadPixels(target,stage,crop.Size)[pixel(90,42)+1]>240, "automatic map survived fixed white");
                Appearance.Set(p,"overlay","textColor","");
            }
            Console.WriteLine("Automatic ink and fixed white switch at 18% and 85% without a new client frame OK");
            Console.WriteLine("Dim labels, translucent controls, chevrons and native accents on 85% red OK");
        }

        // The output is a standalone frame. Checking only the alpha of a tint
        // mask misses a live stroke moving underneath the previous position.
        private static void Reading(LightPainter painter)
        {
            var size = new Size(205, 129);
            var area = new Rectangle(3, 5, 200, 120);
            var paper = new byte[size.Width * size.Height * 4];
            var client = new byte[paper.Length];
            IntPtr source = IntPtr.Zero, wall = IntPtr.Zero, target = IntPtr.Zero, view = IntPtr.Zero, stage = IntPtr.Zero;
            using (var map = new LightPainter.InkMap())
            try
            {
                source = Texture(size, 8, 87, false);
                wall = Texture(size, 8, 87, false);
                target = Texture(area.Size, 32, 87, false);
                stage = Texture(area.Size, 0, 87, true);
                Check(Method<CreateView>(device, 9)(device, target, IntPtr.Zero, out view), "Reading RTV");
                var p = new Profile { Strength = 85, Fit = "stretch" };
                var style = new ReadingStyle(p, area, size, Color.Gold.ToArgb());
                foreach (bool bright in new[] { true, false })
                {
                    for (int i=0; i<paper.Length; i++) paper[i]=(byte)(i%4==3 || bright ? 255 : 0);
                    WritePixels(wall, paper, size);
                    int rgb = bright ? Color.Gold.ToArgb() : Color.FromArgb(18, 19, 20).ToArgb();
                    foreach (int row in new[] { 76, 41, 28, 30, 76, 41 })
                    {
                        for (int y=0; y<size.Height; ++y)
                            for (int x=0; x<size.Width; ++x)
                            {
                                bool letter = y-area.Top == row || y-area.Top == row+1;
                                int i=(y*size.Width+x)*4;
                                client[i]=client[i+1]=client[i+2]=(byte)(letter == bright ? 255 : 0);
                                client[i+3]=255;
                            }
                        WritePixels(source, client, size);
                        style = new ReadingStyle(p, area, size, rgb);
                        painter.PaintReading(wall, source, size, view, style, map, true);
                        var output = ReadPixels(target, stage, area.Size);
                        for (int i=3; i<output.Length; i+=4)
                            Require(output[i] == 255, "new native frame can leak through");
                        for (int y=0; y<area.Height; ++y)
                        {
                            int i=(area.Width*y+70)*4;
                            if (y == row || y == row+1)
                            {
                                for (int k=0; k<3; ++k)
                                    Require(output[i+k]==((rgb>>(k*8))&255), "color faded while scrolling");
                            }
                            else if (y==row-1 || y==row+2)
                                Require(bright ? output[i+1] < 119 : output[i+1] > 140, "missing contrast");
                            else if (y==row-2 || y==row+3)
                                Require(bright ? output[i+1] > 150 && output[i+1] < 216 :
                                    output[i+1] > 39 && output[i+1] < 106, "contrast did not taper");
                            else Require(Math.Abs(output[i] - (bright ? 217 : 38)) <= 1, "old stroke or shadow trail");
                        }
                    }
                    p.ProtectText = false;
                    var fixedColor = new ReadingStyle(p, area, size, rgb);
                    Require(!style.Matches(fixedColor), "contrast did not invalidate static frame");
                    painter.PaintReading(wall, source, size, view, fixedColor, map, false);
                    var without = ReadPixels(target, stage, area.Size);
                    Require(Math.Abs(without[(40*area.Width+70)*4]-(bright?217:38))<=1, "contrast cannot be disabled");
                    p.ProtectText = true;
                }
                // Composition updates, a confirmed Chinese prefix, deletion
                // and caret movement. Only our generated glyphs enter readback.
                for (int i=0; i<paper.Length; i++) paper[i]=255;
                WritePixels(wall, paper, size);
                using (var canvas = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(canvas))
                using (var font = new Font("Microsoft YaHei UI", 20, GraphicsUnit.Pixel))
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    var glyphStyle = new ReadingStyle(p, area, size, Color.FromArgb(255,200,60).ToArgb());
                    foreach (string label in new[] { "ni", "你", "你好", "你好，窗口", "你好", "" })
                    {
                        g.Clear(Color.FromArgb(20,20,20));
                        if (label.Length != 0) g.DrawString(label,font,Brushes.White,12,69);
                        int caret = 24 + 23*label.Length;
                        g.FillRectangle(Brushes.White,caret+area.Left,area.Top+68,2,24);
                        var bits = canvas.LockBits(new Rectangle(Point.Empty,size),
                            System.Drawing.Imaging.ImageLockMode.ReadOnly,canvas.PixelFormat);
                        try { System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,client,0,client.Length); }
                        finally { canvas.UnlockBits(bits); }
                        WritePixels(source, client, size);
                        painter.PaintReading(wall,source,size,view,glyphStyle,map,true);
                        var typed = ReadPixels(target,stage,area.Size);
                        int cores=0, tinted=0;
                        for (int y=60; y<102; ++y)
                            for (int x=0; x<area.Width; ++x)
                            {
                                int i=(y*area.Width+x)*4, raw=((y+area.Top)*size.Width+x+area.Left)*4;
                                if (x>caret+4) Require(Math.Abs(typed[i]-220)<=1 && typed[i]==typed[i+2],
                                    "deleted glyph, candidate or caret persisted");
                                if (client[raw+1]<220) continue;
                                ++cores;
                                if (typed[i+2]-typed[i]>95) ++tinted;
                            }
                        Require(cores >= 46 && tinted > cores*0.90, "typed text or caret lost tint");
                    }
                }
                for (int i=0; i<paper.Length; i++) paper[i]=(byte)(i%4==3 ? 255 : 0);
                WritePixels(wall,paper,size);
                // A dark pane adjacent to a light pane, with dense white
                // glyphs just below the split. Leave the empty seam clean.
                for (int i=0; i<client.Length; i+=4)
                {
                    int x = i/4 % size.Width - area.Left, y = i/4 / size.Width - area.Top;
                    bool title = y>=74 && y<96 && (x%8<4 || y%9<3);
                    byte v = (byte)(y<64 || title ? 248 : 22);
                    client[i]=client[i+1]=client[i+2]=v;
                    if (x>=50 && x<=100 && y==32)
                    {
                        client[i]=253; client[i+1]=87; client[i+2]=28;
                    }
                }
                WritePixels(source, client, size);
                style = new ReadingStyle(p, area, size, Color.Gold.ToArgb());
                painter.PaintReading(wall, source, size, view, style, map, true);
                var seam = ReadPixels(target, stage, area.Size);
                for (int y=59; y<72; ++y)
                    for (int x=16; x<area.Width-16; ++x)
                    {
                        int i=(y*area.Width+x)*4;
                        Require(Math.Abs(seam[i]-seam[i+1])<=1 && Math.Abs(seam[i]-seam[i+2])<=1,
                            "empty theme boundary recoloured as text");
                    }
                int link = (32*area.Width+70)*4;
                Require(seam[link] > 183 && seam[link+2] < 30, "a saturated accent disappeared at 85%");
                for (int i=0;i<paper.Length;i++) { paper[i]=255; client[i]=(byte)(i%4==3 ? 255 : 0); }
                WritePixels(source, client, size);
                WritePixels(wall, paper, size);
                p.OverlayRegions = true;
                p.OverlaySide = 12; p.OverlayTop = 24; p.OverlayBottom = 36; p.OverlayFooter = 48; p.OverlayTools = 0;
                p.SidePercent = 20; p.ToolsPercent = 20; p.TopPercent = 10;
                p.BottomPercent = 20; p.FooterPercent = 10; p.InputWidth = 60;
                foreach (bool tint in new[] {true, false})
                {
                    p.LeftFade = p.BottomFade = 0;
                    style = new ReadingStyle(p, area, size, tint ? Color.White.ToArgb() : 0);
                    if (tint) painter.PaintReading(wall, source, size, view, style, map, true);
                    else painter.PaintFade(view, style);
                    var output = ReadPixels(target,stage,area.Size);
                    foreach (var sample in new[] { new[] {10,5,12}, new[] {90,5,24}, new[] {90,60,85},
                        new[] {90,96,36}, new[] {44,96,85}, new[] {90,119,48}, new[] {175,10,0} })
                    {
                        int i=(sample[1]*area.Width+sample[0])*4;
                        if (tint) Require(Math.Abs(output[i]-sample[2]*2.55)<=1, "six-layer strength or geometry mismatch");
                        else Require(output[i]==0 && output[i+3]==0, "zero shade covered the existing wallpaper");
                        Require(tint ? output[i+3]==255 : output[i+3]==0, "wrong presentation alpha");
                    }
                    p.LeftFade = 100; p.BottomFade = 85;
                    var shaded = new ReadingStyle(p, area, size, tint ? Color.White.ToArgb() : 0);
                    Require(!style.Matches(shaded), "gradient did not invalidate static frame");
                    if (tint) painter.PaintReading(wall, source, size, view, shaded, map, false);
                    else painter.PaintFade(view, shaded);
                    output = ReadPixels(target,stage,area.Size);
                    Func<int,int,int> value = (x,y) => tint ? output[(y*area.Width+x)*4] : 255-output[(y*area.Width+x)*4+3];
                    Require(value(2,40)<value(33,40) && value(45,40)<value(80,40) && value(80,40)<value(100,40),
                        "wrong direction for task and conversation fade");
                    Require(value(90,85)>value(90,94) && value(90,94)>value(90,106) && value(180,119)==(tint ? 0 : 255),
                        "wrong direction for input fade or right pane leaked");
                }
                Toolbar(painter,source,wall,target,view,stage,size,area,map);
                Console.WriteLine("Same-frame scroll, CJK edits and caret, exact colors at 85%, adaptive backing, 6 zones and both gradients OK");
            }
            finally
            {
                Release(ref view); Release(ref target); Release(ref stage); Release(ref source); Release(ref wall);
            }
        }
    }
}
