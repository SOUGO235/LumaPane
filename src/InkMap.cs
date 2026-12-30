using System;
using System.Drawing;

namespace LumaPane
{
    internal sealed partial class LightPainter
    {
        private static byte[] compiledBlocks, compiledControls;
        private static byte[] compiledMaterials, compiledSurfaces, compiledBridge, compiledInterior, compiledEdges;
        private IntPtr blockPixel, controlPixel;
        private IntPtr materialPixel, surfacePixel, bridgePixel, interiorPixel, edgePixel;

        // One source frame, never two. Cache its spatial summaries and
        // a quarter-resolution field for solid controls. The full-size map
        // holds one byte of coverage per pixel. Auto mode also caches the native
        // theme polarity so the ink never flashes as the wallpaper changes.
        internal sealed class InkMap : IDisposable
        {
            private sealed class Plane : IDisposable
            {
                internal IntPtr Sample, Target;
                internal Plane(LightPainter owner, Size size, uint format)
                {
                    var desc = new TextureDesc { Width = (uint)size.Width, Height = (uint)size.Height,
                        Mips = 1, ArraySize = 1, Format = format,
                        Samples = 1, Bind = ShaderInput | 32 };
                    var device = owner.device;
                    IntPtr tex = IntPtr.Zero;
                    try
                    {
                        Check(Method<CreateTexture>(device, 5)(device, ref desc, IntPtr.Zero, out tex), "Ink map");
                        Check(owner.createView(device, tex, IntPtr.Zero, out Sample), "Ink map SRV");
                        Check(Method<CreateView>(device, 9)(device, tex, IntPtr.Zero, out Target), "Ink map RTV");
                    }
                    catch { Dispose(); throw; }
                    finally { Release(ref tex); }
                }

                public void Dispose()
                {
                    Release(ref Sample);
                    Release(ref Target);
                }
            }

            private Plane means, controls, materials, surfaces, strokes;
            // The last of the five passes writes the final field back to materials.
            internal IntPtr Surfaces { get { return materials.Sample; } }
            internal IntPtr Controls { get { return controls.Sample; } }
            private bool paired;
            private Rectangle area;
            private IntPtr device;

            internal IntPtr Prepare(LightPainter owner, IntPtr client, Rectangle crop, bool changed, ref Uniforms data)
            {
                if (crop != area || device != owner.device) Dispose();
                bool pair = data.Protect > 1.5f;
                if (pair != paired && strokes != null)
                {
                    strokes.Dispose();
                    strokes = null;
                }
                if (!changed && strokes != null) return strokes.Sample;
                paired = pair;
                area = crop;
                device = owner.device;
                if (strokes == null) strokes = new Plane(owner, crop.Size, pair ? 49u : 61u); // RG8 or R8
                Raster(owner, client, strokes.Target, crop, ref data);
                return strokes.Sample;
            }

            internal void Raster(LightPainter owner, IntPtr client, IntPtr destination, Rectangle crop, ref Uniforms data)
            {
                if (crop != area || device != owner.device) Dispose();
                area = crop;
                device = owner.device;
                var size = new Size((crop.Width + 3) / 4, (crop.Height + 3) / 4);
                if (means == null) means = new Plane(owner, size, 28u); // RGBA8
                if (controls == null) controls = new Plane(owner, size, 28u);
                // Two RGBA8 targets at 1/64 area. When only the wallpaper
                // changes, Prepare reuses these and the stroke map together.
                var small = new Size((crop.Width + 7) / 8, (crop.Height + 7) / 8);
                if (materials == null) materials = new Plane(owner, small, 28u);
                if (surfaces == null) surfaces = new Plane(owner, small, 28u);
                var sampling = data;
                sampling.HalfU = 0.5f / small.Width;
                sampling.HalfV = 0.5f / small.Height;
                owner.DrawPass(IntPtr.Zero, client, materials.Target, small, ref sampling,
                    owner.OptionalPixel("InkMaterials", ref compiledMaterials, ref owner.materialPixel));
                owner.DrawPass(materials.Sample, IntPtr.Zero, surfaces.Target, small, ref sampling,
                    owner.OptionalPixel("InkSurfaces", ref compiledSurfaces, ref owner.surfacePixel));
                owner.DrawPass(surfaces.Sample, client, materials.Target, small, ref sampling,
                    owner.OptionalPixel("InkBridge", ref compiledBridge, ref owner.bridgePixel));
                owner.DrawPass(materials.Sample, IntPtr.Zero, surfaces.Target, small, ref sampling,
                    owner.OptionalPixel("InkInterior", ref compiledInterior, ref owner.interiorPixel));
                owner.DrawPass(surfaces.Sample, IntPtr.Zero, materials.Target, small, ref sampling,
                    owner.OptionalPixel("InkEdges", ref compiledEdges, ref owner.edgePixel));
                sampling.HalfU = 0.5f / size.Width;
                sampling.HalfV = 0.5f / size.Height;
                owner.DrawPass(IntPtr.Zero, client, means.Target, size, ref sampling,
                    owner.OptionalPixel("InkBlocks", ref compiledBlocks, ref owner.blockPixel));
                owner.DrawPass(means.Sample, IntPtr.Zero, controls.Target, size, ref sampling,
                    owner.OptionalPixel("InkControls", ref compiledControls, ref owner.controlPixel));
                owner.DrawPass(means.Sample, client, destination, crop.Size, ref sampling,
                    owner.OptionalPixel("InkPixel", ref compiledInk, ref owner.inkPixel), controls.Sample);
            }

