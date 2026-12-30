using System;
using System.Drawing;

namespace LumaPane
{
    // A value snapshot, including geometry for contain mode. It never holds
    // textures or grants. A standalone shade needs neither texture.
    internal struct ReadingStyle
    {
        internal readonly BaseRegionLayout Zones;
        internal readonly Rectangle Picture, Crop, View;
        internal readonly Size Wallpaper;
        internal readonly int Left, Bottom, Softness, Processing;
        internal readonly bool Protect, Dark, Automatic;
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
            Automatic = argb != 0 && p.ThemeText;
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
            Automatic = zones.TextArgb != 0 && p.ThemeText;
            Processing = 2;
            Dark = p.DarkBase;
            Softness = p.Softness;
        }

        internal bool Matches(ReadingStyle other)
        {
            return Zones.Matches(other.Zones) && Picture == other.Picture && View == other.View &&
                Wallpaper == other.Wallpaper && Crop == other.Crop && Left == other.Left && Bottom == other.Bottom &&
                Automatic == other.Automatic && Protect == other.Protect && Processing == other.Processing && Dark == other.Dark && Softness == other.Softness;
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
Texture2D<float2> strokes : register(t2);
Texture2D<float4> controls : register(t3);
Texture2D<float4> surfaces : register(t4);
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
    // Keep the DWM wallpaper in place. When no client colours were
    // requested this pass is just a stationary, transparent black shade.
    float2 uv = (input.position.xy - picture.xy) * picture.zw;
    if (any(uv < 0.0) || any(uv >= 1.0)) return 0;
    float visible = saturate(100.0 * strengthAt(input));
    float opacity = 0.48 * (1.0 - shadeAt(input.position.xy));
    return float4(0,0,0,opacity * visible);
}
float3 contrastAt(float2 xy, float3 paper, float coverage, float3 color) {
    // A narrow, soft backing is evaluated against the composited background.
    // Only the backing moves towards black or white, never the selected RGB.
    const float3 weights = float3(0.2126, 0.7152, 0.0722);
    float level = dot(color, weights);
    // Strong red or blue can look brighter than a simple RGB average.
    float luminance = sqrt(dot(paper * paper, weights));
    bool bright = level >= 0.48;
    float limit = bright ? max(0.045, level * 0.58 - 0.22) : min(0.97, level * 0.85 + 0.59);
    [branch] if (bright ? luminance <= limit : luminance >= limit) return paper;
    float2 pixelSize = delta.xy * 2.0 / bounds.zw;
    float2 uv = xy * pixelSize;
    float2 a = 0.65 * pixelSize, b = float2(a.x, -a.y);
    float support = max(max(strokes.SampleLevel(linearClamp,uv-a,0).r, strokes.SampleLevel(linearClamp,uv+a,0).r),
                        max(strokes.SampleLevel(linearClamp,uv-b,0).r, strokes.SampleLevel(linearClamp,uv+b,0).r));
    float2 wide = 1.60 * pixelSize, diag = float2(wide.x,-wide.y);
    float fringe = max(max(strokes.SampleLevel(linearClamp,uv-wide,0).r, strokes.SampleLevel(linearClamp,uv+wide,0).r),
                       max(strokes.SampleLevel(linearClamp,uv-diag,0).r, strokes.SampleLevel(linearClamp,uv+diag,0).r));
    float strength = smoothstep(0.0,0.57,max(support,coverage));
    strength = max(strength,0.42*smoothstep(0.0,0.74,fringe));
    float k = bright ? (luminance-limit)/max(luminance, 0.001) : (limit-luminance)/max(1.0-luminance, 0.001);
    return lerp(paper, bright ? 0.0 : 1.0, strength * saturate(k));
}
float3 accentSample(float2 uv) {
    return client.SampleLevel(linearClamp,
        clamp(uv, bounds.xy + delta.xy, bounds.xy + bounds.zw - delta.xy), 0).rgb;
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
    ui.rgb = saturate(ui.rgb / max(ui.a,0.14));
    float chroma = max(ui.r, max(ui.g,ui.b)) - min(ui.r, min(ui.g,ui.b));
    float preserve = 0, detail = 0, offset = 0;
    [branch] if (ink.r >= 0.0) {
        // A preview can itself be a screenshot of a wallpaper-backed
        // client. Keep the original fill and lettering together. At an
        // edge only copy pixels distinct from the surrounding panel.
        uint w,h;
        surfaces.GetDimensions(w,h);
        float4 surface = surfaces.SampleLevel(linearClamp,pos*0.125/max(float2(w,h),1.0),0);
        float level = dot(ui.rgb,float3(0.2126,0.7152,0.0722));
        offset = level-surface.z;
        preserve = max(smoothstep(0.27,0.67,surface.x),
                       smoothstep(0.10,0.47,surface.y)*smoothstep(0.011,0.037,abs(offset)));
        detail = smoothstep(0.12,0.52,surface.w);
        if (preserve >= 0.999) return float4(ui.rgb,1);
    }
    float2 mask = ink.r >= 0.0 ? strokes.Load(int3(pos,0)) : 0.0;
    float coverage = mask.r;
    uint bw, bh;
    controls.GetDimensions(bw,bh);
    float2 controlUV = pos * 0.25 / max(float2(bw,bh),1.0);
    float4 marker = ink.r >= 0.0 ? controls.SampleLevel(linearClamp,controlUV,0) : 0;
    bool flat = marker.x == 0.0 && coverage == 0.0 && chroma < 0.035;
    // As a tinted core leaves the neutral range, hand it to the
    // native accent path before its antialiased edges lose opacity.
    float accent = smoothstep(0.12,0.235,chroma);
    if (reading.w != 2.0) {
        float protect = 0.90 * accent;
        [branch] if (!flat && reading.z > 0.0 && ink.r >= 0.0 && layer.a > 0.20) {
            // Retain the native colours of links, status icons and model
            // badges, with a thin rim of their own panel at high strength.
            float2 a = 1.28 * delta.xy, b = float2(a.x,-a.y);
            float3 area = (accentSample(uv-a)+accentSample(uv+a)+
                           accentSample(uv-b)+accentSample(uv+b)) * 0.25;
            float near = max(area.r,max(area.g,area.b)) - min(area.r,min(area.g,area.b));
            float rim = max(accent, 0.82 * smoothstep(0.035,0.17,near));
            protect = lerp(protect, rim, smoothstep(0.20,0.7,layer.a));
        }
        layer *= 1.0-protect;
    }
    float3 color = ink.rgb;
    if (reading.z > 1.5) {
        // Follow the client's own local panel, independent of wallpaper
        // motion. Outside a stroke use the native fill for the backing.
        bool white = coverage > 0.0 ? mask.g > 0.5 : dot(ui.rgb,float3(0.2126,0.7152,0.0722)) < 0.5;
        color = white ? float3(1,1,1) : float3(0.075,0.09,0.115);
    }
    float3 paper = layer.rgb + (1.0-layer.a) * ui.rgb;
    // Keep native ink out of the base gradient. In ordinary mode a zero
    // strength zone or a contain margin keeps the client's original fill.
    float fade = saturate(amount * 10.0) * (1.0-accent);
    if (reading.w == 2.0) {
        float level = dot(ui.rgb,float3(0.2126,0.7152,0.0722));
        fade *= smoothstep(0.16,0.84,lerp(level,1.0-level,tuning.w));
    } else if (layer.a <= 0.0) fade = 0.0;
    // A heavy black shade must not turn a light theme into a dark
    // panel behind dark text. Keep the direction and soften its depth.
    if (reading.z > 0.0 && ink.r >= 0.0 && dot(color,float3(0.2126,0.7152,0.0722)) < 0.48)
        fade *= 0.44;
    paper *= lerp(1.0, factor, fade);
    // Keep the full silhouettes of pale chart cells. Treating the
    // outlines as text would leave only a few bright corners.
    [branch] if (detail > 0) {
        // Neutral text can be as dim as a chart cell. Honour a confirmed
        // stroke when it stands apart from the local fill. Keep coloured
        // links and the contents of actual previews on their native path.
        float stroke = smoothstep(0.102,0.161,abs(offset))*smoothstep(0.01,0.14,coverage);
        detail *= 1.0-stroke*(1.0-smoothstep(0.015,0.048,chroma));
        float shift = offset*(1-smoothstep(0.115,0.18,abs(offset)));
        float3 relief = lerp(saturate(paper+layer.a*shift*1.6),ui.rgb,max(accent,smoothstep(0.119,0.168,abs(offset))));
        if (detail>=0.91) return float4(lerp(relief,ui.rgb,preserve),1);
        paper = lerp(paper,relief,detail);
        coverage *= 1.0-detail;
    }
    [branch] if (!flat && ink.r >= 0.0) {
        // The wide parts of an icon and the cut-outs inside it belong together.
        // Preserve the control's own polarity. Recolouring a dark arrow on a
        // light button to match the surrounding page would erase it.
        [branch] if (marker.x > 0.01) {
            float2 tones = marker.zw/marker.x;
            float level = dot(ui.rgb,float3(0.2126,0.7152,0.0722));
            float diff = tones.y-tones.x;
            float contrast = (level-tones.x)*(diff>0?1.0:-1.0);
            float edge = smoothstep(max(0.105,0.23*abs(diff)),max(0.18,0.62*abs(diff)),contrast);
            // A filled control has a sizeable interior even when its icon
            // punches a hole in it. Reject isolated bright tiles at a bend
            // or a junction between the thick strokes of display type.
            float interior = marker.y;
            [branch] if (interior > 0.12 && edge < 1.0) {
                float2 a = 1.25 / float2(bw,bh), b = float2(a.x,-a.y);
                float support = controls.SampleLevel(linearClamp,controlUV-a,0).y
                              + controls.SampleLevel(linearClamp,controlUV+a,0).y
                              + controls.SampleLevel(linearClamp,controlUV-b,0).y
                              + controls.SampleLevel(linearClamp,controlUV+b,0).y;
                interior *= smoothstep(0.87,1.62,support);
            }
            float keep = max(smoothstep(0.12,0.58,interior),smoothstep(0.06,0.57,marker.x)*edge);
            float boost = reading.z > 0.0 ? 0.70 * smoothstep(0.12,0.35,contrast) : 0.0;
            float3 native = lerp(ui.rgb, diff>0?1.0:0.0, boost*(1.0-smoothstep(0.1,0.2,chroma)));
            if (keep >= 0.999) return float4(lerp(native,ui.rgb,preserve),1);
            paper = lerp(paper, native, keep);
            coverage *= 1.0-keep;
        }
        if (coverage >= 0.999) return float4(lerp(color,ui.rgb,preserve),1);
        [branch] if (reading.z > 0.0) {
            // Sample the stroke map in view space even for an inset crop.
            // Keep antialiased edges continuous. A small midtone lift
            // helps thin secondary labels without hardening their contours.
            coverage += 0.29 * coverage * (1.0 - coverage);
            paper = lerp(contrastAt(pos, paper, coverage, color), paper, accent);
        }
        paper = lerp(paper, color, coverage);
    }
    return float4(lerp(paper,ui.rgb,preserve), 1);
}";

