using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LumaPane
{
    // Full drawable client rectangle in the WGC frame, before wallpaper fit.
    // The default value disables regions. Keep a value snapshot so that edits
    // to the same profile can invalidate a cached still frame.
    internal struct BaseRegionLayout
    {
        internal readonly Rectangle Client;
        internal readonly int Panel, Side, Top, Bottom, SidePercent, TopPercent, BottomPercent;
        internal bool Enabled { get { return Client.Width > 0 && Client.Height > 0; } }

        internal BaseRegionLayout(Rectangle client, int panel, int side, int top, int bottom,
                                  int sidePercent, int topPercent, int bottomPercent)
        {
            Client = client;
            Panel = Math.Max(0, Math.Min(100, panel));
            Side = Math.Max(0, Math.Min(100, side));
            Top = Math.Max(0, Math.Min(100, top));
            Bottom = Math.Max(0, Math.Min(100, bottom));
            SidePercent = Math.Max(0, Math.Min(70, sidePercent));
            TopPercent = Math.Max(0, Math.Min(25, topPercent));
            BottomPercent = Math.Max(0, Math.Min(45, bottomPercent));
        }

        internal bool Matches(BaseRegionLayout other)
        {
            return Client == other.Client && Panel == other.Panel && Side == other.Side &&
                Top == other.Top && Bottom == other.Bottom && SidePercent == other.SidePercent &&
                TopPercent == other.TopPercent && BottomPercent == other.BottomPercent;
        }
    }

    /// <summary>
    /// A single GPU pass from a Wallpaper Engine frame to a transparent BGRA
    /// surface. Use a dedicated immediate context, serialized with the swap
    /// chain. Inputs are borrowed for Paint only. There is no CPU readback.
    /// </summary>
    internal sealed class LightPainter : IDisposable
    {
        private const uint Bgra8 = 87, ShaderInput = 8;
        private static readonly object compileGate = new object();
        private static byte[][] compiled;
        private static byte[] compiledRegions;
        private readonly object gate = new object();
        private IntPtr device, context, vertex, pixel, basePixel, regionPixel, sampler, constants;
        private IntPtr scratch, scratchView;
        private uint scratchWidth, scratchHeight;
        private readonly SetShader setVs, setPs, setGs;
        private readonly SetGroup setImages, setSamplers, setConstants;
        private readonly SetTargets setTargets;
        private readonly SetViewports setViewports;
        private readonly SetTopology setTopology;
        private readonly SetObject setLayout, setRasterizer;
        private readonly SetBlend setBlend;
        private readonly UpdateBuffer update;
        private readonly CopyRegion copy;
        private readonly DrawVertices draw;
        private readonly CreateView createView;

        // SV_VertexID generates one oversized triangle without a vertex buffer.
        // The destination stores premultiplied RGB. The neutral common channel
        // becomes transparency, leaving dark foreground text less washed out.
        private const string Shader = @"
Texture2D<float4> frame : register(t0);
Texture2D<float4> client : register(t1);
SamplerState linearClamp : register(s0);
cbuffer Config : register(b0) {
    float4 crop;   // normalized origin and size in the underlying texture
    float4 tuning; // intensity, half a wallpaper texel on each axis, dark UI flag
    float4 bounds; // client crop origin and size, normalized
    float4 delta;  // half a client texel, then blur offset in wallpaper UV
    float4 edges;  // side end, top end and bottom start in output pixels
    float4 mixByArea; // wallpaper strength for main, side, top and bottom
};
struct Interpolated { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Interpolated Vertex(uint id : SV_VertexID) {
    Interpolated output;
    float2 corner = float2((id << 1) & 2, id & 2);
    output.position = float4(corner * float2(2, -2) + float2(-1, 1), 0, 1);
    output.uv = corner;
    return output;
}
float4 Pixel(Interpolated input) : SV_Target {
    float2 uv = clamp(crop.xy + input.uv * crop.zw,
                      crop.xy + tuning.yz, crop.xy + crop.zw - tuning.yz);
    float3 c = frame.Sample(linearClamp, uv).rgb;
    float luma = dot(c, float3(0.2126, 0.7152, 0.0722));
    float3 s = saturate((c - luma) * 1.82 + luma);
    s = s * (0.67 + 0.33 * s);
    float m = min(s.r, min(s.g, s.b));
    float3 rgb = s - m;
    float k = 1.0 - 0.21 * smoothstep(0.32, 0.94, dot(rgb, float3(0.2126, 0.7152, 0.0722)));
    return float4(tuning.x * k * rgb, tuning.x * k * (1.0 - m));
}

float3 wallpaperAt(float2 uv) {
    // Clamp every tap independently to the first/last pixel centre of the crop.
    uv = clamp(uv, crop.xy + tuning.yz, crop.xy + crop.zw - tuning.yz);
    return frame.SampleLevel(linearClamp, uv, 0).rgb;
}

float4 composeBase(Interpolated input, float amount) {
    // Read the client once. No neighbouring glyph, selection or button can
    // change the opacity of this pixel. Preserve coloured UI and solid ink.
    float2 uv = clamp(bounds.xy + input.uv * bounds.zw,
                      bounds.xy + delta.xy, bounds.xy + bounds.zw - delta.xy);
    float3 ui = client.SampleLevel(linearClamp, uv, 0).rgb;
    float c = saturate(dot(ui, float3(0.2126, 0.7152, 0.0722)));
    float v = lerp(c, 1.0 - c, tuning.w);
    float b = saturate((v - 0.16) / 0.84);
    float chroma = max(ui.r, max(ui.g, ui.b)) - min(ui.r, min(ui.g, ui.b));
    float h = amount * (1.0 - smoothstep(0.068, 0.13, chroma)) * b / max(v, 0.0001);
    [branch] if (h <= 0.0) return 0.0;

    float2 src = crop.xy + input.uv * crop.zw;
    float3 wall = wallpaperAt(src);
    [branch] if (delta.z > 0.0) {
        // One centre and four bilinear taps across the requested diameter
        // in physical destination pixels. Only the wallpaper is softened.
        float2 a = delta.zw;
        float2 d = float2(a.x, -a.y);
        wall = wall * 0.375 + 0.15625 * (wallpaperAt(src + a) + wallpaperAt(src - a)
                                      + wallpaperAt(src + d) + wallpaperAt(src - d));
    }

    // Leave the neutral component to DWM's live window. With a neutral client,
    // the composed result is c + b*(wall-1) in light mode or c + b*wall in
    // dark mode at full strength. Only the residual hue depends on captured c.
    float lo = min(wall.r, min(wall.g, wall.b));
    float hi = max(wall.r, max(wall.g, wall.b));
    float4 light = float4(c * (wall - lo), 1.0 - lo);
    float4 dark = float4(wall + c * (hi - wall), hi);
    return h * lerp(light, dark, tuning.w);
}

float4 BasePixel(Interpolated input) : SV_Target {
    return composeBase(input, tuning.x);
}

float4 RegionPixel(Interpolated input) : SV_Target {
    // Two physical pixels of transition. Apply the sidebar last so it owns
    // both left corners, including the top and bottom strips.
    float3 blend = smoothstep(edges.xyz - 1.0, edges.xyz + 1.0, input.position.xyy);
    float body = lerp(mixByArea.x, mixByArea.w, blend.z);
    body = lerp(mixByArea.z, body, blend.y);
    float amount = tuning.x * lerp(mixByArea.y, body, blend.x);
    [branch] if (amount <= 0.0) return 0.0;
    return composeBase(input, amount);
}";

        internal LightPainter(IntPtr d3d11Device, IntPtr immediateContext)
        {
            if (d3d11Device == IntPtr.Zero || immediateContext == IntPtr.Zero)
                throw new ArgumentException("Missing D3D11 device or context.");
            try
            {
                Marshal.AddRef(d3d11Device);
                device = d3d11Device;
                Marshal.AddRef(immediateContext);
                context = immediateContext;
                // ID3D11DeviceContext inherits IUnknown and ID3D11DeviceChild.
                setImages = Method<SetGroup>(context, 8);
                setPs = Method<SetShader>(context, 9);
                setSamplers = Method<SetGroup>(context, 10);
                setVs = Method<SetShader>(context, 11);
                draw = Method<DrawVertices>(context, 13);
                setConstants = Method<SetGroup>(context, 16);
                setLayout = Method<SetObject>(context, 17);
                setGs = Method<SetShader>(context, 23);
                setTopology = Method<SetTopology>(context, 24);
                setTargets = Method<SetTargets>(context, 33);
                setBlend = Method<SetBlend>(context, 35);
                setRasterizer = Method<SetObject>(context, 43);
                setViewports = Method<SetViewports>(context, 44);
                copy = Method<CopyRegion>(context, 46);
                update = Method<UpdateBuffer>(context, 48);
                createView = Method<CreateView>(device, 7);
                CreateShaders();
                var buffer = new BufferDesc { Bytes = (uint)Marshal.SizeOf(typeof(Uniforms)), Bind = 4 };
                Check(Method<CreateBuffer>(device, 3)(device, ref buffer, IntPtr.Zero, out constants), "CreateBuffer");
                var state = new SamplerDesc {
                    Filter = 0x15, AddressU = 3, AddressV = 3, AddressW = 3,
                    MaxAnisotropy = 1, Comparison = 1, MaxLod = Single.MaxValue
                };
                Check(Method<CreateSampler>(device, 23)(device, ref state, out sampler), "CreateSamplerState");
            }
            catch { Dispose(); throw; }
        }

        /// <summary>Upload a still cover once. The caller owns the returned
        /// ID3D11Texture2D reference and must release it with Marshal.Release.
        /// The bitmap may be disposed as soon as this method returns.</summary>
        internal IntPtr Upload(Bitmap bitmap)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");
            lock (gate)
            {
                if (device == IntPtr.Zero) throw new ObjectDisposedException("LightPainter");
                int w = bitmap.Width, h = bitmap.Height;
                if (w <= 0 || h <= 0 || w > 16384 || h > 16384) throw new ArgumentOutOfRangeException("bitmap");
                var desc = new TextureDesc { Width = (uint)w, Height = (uint)h, Mips = 1, ArraySize = 1,
                    Format = Bgra8, Samples = 1, Usage = 1, Bind = ShaderInput }; // IMMUTABLE
                IntPtr result = IntPtr.Zero;
                try
                {
                    var pinned = new GCHandle();
                    var bits = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly,
                        PixelFormat.Format32bppPArgb);
                    try
                    {
                        if (bits.Scan0 == IntPtr.Zero || Math.Abs((long)bits.Stride) < w * 4)
                            throw new ArgumentException("Invalid bitmap stride.");
                        var init = new Subresource { Bytes = bits.Scan0, Pitch = (uint)Math.Abs(bits.Stride) };
                        if (bits.Stride < 0)
                        {
                            // D3D pitches are unsigned. Normalize bottom-up DIBs
                            // only; a normal StillWindow bitmap needs no repacking.
                            byte[] rows = new byte[checked(w * h * 4)];
                            for (int y = 0; y < h; y++)
                                Marshal.Copy(IntPtr.Add(bits.Scan0, checked(y * bits.Stride)), rows, y * w * 4, w * 4);
                            pinned = GCHandle.Alloc(rows, GCHandleType.Pinned);
                            init.Bytes = pinned.AddrOfPinnedObject();
                            init.Pitch = (uint)w * 4;
                        }
                        Check(Method<UploadTexture>(device, 5)(device, ref desc, ref init, out result),
                            "CreateTexture2D (static cover)");
                    }
                    finally
                    {
                        if (pinned.IsAllocated) pinned.Free();
                        bitmap.UnlockBits(bits);
                    }
                    return result;
                }
                catch { Release(ref result); throw; }
            }
        }

        internal void Paint(IntPtr sourceTexture2D, IntPtr targetRenderView, Rectangle crop,
                            Size srcSize, Size dstSize, float strength)
        {
            Render(sourceTexture2D, targetRenderView, crop, srcSize, dstSize, strength,
                IntPtr.Zero, Rectangle.Empty, Size.Empty, false, 0, default(BaseRegionLayout));
        }

        /// <summary>Both inputs are borrowed ID3D11Texture2D pointers. The client
        /// must support SRV binding. An empty crop selects all content. Use
        /// amount 1 when the overlay window already applies panel opacity.
        /// Softness is the wallpaper filter diameter in output pixels.</summary>
        internal void PaintBase(IntPtr wallpaper, IntPtr clientMask, IntPtr targetRenderView,
                                Rectangle wallpaperCrop, Size wallpaperSize, Rectangle clientCrop,
                                Size clientSize, Size outputSize, float amount, bool dark, int softness = 3,
                                BaseRegionLayout regions = default(BaseRegionLayout))
        {
            if (clientMask == IntPtr.Zero) throw new ArgumentException("Missing client mask.");
            if (clientCrop == Rectangle.Empty) clientCrop = new Rectangle(Point.Empty, clientSize);
            if (clientSize.Width <= 0 || clientSize.Height <= 0 || clientCrop.X < 0 || clientCrop.Y < 0 ||
                clientCrop.Width < 1 || clientCrop.Height < 1 || clientCrop.Width > clientSize.Width - clientCrop.X ||
                clientCrop.Height > clientSize.Height - clientCrop.Y)
                throw new ArgumentOutOfRangeException("clientCrop");
            if (regions.Enabled && (!new Rectangle(Point.Empty, clientSize).Contains(regions.Client) ||
                !regions.Client.Contains(clientCrop)))
                throw new ArgumentOutOfRangeException("regions");
            Render(wallpaper, targetRenderView, wallpaperCrop, wallpaperSize, outputSize, amount,
                clientMask, clientCrop, clientSize, dark, softness, regions);
        }

        private void Render(IntPtr sourceTexture2D, IntPtr targetRenderView, Rectangle crop,
                            Size srcSize, Size dstSize, float strength, IntPtr clientMask,
                            Rectangle clientCrop, Size clientSize, bool dark, int softness, BaseRegionLayout regions)
        {
            if (sourceTexture2D == IntPtr.Zero || targetRenderView == IntPtr.Zero)
                throw new ArgumentException("Missing source texture or target view.");
            if (srcSize.Width <= 0 || srcSize.Height <= 0 || dstSize.Width <= 0 || dstSize.Height <= 0 ||
                dstSize.Width > 16384 || dstSize.Height > 16384) throw new ArgumentOutOfRangeException("dstSize");
            if (crop == Rectangle.Empty) crop = new Rectangle(Point.Empty, srcSize);
            if (crop.X < 0 || crop.Y < 0 || crop.Width < 1 || crop.Height < 1 ||
                crop.Width > srcSize.Width - crop.X || crop.Height > srcSize.Height - crop.Y)
                throw new ArgumentOutOfRangeException("crop");
            if (Single.IsNaN(strength) || Single.IsInfinity(strength)) throw new ArgumentOutOfRangeException("strength");

            lock (gate)
            {
                if (context == IntPtr.Zero) throw new ObjectDisposedException("LightPainter");
                TextureDesc desc;
                Method<DescribeTexture>(sourceTexture2D, 10)(sourceTexture2D, out desc);
                if (desc.Samples != 1 || (desc.Format != Bgra8 && desc.Format != 90 && desc.Format != 91) ||
                    srcSize.Width > desc.Width || srcSize.Height > desc.Height)
                    throw new ArgumentException("Expected a single-sample BGRA8 surface containing the source rectangle.");

                IntPtr temporary = IntPtr.Zero, clientView = IntPtr.Zero;
                try
                {
                    // WGC textures may lack D3D11_BIND_SHADER_RESOURCE. Reuse a
                    // shader-readable texture in that case, copying on the GPU.
                    if ((desc.Bind & ShaderInput) != 0 && desc.Format == Bgra8 && desc.ArraySize == 1 && desc.Mips == 1)
                    {
                        int hr = createView(device, sourceTexture2D, IntPtr.Zero, out temporary);
                        if (hr < 0) Release(ref temporary);
                    }
                    IntPtr image = temporary;
                    if (image == IntPtr.Zero)
                    {
                        EnsureScratch(desc.Width, desc.Height);
                        copy(context, scratch, 0, 0, 0, 0, sourceTexture2D, 0, IntPtr.Zero);
                        image = scratchView;
                    }
                    float du = 1f / desc.Width, dv = 1f / desc.Height;
                    var data = new Uniforms {
                        Left = crop.X * du, Top = crop.Y * dv, Width = crop.Width * du, Height = crop.Height * dv,
                        Strength = Math.Max(0f, Math.Min(1f, strength)), HalfU = du * .5f, HalfV = dv * .5f
                    };
                    if (clientMask != IntPtr.Zero)
                    {
                        TextureDesc mask;
                        Method<DescribeTexture>(clientMask, 10)(clientMask, out mask);
                        if (mask.Samples != 1 || mask.Format != Bgra8 || mask.ArraySize != 1 ||
                            (mask.Bind & ShaderInput) == 0 || clientSize.Width > mask.Width || clientSize.Height > mask.Height)
                            throw new ArgumentException("Expected a shader-readable BGRA8 client texture.");
                        Check(createView(device, clientMask, IntPtr.Zero, out clientView), "CreateShaderResourceView (client)");
                        float u = 1f / mask.Width, v = 1f / mask.Height;
                        data.Dark = dark ? 1f : 0f;
                        data.ClientX = clientCrop.X * u;
                        data.ClientY = clientCrop.Y * v;
                        data.ClientW = clientCrop.Width * u;
                        data.ClientH = clientCrop.Height * v;
                        data.ClientHalfU = u * .5f;
                        data.ClientHalfV = v * .5f;
                        float radius = Math.Max(0, softness) * .5f;
                        data.StepU = radius * data.Width / dstSize.Width;
                        data.StepV = radius * data.Height / dstSize.Height;
                        if (regions.Enabled) SetRegions(ref data, regions, clientCrop, dstSize);
                    }
                    update(context, constants, 0, IntPtr.Zero, ref data, 0, 0);
                    var viewport = new Viewport { Width = dstSize.Width, Height = dstSize.Height, MaxDepth = 1f };
                    setViewports(context, 1, ref viewport);
                    setRasterizer(context, IntPtr.Zero);
                    setLayout(context, IntPtr.Zero);
                    setTopology(context, 4); // TRIANGLELIST
                    setBlend(context, IntPtr.Zero, IntPtr.Zero, UInt32.MaxValue);
                    setGs(context, IntPtr.Zero, IntPtr.Zero, 0);
                    setVs(context, vertex, IntPtr.Zero, 0);
                    IntPtr shader = clientView == IntPtr.Zero ? pixel : basePixel;
                    if (regions.Enabled) shader = RegionShader();
                    setPs(context, shader, IntPtr.Zero, 0);
                    setTargets(context, 1, ref targetRenderView, IntPtr.Zero);
                    setConstants(context, 0, 1, ref constants);
                    setSamplers(context, 0, 1, ref sampler);
                    setImages(context, 0, 1, ref image);
                    if (clientView != IntPtr.Zero) setImages(context, 1, 1, ref clientView);
                    draw(context, 3, 0);
                }
                finally
                {
                    // Leave no reference to the capture frame or swap-chain
                    // buffer on the context. ResizeBuffers can run immediately.
                    IntPtr empty = IntPtr.Zero;
                    setImages(context, 0, 1, ref empty);
                    if (clientView != IntPtr.Zero) setImages(context, 1, 1, ref empty);
                    setTargets(context, 0, ref empty, IntPtr.Zero);
                    setSamplers(context, 0, 1, ref empty);
                    setConstants(context, 0, 1, ref empty);
                    setPs(context, IntPtr.Zero, IntPtr.Zero, 0);
                    setVs(context, IntPtr.Zero, IntPtr.Zero, 0);
                    Release(ref clientView);
                    Release(ref temporary);
                }
            }
        }

        private static void SetRegions(ref Uniforms data, BaseRegionLayout regions, Rectangle visible, Size output)
        {
            // Convert full-client percentages to output coordinates once per
            // draw. A contain crop changes the origin, never the percentages.
            Rectangle area = regions.Client;
            float sx = (float)output.Width / visible.Width, sy = (float)output.Height / visible.Height;
            // Move disabled edges outside the filter radius, including when a
            // one-pixel viewport starts at the very first row or column.
            data.SideEnd = regions.SidePercent == 0 ? -2f :
                (area.Left - visible.Left + area.Width * regions.SidePercent / 100f) * sx;
            data.TopEnd = regions.TopPercent == 0 ? -2f :
                (area.Top - visible.Top + area.Height * regions.TopPercent / 100f) * sy;
            data.BottomStart = regions.BottomPercent == 0 ? output.Height + 2f :
                (area.Bottom - visible.Top - area.Height * regions.BottomPercent / 100f) * sy;
            data.MainAmount = (100 - regions.Panel) / 100f;
            data.SideAmount = (100 - regions.Side) / 100f;
            data.TopAmount = (100 - regions.Top) / 100f;
            data.BottomAmount = (100 - regions.Bottom) / 100f;
        }

        private void EnsureScratch(uint width, uint height)
        {
            if (scratchView != IntPtr.Zero && width == scratchWidth && height == scratchHeight) return;
            Release(ref scratchView);
            Release(ref scratch);
            var desc = new TextureDesc { Width = width, Height = height, Mips = 1, ArraySize = 1,
                Format = Bgra8, Samples = 1, Bind = ShaderInput };
            Check(Method<CreateTexture>(device, 5)(device, ref desc, IntPtr.Zero, out scratch), "CreateTexture2D");
            Check(createView(device, scratch, IntPtr.Zero, out scratchView), "CreateShaderResourceView");
            scratchWidth = width;
            scratchHeight = height;
        }

        private void CreateShaders()
        {
            // Reuse only compiled program bytes between devices. No textures,
            // pixel data or native shader objects survive a painter's lifetime.
            byte[][] code;
            lock (compileGate)
            {
                if (compiled == null) compiled = CompilePrograms(false);
                code = compiled;
            }
            var vs = Method<CreateShader>(device, 12);
            var ps = Method<CreateShader>(device, 15);
            Check(vs(device, code[0], (UIntPtr)code[0].Length, IntPtr.Zero, out vertex), "Vertex");
            Check(ps(device, code[1], (UIntPtr)code[1].Length, IntPtr.Zero, out pixel), "Pixel");
            Check(ps(device, code[2], (UIntPtr)code[2].Length, IntPtr.Zero, out basePixel), "BasePixel");
        }

        private IntPtr RegionShader()
        {
            // Keep shader compilation and the additional per-pixel work off
            // the default, single-opacity path.
            if (regionPixel != IntPtr.Zero) return regionPixel;
            lock (compileGate)
            {
                if (compiledRegions == null) compiledRegions = CompilePrograms(true)[0];
            }
            Check(Method<CreateShader>(device, 15)(device, compiledRegions, (UIntPtr)compiledRegions.Length,
                IntPtr.Zero, out regionPixel), "RegionPixel");
            return regionPixel;
        }

        private static byte[][] CompilePrograms(bool regionsOnly)
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "d3dcompiler_47.dll");
            IntPtr dll = LoadLibraryEx(path, IntPtr.Zero, 0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
            if (dll == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var address = GetProcAddress(dll, "D3DCompile");
                if (address == IntPtr.Zero) throw new EntryPointNotFoundException("D3DCompile");
                var compile = (Compile)Marshal.GetDelegateForFunctionPointer(address, typeof(Compile));
                if (regionsOnly) return new[] { CompileShader(compile, "RegionPixel", "ps_4_0") };
                return new[] {
                    CompileShader(compile, "Vertex", "vs_4_0"),
                    CompileShader(compile, "Pixel", "ps_4_0"),
                    CompileShader(compile, "BasePixel", "ps_4_0")
                };
            }
            finally { FreeLibrary(dll); }
        }

        private static byte[] CompileShader(Compile compile, string entry, string profile)
        {
            IntPtr code = IntPtr.Zero, errors = IntPtr.Zero;
            try
            {
                byte[] text = Encoding.ASCII.GetBytes(Shader);
                int hr = compile(text, (UIntPtr)text.Length, null, IntPtr.Zero, IntPtr.Zero, entry, profile,
                    0x8000, 0, out code, out errors); // D3DCOMPILE_OPTIMIZATION_LEVEL3
                if (hr < 0 && errors != IntPtr.Zero)
                    throw new InvalidOperationException("D3DCompile: " +
                        Marshal.PtrToStringAnsi(Method<BlobPointer>(errors, 3)(errors)));
                Check(hr, "D3DCompile");
                int length = checked((int)Method<BlobSize>(code, 4)(code).ToUInt64());
                var bytes = new byte[length];
                Marshal.Copy(Method<BlobPointer>(code, 3)(code), bytes, 0, length);
                return bytes;
            }
            finally { Release(ref errors); Release(ref code); }
        }

        public void Dispose()
        {
            lock (gate)
            {
                Release(ref scratchView);
                Release(ref scratch);
                Release(ref constants);
                Release(ref sampler);
                Release(ref regionPixel);
                Release(ref basePixel);
                Release(ref pixel);
                Release(ref vertex);
                Release(ref context);
                Release(ref device);
            }
        }

        private static void Check(int hr, string where)
        {
            if (hr < 0) throw new InvalidOperationException(where + " failed (0x" + hr.ToString("X8") + ").");
        }

        private static void Release(ref IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            IntPtr old = handle;
            handle = IntPtr.Zero;
            Marshal.Release(old);
        }

        private static T Method<T>(IntPtr ptr, int slot) where T : class
        {
            var address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        [StructLayout(LayoutKind.Sequential)] private struct TextureDesc
        {
            internal uint Width, Height, Mips, ArraySize, Format, Samples, Quality, Usage, Bind, Cpu, Misc;
        }
        [StructLayout(LayoutKind.Sequential)] private struct BufferDesc
        {
            internal uint Bytes, Usage, Bind, Cpu, Misc, Stride;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Subresource
        {
            internal IntPtr Bytes;
            internal uint Pitch, SlicePitch;
        }
        [StructLayout(LayoutKind.Sequential)] private struct SamplerDesc
        {
            internal uint Filter, AddressU, AddressV, AddressW;
            internal float MipBias;
            internal uint MaxAnisotropy, Comparison;
            internal float R, G, B, A, MinLod, MaxLod;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Uniforms
        {
            internal float Left, Top, Width, Height, Strength, HalfU, HalfV, Dark;
            internal float ClientX, ClientY, ClientW, ClientH, ClientHalfU, ClientHalfV, StepU, StepV;
            internal float SideEnd, TopEnd, BottomStart, Reserved;
            internal float MainAmount, SideAmount, TopAmount, BottomAmount;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Viewport
        {
            internal float Left, Top, Width, Height, MinDepth, MaxDepth;
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateBuffer(IntPtr d, ref BufferDesc desc, IntPtr init, out IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTexture(IntPtr d, ref TextureDesc desc, IntPtr init, out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int UploadTexture(IntPtr d, ref TextureDesc desc, ref Subresource init, out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateView(IntPtr d, IntPtr tex, IntPtr desc, out IntPtr view);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateShader(IntPtr d, [In] byte[] bytes, UIntPtr count, IntPtr linkage, out IntPtr shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateSampler(IntPtr d, ref SamplerDesc desc, out IntPtr sampler);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate IntPtr BlobPointer(IntPtr blob);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate UIntPtr BlobSize(IntPtr blob);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DescribeTexture(IntPtr tex, out TextureDesc desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetGroup(IntPtr c, uint start, uint count, ref IntPtr resource);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetShader(IntPtr c, IntPtr shader, IntPtr instances, uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetTargets(IntPtr c, uint count, ref IntPtr views, IntPtr depth);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetTopology(IntPtr c, uint topology);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetObject(IntPtr c, IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetBlend(IntPtr c, IntPtr blend, IntPtr factor, uint mask);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetViewports(IntPtr c, uint count, ref Viewport viewport);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void UpdateBuffer(IntPtr c, IntPtr dst, uint sub, IntPtr box, ref Uniforms data, uint row, uint depth);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void CopyRegion(IntPtr c, IntPtr dst, uint sub, uint x, uint y, uint z, IntPtr src, uint sourceSub, IntPtr box);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawVertices(IntPtr c, uint count, uint first);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private delegate int Compile(byte[] source, UIntPtr length, string name, IntPtr macros, IntPtr include,
            string entry, string profile, uint flags1, uint flags2, out IntPtr code, out IntPtr errors);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr library, string symbol);
        [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr library);
    }
}