            public void Dispose()
            {
                if (means != null) means.Dispose();
                if (controls != null) controls.Dispose();
                if (materials != null) materials.Dispose();
                if (surfaces != null) surfaces.Dispose();
                if (strokes != null) strokes.Dispose();
                means = controls = materials = surfaces = strokes = null;
                device = IntPtr.Zero;
                area = Rectangle.Empty;
            }
        }

        private const string InkInputs = Common + @"
Texture2D<float4> blocks : register(t0);
float4 inkSample(float2 uv) {
    float4 sample = client.SampleLevel(linearClamp,
        clamp(uv, bounds.xy + delta.xy, bounds.xy + bounds.zw - delta.xy), 0);
    // WGC stores partially transparent chrome premultiplied. Compare its
    // straight colour, otherwise thin labels disappear as panel alpha drops.
    sample.rgb = saturate(sample.rgb / max(sample.a, 0.14));
    return sample;
}
float gray(float3 rgb) { return dot(rgb, float3(0.2126, 0.7152, 0.0722)); }

";

        private const string InkShader = InkInputs + @"

// Extra channels of the 4x4 summary describe an enclosed, solid mark.
// Sample beyond both sides of the mark. A pane or long strip usually
// continues in at least one direction. Work in client pixels only.
float4 neighbourhood(float2 uv, float2 step) {
    float2 dx = float2(step.x,0.0), dy = float2(0.0,step.y);
    return float4(gray(inkSample(uv-dx).rgb), gray(inkSample(uv+dx).rgb),
                  gray(inkSample(uv-dy).rgb), gray(inkSample(uv+dy).rgb));
}
// A line of type can cross all four probes when its spacing matches
// the sampling radius. Check the surrounding surface off both axes too.
float4 outsideSamples(float2 uv, float2 r) {
    float2 d = float2(r.x, -r.y);
    return float4(gray(inkSample(uv-r).rgb), gray(inkSample(uv+d).rgb),
                  gray(inkSample(uv-d).rgb), gray(inkSample(uv+r).rgb));
}
float4 controlSeed(float2 uv, float4 taps) {
    float level = dot(taps,0.25);
    float4 plain = float4(level,0,0,0);
    [branch] if (any(abs(taps-level) > 0.055)) return plain;
    // delta.xy is a half texel. Probe 48 and 66 pixels out so a
    // neighbouring glyph in the first ring need not break the silhouette.
    float4 ring = neighbourhood(uv,delta.xy*96.0);
    [branch] if (all(abs(ring-level)<0.17)) return plain;
    float4 outer = neighbourhood(uv,delta.xy*132.0);
    float4 below = min(ring,outer), above = max(ring,outer);
    float light = level - max(max(below.x,below.y),max(below.z,below.w));
    float dark = min(min(above.x,above.y),min(above.z,above.w)) - level;
    float difference = max(light,dark);
    [branch] if (difference < 0.18) return plain;
    float4 near = neighbourhood(uv,delta.xy*7.0);
    float wide = dot(1.0-smoothstep(0.045,0.12,abs(near-level)),1.0);
    [branch] if (wide <= 2.1) return plain;
    float4 corner = outsideSamples(uv,delta.xy*float2(5,5));
    if (dot(1.0-smoothstep(0.04,0.11,abs(corner-level)),1.0)<2.8) return plain;
    float polarity = light>dark ? 1.0 : -1.0;
    float outside = dot(light>dark ? below : above,0.25);
    float gate = max(0.14,abs(outside-level)*0.80);
    float4 support = step(gate,(level-outsideSamples(uv,delta.xy*float2(108,42)))*polarity)
                   + step(gate,(level-outsideSamples(uv,delta.xy*float2(80,86)))*polarity)
                   + step(gate,(level-outsideSamples(uv,delta.xy*float2(38,116)))*polarity);
    if (any(support < 2) || dot(support,1.0) < 10) return plain;
    float score = smoothstep(0.18,0.31,difference) * smoothstep(2.1,3.0,wide);
    return float4(level,score,score*outside,score*level);
}
float4 InkBlocks(Interpolated input) : SV_Target {
    // Each bilinear tap averages four physical pixels.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 8.0);
    float2 a = delta.xy * 2.0, b = float2(a.x, -a.y);
    float3 tl = inkSample(uv-a).rgb, tr = inkSample(uv+b).rgb;
    float3 bl = inkSample(uv-b).rgb, br = inkSample(uv+a).rgb;
    // Coloured badges and chart cells use the native accent path.
    float3 average = (tl+tr+bl+br)*0.25;
    float spread = max(average.r,max(average.g,average.b))-min(average.r,min(average.g,average.b));
    if (spread>0.16) return float4(gray(average),0,0,0);
    return controlSeed(uv,float4(gray(tl),gray(tr),gray(bl),gray(br)));
}

// The action inside a filled button often has the same shade as the
// outside panel. Opposing support keeps the action even when its colour
// by itself provides no way to tell the inside from the outside.
float4 seedAt(float2 p) { return blocks.SampleLevel(linearClamp,p,0); }
float4 seedPair(float2 p, float2 v, out float both) {
    float4 a=seedAt(p-v), b=seedAt(p+v);
    both = min(a.y,b.y);
    return a+b;
}
float4 InkControls(Interpolated input) : SV_Target {
    float2 p = input.uv;
    // Here tuning.yz is half of a four-pixel block. Check opposite
    // sides at the same distance to avoid joining adjacent icons.
    float2 d = tuning.yz * 3.0, b = float2(d.x,-d.y);
    float4 close, far, outer;
    float4 core = seedAt(p);
    core += seedPair(p,float2(d.x,0),close.x) + seedPair(p,float2(0,d.y),close.y);
    core += seedPair(p,d,close.z) + seedPair(p,b,close.w);
    float2 r = tuning.yz * 7.0, v = float2(r.x,-r.y);
    float4 annulus = seedPair(p,float2(r.x,0),far.x) + seedPair(p,float2(0,r.y),far.y)
                + seedPair(p,r,far.z) + seedPair(p,v,far.w);
    float2 t = tuning.yz*9.0, u = float2(t.x,-t.y)*0.74;
    float4 rim = seedPair(p,float2(t.x,0),outer.x) + seedPair(p,float2(0,t.y),outer.y)
                + seedPair(p,u,outer.z) + seedPair(p,u*float2(1,-1),outer.w);
    float3 total = core.gba, band = annulus.gba, wide = rim.gba;
    float4 pairs = max(close,max(far,outer));
    float across = dot(pairs,1.0);
    float enclosure = smoothstep(0.015,0.25,across);
    float confidence = max(enclosure, smoothstep(0.02,0.75,total.x+band.x*0.64+wide.x*0.30));
    float solid = max(enclosure,smoothstep(2.6,4.5,total.x));
    // An isolated block can be a gap between letters. Only spread
    // support from a group of consistent samples over an interior.
    float mass = total.x+band.x+wide.x;
    confidence *= smoothstep(0.45,1.28,mass);
    solid *= smoothstep(5.15,6.60,mass);
    float3 weighted = total + (band+wide)*0.37;
    float2 tones = weighted.yz / max(weighted.x,0.001);
    // Confirm thin symbols on compact buttons with the mean fill in
    // the surrounding disk (9 taps) or its two outer rings (16 taps).
    // Reuse their first channel, which already holds mean luminance.
    float span = max(0.55,abs(tones.y-tones.x));
    float polarity = tones.y>tones.x ? 1 : -1;
    float fill = (core.r/9.0 - tones.x) * polarity / span;
    float bandFill = ((annulus.r + rim.r)/16.0 - tones.x) * polarity / span;
    float compact = max(smoothstep(0.61,0.73,fill),smoothstep(0.55,0.70,bandFill)) * smoothstep(0.88,1.0,confidence);
    solid = max(solid,compact);
    // A zero marker means the local block averages are flat and there
    // is no compact control nearby. Reserve one UNORM code for detail.
    float2 h = tuning.yz, k = float2(h.x,-h.y);
    float4 nearMeans = float4(blocks.SampleLevel(linearClamp,p-h,0).r,blocks.SampleLevel(linearClamp,p+h,0).r,
                              blocks.SampleLevel(linearClamp,p-k,0).r,blocks.SampleLevel(linearClamp,p+k,0).r);
    float mean = blocks.SampleLevel(linearClamp,p,0).r;
    float detail = any(abs(nearMeans-mean)>0.0008) ? 1.0/255.0 : 0.0;
    return float4(max(confidence,detail),solid,confidence*tones);
}

float neutralAt(float2 uv) {
    // At the crop boundary clamping every tap to one clipped glyph can
    // erase the first or last row. Reflect nearby taps inside the client.
    float2 nearEdge = clamp(uv, bounds.xy + delta.xy, bounds.xy + bounds.zw - delta.xy);
    uv = 2.0 * nearEdge - uv;
    float4 s = inkSample(uv);
    float lo = min(s.r, min(s.g, s.b));
    float hi = max(s.r, max(s.g, s.b));
    float neutral = saturate((0.50 - (hi - lo)) * 6.0) * saturate(s.a * 7.0);
    return lerp(0.5, (lo + hi) * 0.5, neutral);
}

float4 inkCross(float2 uv, float2 radius) {
    float2 x = float2(radius.x, 0.0);
    float2 y = float2(0.0, radius.y);
    return float4(neutralAt(uv - x), neutralAt(uv + x), neutralAt(uv - y), neutralAt(uv + y));
}
float4 inkCorners(float2 uv, float2 r) {
    float2 d = float2(r.x, -r.y);
    return float4(neutralAt(uv-r), neutralAt(uv+d), neutralAt(uv-d), neutralAt(uv+r));
}
float paperMean(float2 uv) { return blocks.SampleLevel(linearClamp, uv, 0).r; }

Texture2D<float4> controlTiles : register(t2);
float4 InkPixel(Interpolated input) : SV_Target {
    // The crop and output are one-to-one. Position in physical pixels avoids
    // dependence on normalized interpolant precision at fractional DPI.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 2.0);
    float4 s = inkSample(uv);
    float lo = min(s.r, min(s.g, s.b)), hi = max(s.r, max(s.g, s.b));
    float chroma = hi - lo;
    [branch] if (s.a < 0.04 || chroma >= 0.69) return 0.0;
    float c = gray(s.rgb);
    int3 tile = int3(input.position.xy * 0.25, 0);
    [branch] if (controlTiles.Load(tile).r == 0 && abs(c-blocks.Load(tile).r)<0.012) return 0.0;
    float4 sides = inkCross(uv, delta.xy * 6.0);
    // Reject unbroken fills before testing the surrounding type. Keep wide
    // crossings even if all four near samples land on the same stroke.
    [branch] if (all(abs(sides - c) < 0.055) &&
        abs(neutralAt(uv + delta.xy * 9.0) - c) < 0.055 &&
        abs(neutralAt(uv - delta.xy * 9.0) - c) < 0.055 &&
        all(abs(inkCross(uv,delta.xy*10.0)-c) < 0.055)) return 0.0;

    // A flat strip next to a different pane can look like a stem if the
    // surrounding ring also crosses into dense type on the other side.
    // Check both distances. A wide horizontal stem can fill the first
    // seven pixels on both sides and still end inside the second pair.
    [branch] if (all(abs(sides.xy - c) < 0.035)) {
        float2 step = float2(delta.x*14.0,0);
        float2 along = float2(neutralAt(uv-step), neutralAt(uv+step));
        float4 across = inkCorners(uv,delta.xy*float2(8,5));
        if (all(abs(along - c) < 0.035) &&
            all(abs(float2(neutralAt(uv-2*step),neutralAt(uv+2*step)) - c) < 0.035) &&
            ((abs(sides.z-c) < 0.035 && all(abs(across.xy-c) < 0.035)) ||
             (abs(sides.w-c) < 0.035 && all(abs(across.zw-c) < 0.035)))) return 0.0;
    }
    float2 r = tuning.yz;
    // Eight neighbourhood averages vote on polarity instead of four single
    // pixels which often alternate between paper and ink within a CJK glyph.
    float2 mid = input.position.xy * (0.5 * r);
    float2 a = r * float2(4.0, 6.0), b = r * float2(6.0, -4.0);
    float2 x = float2(r.x * 5.0, 0), y = float2(0, r.y * 5.0);
    float surround = (paperMean(mid-a)+paperMean(mid+a)+paperMean(mid-b)+paperMean(mid+b)
                    + paperMean(mid-x)+paperMean(mid+x)+paperMean(mid-y)+paperMean(mid+y)) * 0.125;
    // Dense glyphs near a clipped row can fill the entire near ring.
    // Vote farther into the client rather than repeating its border pixel.
    [branch] if (abs(surround-0.5) < 0.34) {
        float2 center = clamp(mid, min(0.50, 16*r), max(0.50, 1.0-16*r));
        float2 u = r*float2(8,14), w = r*float2(14,-8);
        float2 m = r*float2(12,4), n = r*float2(4,-12);
        float broad = (paperMean(center-u)+paperMean(center+u)+paperMean(center-w)+paperMean(center+w)
                      + paperMean(center-m)+paperMean(center+m)+paperMean(center-n)+paperMean(center+n)) * 0.125;
        surround = lerp(surround, broad, 0.70);
    }
    // A dense run of large bold text can cover most of the near
    // samples. Check a wider, staggered set before reversing polarity.
    [branch] if (abs(surround-0.5) < 0.21) {
        float2 center = clamp(mid,min(0.5,26*r),max(0.5,1.0-26*r));
        float2 a1 = r*float2(7,19), a2 = r*float2(17,9);
        float2 a3 = r*float2(12,-16), a4 = r*float2(20,-4);
        float open = (paperMean(center-a1)+paperMean(center+a1)+paperMean(center-a2)+paperMean(center+a2)
                    + paperMean(center-a3)+paperMean(center+a3)+paperMean(center-a4)+paperMean(center+a4)) * 0.125;
        float2 a5 = r*float2(22,13), a6 = r*float2(2,-25);
        float2 a7 = r*float2(16,-20), a8 = r*float2(25,-3);
        float edge = (paperMean(center-a5)+paperMean(center+a5)+paperMean(center-a6)+paperMean(center+a6)
                    + paperMean(center-a7)+paperMean(center+a7)+paperMean(center-a8)+paperMean(center+a8)) * 0.125;
        surround = lerp(surround,0.5*(open+edge),0.82);
    }
    // Break the last close votes with distant staggered samples.
    // A single large CJK glyph can span most of the previous rings.
    [branch] if (abs(surround-0.5)<0.08) {
        float2 center = clamp(mid,min(0.50,46*r),max(0.50,1.0-46*r));
        float2 e = r*float2(31,11), f = r*float2(13,-33);
        float2 g = r*float2(41,-23), h = r*float2(21,43);
        float distant = (paperMean(center-e)+paperMean(center+e)+paperMean(center-f)+paperMean(center+f)
                       + paperMean(center-g)+paperMean(center+g)+paperMean(center-h)+paperMean(center+h)) * 0.125;
        surround = lerp(surround,distant,0.64);
    }
    float invert = surround < 0.5 ? 1.0 : 0.0;
    float v = lerp(c, 1.0-c, invert);
    [branch] if (v >= 0.95) return 0.0;
    sides = lerp(sides, 1.0-sides, invert);
    float paper = max(min(sides.x,sides.y), min(sides.z,sides.w));
    [branch] if (paper < 0.84) {
        // Find paper on both sides, or in each quadrant at a crossing.
        // Preserve a filled corner even when three quadrants see paper.
        float4 farSide = inkCross(uv, delta.xy * 12.0);
        sides = max(sides, lerp(farSide, 1.0-farSide, invert));
        float4 nearDiag = inkCorners(uv, delta.xy * 4.0);
        float4 farDiag = inkCorners(uv, delta.xy * 9.0);
        float4 outer = inkCorners(uv, delta.xy * 13.0);
        float4 wide = inkCross(uv, delta.xy * 17.0);
        sides = max(sides, lerp(wide,1.0-wide,invert));
        nearDiag = lerp(max(nearDiag,outer), min(nearDiag,outer), invert);
        float4 q = max(max(sides.xyxy, sides.zzww),
                       max(lerp(nearDiag,1.0-nearDiag,invert),lerp(farDiag,1.0-farDiag,invert)));
        paper = min(min(q.x,q.y),min(q.z,q.w));
        [branch] if (paper < 0.78) {
            // Pick up tightly spaced intersections without carrying a
            // one-sided sample across a filled panel edge.
            float4 offA = inkCorners(uv,delta.xy*float2(6.0,15.0));
            float4 offB = inkCorners(uv,delta.xy*float2(15.0,6.0));
            q = max(q, max(lerp(offA,1.0-offA,invert),lerp(offB,1.0-offB,invert)));
            float4 nearCross = inkCross(uv,delta.xy*3.0);
            float4 diagonal = inkCorners(uv,delta.xy*float2(19,19));
            nearCross = lerp(nearCross,1.0-nearCross,invert);
            q = max(q,max(nearCross.xyxy,nearCross.zzww));
            q = max(q,lerp(diagonal,1.0-diagonal,invert));
            // At a bold intersection, one quadrant can land entirely
            // on the glyph. Check its local mean before using the second
            // weakest vote. A uniform button corner keeps the veto.
            float2 low = min(q.xy,q.zw), high = max(q.xy,q.zw);
            float weak = min(low.x,low.y);
            float next = min(max(low.x,low.y),min(high.x,high.y));
            float2 dir = float2(low.x < low.y ? -1 : 1, min(q.x,q.y) < min(q.z,q.w) ? -1 : 1);
            float corner = paperMean(mid+dir*r*2.5);
            paper = lerp(weak,next,smoothstep(0.02,0.10,lerp(corner,1.0-corner,invert)-v));
        }
    }
    // A tinted glyph's core can be warmer or cooler than its edges.
    // Compare chroma with stroke contrast so anti-aliasing does not turn
    // the edges into ink while cutting a hole in the middle of the stem.
    float diff = paper - v;
    float neutral = 1.0 - smoothstep(0.10,0.18,chroma);
    float tint = 1.0 - smoothstep(0.32,0.48,chroma / max(0.18,diff));
    neutral = max(neutral, tint * (1.0-smoothstep(0.20,0.28,chroma)));
    [branch] if (chroma > 0.10) {
        // A one-pixel RGB fringe can border a neutral ClearType stem. Do
        // not promote isolated coloured symbols, code or syntax highlighting.
        float3 l = inkSample(uv-float2(2*delta.x,0)).rgb;
        float3 h = inkSample(uv+float2(2*delta.x,0)).rgb;
        float3 stem = lerp(min(l,h), max(l,h), invert);
        float stemChroma = max(stem.r,max(stem.g,stem.b))-min(stem.r,min(stem.g,stem.b));
        float edge = (1.0-smoothstep(0.03,0.10,stemChroma)) *
                     (1.0-smoothstep(0.28,0.43,lerp(gray(stem),1.0-gray(stem),invert)));
        float opposite = max(-(s.r-s.b)*(l.r-l.b), -(s.r-s.b)*(h.r-h.b));
        float ramp = 1.0-smoothstep(0.04,0.09,abs(s.g-clamp(s.g,min(s.r,s.b),max(s.r,s.b))));
        edge = max(edge, smoothstep(0.001,0.005,opposite));
        neutral = max(neutral,edge*ramp*(1.0-smoothstep(0.51,0.69,chroma)));
    }
    float alpha = smoothstep(0.035, 0.56, diff);
    [branch] if (diff > 0.03 && diff < 0.56 && neutral > 0.0) {
        // A dim stem and a bright stem's antialiased edge can have exactly
        // the same grey. Normalize by the local peak only for the former.
        float4 local = inkCross(uv, delta.xy * 2.0);
        local = lerp(local, 1.0-local, invert);
        float peak = paper - min(v, min(min(local.x, local.y), min(local.z, local.w)));
        float relative = smoothstep(0.03, clamp(0.96*peak,0.17,0.56),diff);
        alpha = lerp(alpha,relative,0.88);
    }
    float coverage = neutral * smoothstep(0.0,0.055,abs(surround-0.5)) *
                     smoothstep(0.51,0.72,paper) * alpha;
    if (reading.z > 1.5) return float4(coverage,invert,coverage,coverage);
    return coverage;
}";
    }
}
