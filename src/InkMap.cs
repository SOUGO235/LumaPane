using System;
using System.Drawing;

namespace LumaPane
{
    internal sealed partial class LightPainter
    {
        private static byte[] compiledBlocks;
        private IntPtr blockPixel;

        // One source frame, never two. Cache its spatial summaries and
        // one byte of coverage per pixel. Auto mode also caches the native
        // theme polarity so the ink never flashes as the wallpaper changes.
        internal sealed class InkMap : IDisposable
        {
            private sealed class Plane : IDisposable
            {
                internal IntPtr Sample, Target;
                internal Plane(LightPainter owner, Size size, bool pair = false)
                {
                    var desc = new TextureDesc { Width = (uint)size.Width, Height = (uint)size.Height,
                        Mips = 1, ArraySize = 1, Format = pair ? 49u : 61u, // RG8 or R8 UNORM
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

            private Plane means, strokes;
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
                if (strokes == null) strokes = new Plane(owner, crop.Size, pair);
                Raster(owner, client, strokes.Target, crop, ref data);
                return strokes.Sample;
            }

            internal void Raster(LightPainter owner, IntPtr client, IntPtr destination, Rectangle crop, ref Uniforms data)
            {
                if (crop != area || device != owner.device) Dispose();
                area = crop;
                device = owner.device;
                var size = new Size((crop.Width + 3) / 4, (crop.Height + 3) / 4);
                if (means == null) means = new Plane(owner, size);
                var sampling = data;
                sampling.HalfU = 0.5f / size.Width;
                sampling.HalfV = 0.5f / size.Height;
                owner.DrawPass(IntPtr.Zero, client, means.Target, size, ref sampling,
                    owner.OptionalPixel("InkBlocks", ref compiledBlocks, ref owner.blockPixel));
                owner.DrawPass(means.Sample, client, destination, crop.Size, ref sampling,
                    owner.OptionalPixel("InkPixel", ref compiledInk, ref owner.inkPixel));
            }

            public void Dispose()
            {
                if (means != null) means.Dispose();
                if (strokes != null) strokes.Dispose();
                means = strokes = null;
                device = IntPtr.Zero;
                area = Rectangle.Empty;
            }
        }

        private const string InkShader = Common + @"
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
float4 InkBlocks(Interpolated input) : SV_Target {
    // Each bilinear tap averages four physical pixels.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 8.0);
    float2 a = delta.xy * 2.0, b = float2(a.x, -a.y);
    float tl = gray(inkSample(uv-a).rgb), tr = gray(inkSample(uv+b).rgb);
    float bl = gray(inkSample(uv-b).rgb), br = gray(inkSample(uv+a).rgb);
    return (tl+tr+bl+br) * 0.25;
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

float4 InkPixel(Interpolated input) : SV_Target {
    // The crop and output are one-to-one. Position in physical pixels avoids
    // dependence on normalized interpolant precision at fractional DPI.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 2.0);
    float4 s = inkSample(uv);
    float lo = min(s.r, min(s.g, s.b)), hi = max(s.r, max(s.g, s.b));
    float chroma = hi - lo;
    [branch] if (s.a < 0.04 || chroma >= 0.69) return 0.0;
    float c = gray(s.rgb);
    float4 sides = inkCross(uv, delta.xy * 6.0);
    // Reject unbroken fills before testing the surrounding type. Keep wide
    // crossings even if all four near samples land on the same stroke.
    [branch] if (all(abs(sides - c) < 0.055) &&
        abs(neutralAt(uv + delta.xy * 9.0) - c) < 0.055 &&
        abs(neutralAt(uv - delta.xy * 9.0) - c) < 0.055) return 0.0;

    // A flat strip next to a different pane can look like a stem if the
    // surrounding ring also crosses into dense type on the other side.
    // Test the strip itself before allowing the opposite polarity.
    [branch] if (all(abs(sides.xy - c) < 0.035)) {
        float2 step = float2(delta.x*14.0,0);
        float2 along = float2(neutralAt(uv-step), neutralAt(uv+step));
        float4 across = inkCorners(uv,delta.xy*float2(8,5));
        if (all(abs(along - c) < 0.035) &&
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
    float invert = surround < 0.5 ? 1.0 : 0.0;
    float v = lerp(c, 1.0-c, invert);
    [branch] if (v >= 0.95) return 0.0;
    sides = lerp(sides, 1.0-sides, invert);
    float paper = max(min(sides.x,sides.y), min(sides.z,sides.w));
    [branch] if (paper < 0.84) {
        // Find paper on both sides, or in each quadrant at a crossing.
        // A single step or filled corner must still have one solid quadrant.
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
            paper = min(min(q.x,q.y), min(q.z,q.w));
        }
    }
    float neutral = 1.0 - smoothstep(0.10,0.18,chroma);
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
    float diff = paper - v;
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