        internal void PaintFade(IntPtr target, ReadingStyle style)
        {
            if (!style.Enabled || style.Zones.TextArgb != 0 || style.Processing == 2 || target == IntPtr.Zero ||
                !style.Zones.Client.Contains(style.View)) throw new ArgumentException("Invalid shade surface.");
            lock (gate)
            {
                if (context == IntPtr.Zero) throw new ObjectDisposedException("LightPainter");
                var data = new Uniforms();
                SetRegions(ref data, style.Zones, style.View, style.View.Size);
                DrawReading(IntPtr.Zero, IntPtr.Zero, target, style.View.Size, ref data, style.View, style, null, false);
            }
        }

        internal void PaintReading(IntPtr wallpaper, IntPtr client, Size frame, IntPtr target,
                                   ReadingStyle style, InkMap map, bool changed)
        {
            if (!style.Enabled || !style.Zones.Client.Contains(style.View) ||
                (style.Zones.TextArgb != 0 && map == null) || client == IntPtr.Zero)
                throw new ArgumentException("Invalid reading surface.");
            ClientArea(style.View, frame);
            Render(wallpaper, target, style.Crop, style.Wallpaper, style.View.Size, 1f, client,
                style.View, frame, style.Dark, style.Softness, style.Zones, style, map, changed);
        }

        private void DrawReading(IntPtr wallpaper, IntPtr client, IntPtr target, Size output, ref Uniforms data,
                                 Rectangle view, ReadingStyle style, InkMap map, bool changed)
        {
            data.Protect = style.Automatic ? 2f : style.Protect ? 1f : 0f;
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
            data.LeftFade = style.Left * 0.0085f;
            data.BottomFade = style.Bottom * 0.0085f;
            IntPtr shader = client == IntPtr.Zero ? OptionalPixel("FadePixel", ref compiledFade, ref fadePixel)
                : OptionalPixel("ReadingPixel", ref compiledReading, ref readingPixel);
            DrawPass(wallpaper, client, target, output, ref data, shader, coverage,
                coverage == IntPtr.Zero ? IntPtr.Zero : map.Controls,
                coverage == IntPtr.Zero ? IntPtr.Zero : map.Surfaces);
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
