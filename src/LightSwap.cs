using System;
using System.Runtime.InteropServices;

namespace LumaPane
{
    // One visual per overlay. All calls, including Dispose, belong to its render thread.
    internal sealed class LightSwap : IDisposable
    {
        private IntPtr device, factory, composition, target, visual, chain, view;
        private PresentCall present;
        private int outputWidth, outputHeight;
        private bool attached;
        internal IntPtr RenderTargetView { get { return view; } } // borrowed until Resize/Dispose
        internal int Width { get; private set; }
        internal int Height { get; private set; }

        // Both returned interfaces carry a reference owned by the caller.
        internal static IntPtr CreateDevice(out IntPtr context)
        {
            IntPtr result;
            int level;
            Check(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7,
                out result, out level, out context), "D3D11CreateDevice");
            return result;
        }

        internal LightSwap(IntPtr overlayHwnd, IntPtr d3d11Device, int width, int height)
        {
            if (overlayHwnd == IntPtr.Zero) throw new ArgumentException("overlayHwnd");
            if (d3d11Device == IntPtr.Zero) throw new ArgumentException("d3d11Device");
            IntPtr dxgi = IntPtr.Zero, adapter = IntPtr.Zero;
            try
            {
                Marshal.AddRef(d3d11Device);
                device = d3d11Device;
                var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                Check(Marshal.QueryInterface(device, ref iid, out dxgi), "IDXGIDevice");
                Check(Method<NewObject>(dxgi, 7)(dxgi, out adapter), "GetAdapter");
                iid = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
                Check(Method<Parent>(adapter, 6)(adapter, ref iid, out factory), "IDXGIFactory2");
                iid = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3");
                Check(DCompositionCreateDevice(dxgi, ref iid, out composition), "DCompositionCreateDevice");
                Check(Method<HwndTarget>(composition, 6)(composition, overlayHwnd, 1, out target), "CreateTargetForHwnd");
                Check(Method<NewObject>(composition, 7)(composition, out visual), "CreateVisual");
                Check(Method<SetObject>(target, 3)(target, visual), "SetRoot");
                attached = true;
                Resize(width, height);
            }
            catch { Dispose(); throw; }
            finally { Release(ref adapter); Release(ref dxgi); }
        }

        // Use a fresh swap chain so an old back buffer still bound to the context
        // cannot cause DXGI_ERROR_INVALID_CALL. Rebind the new view before drawing.
        internal void Resize(int width, int height)
        {
            if (device == IntPtr.Zero) throw new ObjectDisposedException("LightSwap");
            if (width < 1 || width > 16384) throw new ArgumentOutOfRangeException("width");
            if (height < 1 || height > 16384) throw new ArgumentOutOfRangeException("height");
            if (width == Width && height == Height) return;
            var desc = new Description {
                Width = width, Height = height, Format = 87, SampleCount = 1, Usage = 0x20,
                BufferCount = 2, Scaling = 0, SwapEffect = 3, AlphaMode = 1
            }; // BGRA8_UNORM, stretch, flip sequential, premultiplied alpha
            IntPtr swap = IntPtr.Zero, texture = IntPtr.Zero, rtv = IntPtr.Zero;
            try
            {
                Check(Method<CreateChain>(factory, 24)(factory, device, ref desc, IntPtr.Zero, out swap),
                    "CreateSwapChainForComposition");
                var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                Check(Method<GetBuffer>(swap, 9)(swap, 0, ref iid, out texture), "GetBuffer");
                Check(Method<CreateView>(device, 9)(device, texture, IntPtr.Zero, out rtv), "CreateRenderTargetView");
                var next = Method<PresentCall>(swap, 8);
                Check(Method<SetObject>(visual, 15)(visual, swap), "SetContent");
                Check(Method<Commit>(composition, 3)(composition), "Commit");
                Release(ref view);
                Release(ref chain);
                chain = swap; swap = IntPtr.Zero;
                view = rtv; rtv = IntPtr.Zero;
                present = next;
                Width = outputWidth = width; Height = outputHeight = height;
            }
            finally { Release(ref rtv); Release(ref texture); Release(ref swap); }
        }

        // Stretch the current buffers to the physical client size on the next Present.
        // Call after Resize, and whenever only the destination size changes.
        internal void ScaleTo(int width, int height)
        {
            if (chain == IntPtr.Zero) throw new ObjectDisposedException("LightSwap");
            if (width < 1) throw new ArgumentOutOfRangeException("width");
            if (height < 1) throw new ArgumentOutOfRangeException("height");
            if (width == outputWidth && height == outputHeight) return;
            IntPtr swap2 = IntPtr.Zero;
            try
            {
                var iid = new Guid("a8be2ac4-199f-4946-b331-79599fb98de7");
                Check(Marshal.QueryInterface(chain, ref iid, out swap2), "IDXGISwapChain2");
                var matrix = new Matrix { M11 = (float)width / Width, M22 = (float)height / Height };
                Check(Method<SetMatrix>(swap2, 34)(swap2, ref matrix), "SetMatrixTransform");
                outputWidth = width; outputHeight = height;
            }
            finally { Release(ref swap2); }
        }

        internal void Present()
        {
            if (chain == IntPtr.Zero) throw new ObjectDisposedException("LightSwap");
            Check(present(chain, 0, 0), "Present");
        }

        public void Dispose()
        {
            if (attached)
            {
                attached = false;
                Method<SetObject>(target, 3)(target, IntPtr.Zero);
                Method<Commit>(composition, 3)(composition);
            }
            present = null;
            Release(ref view);
            Release(ref visual);
            Release(ref target);
            Release(ref chain);
            Release(ref composition);
            Release(ref factory);
            Release(ref device);
        }

        private static void Release(ref IntPtr p)
        {
            if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; }
        }
        private static void Check(int hr, string call)
        {
            if (hr < 0) throw new COMException(call + " (0x" + hr.ToString("X8") + ")", hr);
        }
        private static T Method<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Description
        {
            internal int Width, Height, Format, Stereo, SampleCount, SampleQuality;
            internal int Usage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Matrix { internal float M11, M12, M21, M22, M31, M32; }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("d3d11.dll", ExactSpelling = true)]
        private static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, int flags, IntPtr levels,
            int count, int sdk, out IntPtr device, out int selected, out IntPtr context);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dcomp.dll", ExactSpelling = true)]
        private static extern int DCompositionCreateDevice(IntPtr dxgiDevice, ref Guid iid, out IntPtr composition);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewObject(IntPtr self, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Parent(IntPtr self, ref Guid iid, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int HwndTarget(IntPtr self, IntPtr hwnd, int topmost, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetObject(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Commit(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateChain(IntPtr self, IntPtr device, ref Description desc, IntPtr output, out IntPtr swap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetBuffer(IntPtr self, int index, ref Guid iid, out IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateView(IntPtr self, IntPtr texture, IntPtr desc, out IntPtr view);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetMatrix(IntPtr self, ref Matrix matrix);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PresentCall(IntPtr self, int syncInterval, int flags);
    }
}
