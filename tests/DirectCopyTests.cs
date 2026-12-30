using System;
using System.Drawing;

namespace LumaPane.Tests
{
    // Metadata only. No window, device, pixels or user settings are involved.
    internal static class DirectCopyTests
    {
        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Direct wallpaper copy: " + message);
        }

        internal static void Run()
        {
            foreach (int width in new[] { 1280, 1920, 2560, 3840 })
            {
                var source = new Size(width, width * 9 / 16);
                var output = EngineJpeg.OutputSize(source);
                bool same = width == 1280 || width == 3840;
                foreach (bool owner in new[] { true, false })
                foreach (bool mask in new[] { true, false })
                foreach (bool scaling in new[] { true, false })
                    Require(EngineJpeg.CanStageDirect(owner, mask, scaling, source, output) ==
                        (same && owner && !mask && !scaling), "only the encoder's same-size wallpaper may pass");
                Require(EngineJpeg.CanStageDirect(true, false, false, source, source) == same,
                    "an unscaled request cannot override the transport resolution");
                Require(!EngineJpeg.CanStageDirect(true, false, false, new Size(width, source.Height + 1), output) &&
                    !EngineJpeg.CanStageDirect(true, false, false, source, new Size(width - 1, source.Height)),
                    "reject resized frames and mismatched destinations");
            }
            foreach (var bad in new[] { Size.Empty, new Size(3840, 1080), new Size(640, 360), new Size(1280, 0) })
                Require(!EngineJpeg.CanStageDirect(true, false, false, bad, bad), "unsupported size");

            // Validation precedes any native call. Valid rates reach the null handle guard.
            foreach (int rate in new[] { -1, 0, 15, 24, 30, 45, 60, 90, 120 })
            {
                bool valid = rate == 30 || rate == 60;
                try
                {
                    using (WallpaperFrames.ForMask(IntPtr.Zero, IntPtr.Zero, rate))
                        throw new InvalidOperationException("Accepted a null mask handle.");
                }
                catch (ArgumentOutOfRangeException) { Require(!valid, "supported mask rate rejected"); }
                catch (ArgumentException) { Require(valid, "unsupported mask rate accepted"); }
            }
        }
    }
}
