using System;
using System.Drawing;

namespace LumaPane
{
    // A value snapshot, including geometry for contain mode. It never holds
    // textures or grants. Fades alone need only the wallpaper, never the UI.
    internal struct ReadingStyle
    {
        internal readonly BaseRegionLayout Zones;
        internal readonly Rectangle Picture, Crop, View;
        internal readonly Size Wallpaper;
        internal readonly int Left, Bottom, Softness, Processing;
        internal readonly bool Protect, Dark;
        internal bool Enabled { get { return Zones.Enabled; } }

        private static int Panel(int strength, bool boost)
        {
            return 100 - (boost ? LightTone.Weight(strength) : strength);
        }

        internal ReadingStyle(Profile p, Rectangle client, Size wallpaper, int argb)
        {
            bool split = p.OverlayRegions, boost = p.LightBoost;
            int main = Panel(p.Strength, boost);
            Zones = new BaseRegionLayout(client, main, split ? Panel(p.OverlaySide, boost) : main,
                split ? Panel(p.OverlayTop, boost) : main, split ? Panel(p.OverlayBottom, boost) : main,
                p.SidePercent, p.TopPercent, p.BottomPercent, split ? Panel(p.OverlayFooter, boost) : main,
                split ? Panel(p.OverlayTools, boost) : main, p.FooterPercent, p.InputWidth, p.ToolsPercent, argb);
            View = client;
            Wallpaper = wallpaper;
            Overlay.Layout(new Rectangle(Point.Empty, client.Size), wallpaper, p.Fit, out Picture, out Crop);
            Left = p.LeftFade;
            Bottom = p.BottomFade;
            Protect = p.ProtectText;
            Processing = boost ? 1 : 0;
            Dark = false;
            Softness = 0;
        }

        internal ReadingStyle(Profile p, BaseRegionLayout zones, Rectangle visible, Size wallpaper, Rectangle source)
        {
            Zones = zones;
            Picture = new Rectangle(Point.Empty, visible.Size);
            View = visible;
            Wallpaper = wallpaper;
            Crop = source;
            Left = p.LeftFade;
            Bottom = p.BottomFade;
            Protect = p.ProtectText;
            Processing = 2;
            Dark = p.DarkBase;
            Softness = p.Softness;
        }

        internal bool Matches(ReadingStyle other)
        {
            return Zones.Matches(other.Zones) && Picture == other.Picture && View == other.View &&
                Wallpaper == other.Wallpaper && Crop == other.Crop && Left == other.Left && Bottom == other.Bottom &&
                Protect == other.Protect && Processing == other.Processing && Dark == other.Dark && Softness == other.Softness;
        }
    }

    internal sealed partial class LightPainter
    {
        private static byte[] compiledReading, compiledFade;
        private IntPtr readingPixel, fadePixel;

