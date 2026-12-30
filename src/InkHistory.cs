using System;
using System.Drawing;

namespace LumaPane
{
    internal sealed partial class LightPainter
    {
        private static byte[] compiledBlocks;
        private IntPtr blockPixel;

        // Two four-byte summaries per 4x4 tile cost <4 MiB at UHD. These
        // views belong to a single window, even when the painter is shared.
        internal sealed class InkHistory : IDisposable
        {
            private sealed class Plane : IDisposable
            {
                internal IntPtr Sample, Target;
                internal Plane(LightPainter owner, Size size)
                {
                    var desc = new TextureDesc { Width = (uint)size.Width, Height = (uint)size.Height,
                        Mips = 1, ArraySize = 1, Format = Bgra8, Samples = 1, Bind = ShaderInput | 32 };
                    var device = owner.device;
                    IntPtr tex = IntPtr.Zero;
                    try
                    {
                        Check(Method<CreateTexture>(device, 5)(device, ref desc, IntPtr.Zero, out tex), "Ink history");
                        Check(owner.createView(device, tex, IntPtr.Zero, out Sample), "Ink history SRV");
                        Check(Method<CreateView>(device, 9)(device, tex, IntPtr.Zero, out Target), "Ink history RTV");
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

            private Plane latest, spare;
            private Rectangle area;
            private Size size;
            private IntPtr device;

            internal IntPtr Advance(LightPainter owner, IntPtr client, Rectangle crop, int elapsed, ref Uniforms data)
            {
                if (crop != area || owner.device != device) Dispose();
                bool first = latest == null;
                if (first)
                {
                    area = crop;
                    device = owner.device;
                    size = new Size((crop.Width + 3) / 4, (crop.Height + 3) / 4);
                }
                if (spare == null) spare = new Plane(owner, size);
                data.Strength = first ? 0f : 1f;
                data.HalfU = 0.5f / size.Width;
                data.HalfV = 0.5f / size.Height;
                data.Dark = Math.Min(1f, Math.Max(0, elapsed) / 115f);
                owner.DrawPass(first ? IntPtr.Zero : latest.Sample, client, spare.Target, size, ref data,
                    owner.OptionalPixel("InkBlocks", ref compiledBlocks, ref owner.blockPixel));
                var prior = latest;
                latest = spare;
                spare = prior;
                return latest.Sample;
            }

            public void Dispose()
            {
                if (latest != null) latest.Dispose();
                if (spare != null) spare.Dispose();
                latest = spare = null;
                device = IntPtr.Zero;
                area = Rectangle.Empty;
            }
        }

        // 4 x 4 luminance statistics, double-buffered on the rendering device.
        // The alpha channel is a stability timer. A change immediately drops
        // the tint in that neighbourhood and leaves the live client in charge.
        private const string InkShader = Common + @"
Texture2D<float4> blocks : register(t0);
float4 inkSample(float2 uv) {
    return client.SampleLevel(linearClamp,
        clamp(uv, bounds.xy + delta.xy, bounds.xy + bounds.zw - delta.xy), 0);
}
float gray(float3 rgb) { return dot(rgb, float3(0.2126, 0.7152, 0.0722)); }
float4 InkBlocks(Interpolated input) : SV_Target {
    // Each bilinear tap averages four physical pixels. Preserve both halves
    // and a vertical split so a translated row cannot keep the same mean.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 8.0);
    float2 a = delta.xy * 2.0, b = float2(a.x, -a.y);
    float tl = gray(inkSample(uv-a).rgb), tr = gray(inkSample(uv+b).rgb);
    float bl = gray(inkSample(uv-b).rgb), br = gray(inkSample(uv+a).rgb);
    float3 summary = float3(tl+tr, bl+br, tl+bl) * 0.5;
    float stable = 1.0;
    [branch] if (tuning.x > 0.0) {
        float4 old = blocks.Load(int3(input.position.xy, 0));
        float3 change = abs(summary - old.rgb);
        stable = any(change > 0.014) ? 0.0 : saturate(old.a + tuning.w);
    }
    return float4(summary, stable);
}

float neutralAt(float2 uv) {
    float4 s = inkSample(uv);
    float lo = min(s.r, min(s.g, s.b));
    float hi = max(s.r, max(s.g, s.b));
    float neutral = saturate((0.50 - (hi - lo)) * 6.0) * saturate((s.a - 0.8) * 5.0);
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
float4 regionAt(float2 uv) { return blocks.SampleLevel(linearClamp, uv, 0); }
float paperMean(float2 uv) {
    float2 mean = regionAt(uv).rg;
    return (mean.r + mean.g) * 0.5;
}

float4 InkPixel(Interpolated input) : SV_Target {
    // The crop and output are one-to-one. Position in physical pixels avoids
    // dependence on normalized interpolant precision at fractional DPI.
    float2 uv = bounds.xy + input.position.xy * (delta.xy * 2.0);
    float4 s = inkSample(uv);
    float lo = min(s.r, min(s.g, s.b)), hi = max(s.r, max(s.g, s.b));
    float chroma = hi - lo;
    [branch] if (s.a < 0.95 || chroma >= 0.69) return 0.0;
    float c = gray(s.rgb);
    float4 sides = inkCross(uv, delta.xy * 6.0);
    // Reject unbroken fills before testing the surrounding type. Keep wide
    // crossings even if all four near samples land on the same stroke.
    [branch] if (all(abs(sides - c) < 0.055) &&
        abs(neutralAt(uv + delta.xy * 9.0) - c) < 0.055 &&
        abs(neutralAt(uv - delta.xy * 9.0) - c) < 0.055) return 0.0;

    float2 at = (floor(input.position.xy * 0.25) * 2.0 + 1.0) * tuning.yz;
    float2 r = tuning.yz, d = float2(r.x, -r.y);
    float moving = min(min(regionAt(at-r).a, regionAt(at+r).a),
                       min(regionAt(at-d).a, regionAt(at+d).a));
    [branch] if (moving < 0.995) return 0.0;
    [branch] if (min(min(regionAt(at-3.0*r).a, regionAt(at+3.0*r).a),
                     min(regionAt(at-3.0*d).a, regionAt(at+3.0*d).a)) < 0.995) return 0.0;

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
            paper = min(min(q.x,q.y), min(q.z,q.w));
        }
    }
    float neutral = 1.0 - smoothstep(0.065,0.14,chroma);
    [branch] if (chroma > 0.065) {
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
    float alpha = neutral * smoothstep(0.0,0.055,abs(surround-0.5)) *
                  smoothstep(0.51,0.72,paper) * smoothstep(0.055,0.57,paper-v);
    return float4(ink.rgb * alpha, alpha);
}";
    }
}
