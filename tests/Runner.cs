using System;
using System.Linq;
using System.Windows;

namespace LumaPane.Tests
{
    internal static class Runner
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length == 2 && args[0] == "--terminal-test-child") return TerminalTests.RunChild(args[1]);
                if (args.Length == 1 && args[0] == "--terminal-tests") { TerminalTests.Run(); return 0; }
                if (args.Length == 0) return 2;
                switch (args[0])
                {
                    case "--offline":
                        Check("library and presets", LibraryTests.Run);
                        Check("desktop selection", UiTests.Selection);
                        Check("process identity", TargetTests.Run);
                        Check("overlay geometry", OverlayTests.RunLayout);
                        Check("wallpaper region geometry", OverlayRegionTests.RunLayout);
                        Check("window coverage", WindowCoverageTests.Run);
                        Check("GPU 3D counters", GpuLoadProbeTests.Run);
                        Check("automatic rendering budget", RenderBudgetTests.Run);
                        Check("dock button and drawer geometry", DockTests.Run);
                        Check("image decoding", PictureTests.Run);
                        Check("Antigravity themes", ThemeTests.Run);
                        Check("engine controls", EngineTests.Run);
                        Check("Wallpaper Engine audio ownership and mixer read-back", AudioTests.Run);
                        Check("frame cadence", PlaybackTests.FrameTiming);
                        Check("per-window GPU pacing", BasePacingTests.Run);
                        Check("client frame notification coalescing and teardown", FrameNoticeTests.Run);
                        Check("wallpaper-only direct copy", DirectCopyTests.Run);
                        Check("page backpressure", PageBackpressureTests.Run);
                        Check("isolated native plugin installer", NativePluginsTests.Run);
                        Check("isolated Codex plugin installer", CodexPluginTests.Run);
                        Check("private catalog API", PluginCatalogTests.Run);
                        Check("client colors and independent regions", AppearanceTests.Run);
                        Check("DeepSeek label sync and reset", DeepSeekToneTests.Run);
                        Check("MCP stdio and panel", McpTests.Run);
                        Check("settings and commands", StateTests.Run);
                        Check("WPF resources", LoadShell);
                        // CI and packaging both run the offline path. WARP exercises
                        // the real shaders on generated images without a display.
                        Check("D3D software pipeline", LightPainterTests.Run);
                        break;
                    case "--desktop-tests":
                        Check("desktop composition", OverlayTests.Run);
                        Check("regional wallpaper composition", OverlayRegionTests.Run);
                        break;
                    case "--gpu-tests": Check("GPU source switching and recovery", GpuRuntimeTests.Run); break;
                    case "--base-tests": Check("authorized desktop backgrounds", BaseClientTests.Run); break;
                    case "--ink-raster":
                        Check("D3D software pipeline", LightPainterTests.Run);
                        Check("D3D hardware pipeline", () => LightPainterTests.Run(1));
                        break;
                    case "--ink-tests":
                        Check("ordinary text layer", OverlayInkTests.Run);
                        break;
                    case "--light-tests":
                        Check("ordinary text layer", OverlayInkTests.Run);
                        Check("D3D software pipeline", LightPainterTests.Run);
                        Check("D3D hardware pipeline", () => LightPainterTests.Run(1));
                        Check("light and background calibration", PlaybackTests.Modes);
                        break;
                    case "--engine-tests": Check("real engine", () => PlaybackTests.Run(args.Length > 1 ? args[1] : null)); break;
                    case "--client-tests": Check("application windows", ClientTests.Run); break;
                    case "--ui-tests": Check("picker", UiTests.Run); break;
                    default: return 2;
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static void LoadShell()
        {
            using (var resident = new Shell(new Preferences(), true, true))
            {
                resident.SetCatalog(new Library());
                resident.Command(110);
                resident.Command(145);
                resident.Command(120);
                if (resident.Window != null) throw new Exception("Background worker created the picker.");
            }
            using (var shell = new Shell(new Preferences(), true))
            {
                var w = shell.Window;
                var family = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/"), "./assets/fonts/#Google Sans");
                foreach (var weight in new[] { FontWeights.Normal, FontWeights.SemiBold })
                {
                    var face = new System.Windows.Media.Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
                    System.Windows.Media.GlyphTypeface glyph;
                    if (!face.TryGetGlyphTypeface(out glyph) || glyph.FontUri.Scheme != "pack" || glyph.Weight != weight ||
                        glyph.StyleSimulations != System.Windows.Media.StyleSimulations.None)
                        throw new Exception("Missing embedded Google Sans " + weight.ToString());
                }
                w.Measure(new Size(1200, 790));
                w.Arrange(new Rect(0, 0, 1200, 790));
                if (w.FindName("Apply") == null) throw new Exception("Apply control missing");
                w.Close();
            }
        }

        private static void Check(string name, Action test)
        {
            test();
            Console.WriteLine("PASS " + name);
        }
    }
}
