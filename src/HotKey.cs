using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumaPane
{
    /// <summary>
    /// Registers the optional global emergency hide/restore shortcut (Ctrl+Alt+Shift+L).
    /// The caller reports a registration failure if the shortcut is taken.
    /// </summary>
    internal sealed class HotKey : NativeWindow, IDisposable
    {
        private const int HotKeyId = 0x4C50;
        private const int WmHotKey = 0x0312;
        private const uint ModAltControlShiftNoRepeat = 0x0001 | 0x0002 | 0x0004 | 0x4000;
        private const uint VkL = 0x4C;
        private bool registered, disposed;

        internal bool Active { get { return registered; } }
        internal event Action Pressed;

        internal HotKey()
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
        }

        internal bool SetEnabled(bool enabled)
        {
            if (disposed) return false;
            if (!enabled)
            {
                if (registered)
                {
                    UnregisterHotKey(Handle, HotKeyId);
                    registered = false;
                }
                return true;
            }
            if (registered) return true;
            registered = RegisterHotKey(Handle, HotKeyId, ModAltControlShiftNoRepeat, VkL);
            return registered;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotKey && m.WParam.ToInt32() == HotKeyId)
            {
                var handler = Pressed;
                if (handler != null) handler();
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (registered)
            {
                UnregisterHotKey(Handle, HotKeyId);
                registered = false;
            }
            DestroyHandle();
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    }
}