        // The desktop may present a newer client frame before the next WGC
        // notification. Every interior pixel comes from one matched pair of
        // client and stroke map, including the paper between the strokes.
        private const string ReadingShader = Shader + @"
Texture2D<float> strokes : register(t2);
float shadeAt(float2 position) {
    float2 xy = (position + extent.xy) * extent.zw;
    float left = 1.0 - smoothstep(0.0, 0.46, xy.x);
    float bottom = smoothstep(0.54, 1.0, xy.y);
    return (1.0 - reading.x * left) * (1.0 - reading.y * bottom);
}
float4 layerAt(Interpolated input, float amount) {
    float2 uv = (input.position.xy - picture.xy) * picture.zw;
    if (any(uv < 0.0) || any(uv >= 1.0) || amount <= 0.0) return 0;
    float3 wall = wallpaperAt(crop.xy + uv * crop.zw);
    return amount * (reading.w == 1.0 ? boost(wall) : float4(wall, 1));
}
float4 FadePixel(Interpolated input) : SV_Target {
    // No client texture is bound. Reduce the wallpaper contribution near
    // each edge so that unmodified native labels remain visible through it.
    float4 layer = layerAt(input, strengthAt(input));
    float falloff = shadeAt(input.position.xy);
    layer.rgb *= falloff;
    return layer * (0.48 + 0.52 * falloff);
}
float3 contrastAt(float2 xy, float3 paper, float coverage) {
    // A narrow, soft backing is evaluated against the composited background.
    // Only the backing moves towards black or white, never the selected RGB.
    const float3 weights = float3(0.2126, 0.7152, 0.0722);
    float level = dot(ink.rgb, weights);
    float luminance = dot(paper, weights);
    bool bright = level >= 0.48;
    float limit = bright ? max(0.045, level * 0.58 - 0.22) : min(0.97, level * 0.85 + 0.59);
    [branch] if (bright ? luminance <= limit : luminance >= limit) return paper;
    float2 pixelSize = delta.xy * 2.0 / bounds.zw;
    float2 uv = xy * pixelSize;
    float2 a = 0.82 * pixelSize, b = float2(a.x, -a.y);
    float support = max(max(strokes.SampleLevel(linearClamp,uv-a,0), strokes.SampleLevel(linearClamp,uv+a,0)),
                        max(strokes.SampleLevel(linearClamp,uv-b,0), strokes.SampleLevel(linearClamp,uv+b,0)));
    float2 wide = 1.60 * pixelSize, diag = float2(wide.x,-wide.y);
    float fringe = max(max(strokes.SampleLevel(linearClamp,uv-wide,0), strokes.SampleLevel(linearClamp,uv+wide,0)),
                       max(strokes.SampleLevel(linearClamp,uv-diag,0), strokes.SampleLevel(linearClamp,uv+diag,0)));
    float strength = smoothstep(0.0,0.74,max(support,coverage));
    strength = max(strength,0.42*smoothstep(0.0,0.74,fringe));
    float k = bright ? (luminance-limit)/max(luminance, 0.001) : (limit-luminance)/max(1.0-luminance, 0.001);
    return lerp(paper, bright ? 0.0 : 1.0, strength * saturate(k));
}
float4 ReadingPixel(Interpolated input) : SV_Target {
    float2 pos = input.position.xy;
    float2 uv = bounds.xy + pos * (delta.xy * 2.0);
    float4 ui = client.SampleLevel(linearClamp, uv, 0);
    float amount = strengthAt(input);
    float4 layer = reading.w == 2.0 ? composeBase(input,amount,false) : layerAt(input,amount);
    float factor = shadeAt(pos);
    if (ui.a < 0.01) return float4(layer.rgb*factor,layer.a);
    // Preserve colour-coded warnings, links and syntax when the wallpaper
    // is bright. The underlay already excludes high-chroma client pixels.
    float chroma = max(ui.r, max(ui.g,ui.b)) - min(ui.r, min(ui.g,ui.b));
    float accent = smoothstep(0.15,0.38,chroma);
    if (reading.w != 2.0) layer *= 1.0 - 0.72 * accent;
    float3 paper = layer.rgb + (1.0-layer.a) * ui.rgb;
    // Keep native ink out of the base gradient. In ordinary mode a zero
    // strength zone or a contain margin keeps the client's original fill.
    float fade = saturate(amount * 10.0) * (1.0-accent);
    if (reading.w == 2.0) {
        float level = dot(ui.rgb,float3(0.2126,0.7152,0.0722));
        fade *= smoothstep(0.16,0.84,lerp(level,1.0-level,tuning.w));
    } else if (layer.a <= 0.0) fade = 0.0;
    paper *= lerp(1.0, factor, fade);
    [branch] if (ink.r >= 0.0) {
        float coverage = strokes.Load(int3(pos,0));
        if (coverage >= 0.999) return float4(ink.rgb,1);
        [branch] if (reading.z > 0.0) {
            // Sample the stroke map in view space even for an inset crop.
            // Keep antialiased edges continuous. A small midtone lift
            // helps thin secondary labels without hardening their contours.
            coverage += 0.55 * coverage * (1.0 - coverage);
            paper = contrastAt(pos, paper, coverage);
        }
        paper = lerp(paper, ink.rgb, coverage);
    }
    return float4(paper, 1);
}";

        internal void PaintReading(IntPtr wallpaper, IntPtr client, Size frame, IntPtr target,
                                   ReadingStyle style, InkMap map, bool changed)
        {
            if (!style.Enabled || !style.Zones.Client.Contains(style.View) ||
                (style.Zones.TextArgb != 0 && (client == IntPtr.Zero || map == null)) ||
                (client == IntPtr.Zero && style.Processing == 2))
                throw new ArgumentException("Invalid reading surface.");
            if (client != IntPtr.Zero) ClientArea(style.View, frame);
            Render(wallpaper, target, style.Crop, style.Wallpaper, style.View.Size, 1f, client,
                style.View, frame, style.Dark, style.Softness, style.Zones, style, map, changed);
        }

        private void DrawReading(IntPtr wallpaper, IntPtr client, IntPtr target, Size output, ref Uniforms data,
                                 Rectangle view, ReadingStyle style, InkMap map, bool changed)
        {
            IntPtr coverage = IntPtr.Zero;
            if (style.Zones.TextArgb != 0) coverage = map.Prepare(this, client, view, changed, ref data);
            data.OriginX = style.Picture.X;
            data.OriginY = style.Picture.Y;
            data.ScaleX = 1f / style.Picture.Width;
            data.ScaleY = 1f / style.Picture.Height;
            data.ClientOffsetX = view.Left - style.Zones.Client.Left;
            data.ClientOffsetY = view.Top - style.Zones.Client.Top;
            data.InverseWidth = 1f / style.Zones.Client.Width;
            data.InverseHeight = 1f / style.Zones.Client.Height;
            data.Processing = style.Processing;
            data.Protect = style.Protect ? 1f : 0f;
            data.LeftFade = style.Left * 0.0085f;
            data.BottomFade = style.Bottom * 0.0085f;
            IntPtr shader = client == IntPtr.Zero ? OptionalPixel("FadePixel", ref compiledFade, ref fadePixel)
                : OptionalPixel("ReadingPixel", ref compiledReading, ref readingPixel);
            DrawPass(wallpaper, client, target, output, ref data, shader, coverage);
        }

#if LUMAPANE_TESTS
        // Synthetic charts inspect coverage, independently of presentation.
        internal void PaintCoverage(IntPtr client, IntPtr target, Rectangle crop, Size size, InkMap map)
        {
            var data = new Uniforms();
            IntPtr view = IntPtr.Zero;
            try
            {
                BindClient(client, ClientArea(crop, size), size, ref data, out view);
                map.Raster(this, view, target, crop, ref data);
            }
            finally { Release(ref view); }
        }
#endif
    }
}
