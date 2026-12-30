using System;
using System.Drawing;
using VisibleArea = LumaPane.WindowCoverage.VisibleArea;

namespace LumaPane.Tests
{
    // Offline geometry and synthetic identities. No screen sampling or application windows.
    internal static class WindowCoverageTests
    {
        private static void Check(bool ok, string condition)
        {
            if (!ok) throw new InvalidOperationException("Window coverage: " + condition);
        }

        internal static void Run()
        {
            var target = new Rectangle(0, 0, 400, 300);
            var screen = new[] { target };
            Check(!WindowCoverage.FullyCovered(IntPtr.Zero) && !WindowCoverage.FullyCovered(IntPtr.Zero, target),
                "unknown windows stay active");
            Check(!new VisibleArea(target, new Rectangle[0]).Covered &&
                !new VisibleArea(new Rectangle(-50, 0, 50, 50), screen).Covered &&
                !new VisibleArea(new Rectangle(Int32.MaxValue, 0, 2, 2), screen).Known &&
                !new VisibleArea(target, new[] { target, Rectangle.Empty }).Known,
                "off-screen, invalid and unknown monitor layouts fail open");
            var area = new VisibleArea(target, screen);
            Check(!area.Covered && !area.Subtract(new Rectangle(400, 0, 20, 20)), "touching boundary");
            area.Subtract(new Rectangle(-100, -20, 300, 400));
            area.Subtract(new Rectangle(201, 0, 200, 300));
            Check(!area.Covered, "one uncovered column remains visible");
            area.Subtract(new Rectangle(199, 0, 3, 300));
            Check(area.Covered, "union with overlapping blockers");

            var monitors = new[] { new Rectangle(-1920, -120, 1920, 1080), new Rectangle(50, 0, 2560, 1440) };
            area = new VisibleArea(new Rectangle(-600, -100, 1200, 500), monitors);
            area.Subtract(new Rectangle(-600, -100, 600, 500));
            Check(!area.Covered, "another monitor still showing the client");
            area.Subtract(new Rectangle(50, 0, 550, 400));
            Check(area.Covered, "negative coordinates, offset monitors and non-display gaps");

            area = new VisibleArea(target, screen);
            area.Subtract(target, 8);
            Check(!area.Covered, "rounded corners leave pixels visible");
            area.Subtract(Rectangle.Inflate(target, 8, 8), 8);
            Check(area.Covered, "rounded blocker safely covers the interior");
            foreach (var flag in new[] { 0x20, 0x80, 0x80000, 0x200000, 0x08000000 })
                Check(!WindowCoverage.MayCover(2, 1, flag | 8), "ignore transparent or helper window");
            Check(!WindowCoverage.MayCover(1, 1, 0) && !WindowCoverage.MayCover(0, 1, 0) &&
                WindowCoverage.MayCover(2, 1, 0) && WindowCoverage.MayCover(2, 1, 8),
                "ignore own and unknown windows, allow ordinary or opaque topmost windows");

            var large = new Rectangle(0, 0, 1024, 60);
            area = new VisibleArea(large, new[] { large });
            for (int x = 1; x < 800; x += 2) area.Subtract(new Rectangle(x, 0, 1, large.Height));
            area.Subtract(large);
            Check(!area.Known && !area.Covered, "excessive fragmentation fails open");
            DirectComposition();
            CompareRaster();
        }

        private static void DirectComposition()
        {
            foreach (int style in new[] { 0x200100, 0x240100 })
            {
                Check(!WindowCoverage.MayCover(2, 1, style), "no general DirectComposition exemption");
                Check(WindowCoverage.DirectStyle(style, true, 1) && !WindowCoverage.DirectStyle(style, false, 1),
                    "only maximized client windows can qualify");
                Check(WindowCoverage.DirectStyle(style, true, 2) && !WindowCoverage.DirectStyle(style, false, 2),
                    "verified maximized client with a Mica system backdrop");
                foreach (int backdrop in new[] { -1, 0, 3, 4, 5 })
                    Check(!WindowCoverage.DirectStyle(style, true, backdrop), "unknown or translucent backdrop");
                foreach (int flag in new[] { 8, 0x20, 0x80, 0x80000, 0x08000000 })
                    Check(!WindowCoverage.DirectStyle(style | flag, true, 1), "no extra composition or helper flags");
            }
            Check(!WindowCoverage.DirectStyle(0x200000, true, 1), "unknown composition surface");

            var handle = new IntPtr(35);
            var client = new TargetWindow { Handle = handle, Pid = 2, Thread = 3, ProcessStart = 4 };
            var clients = new TargetWindow[] { null, client };
            foreach (string app in new[] { "codex", "claude", "antigravity" })
            {
                client.App = app;
                Check(WindowCoverage.MainClient(clients, handle, 2, 3) == client, "matching main client");
            }
            Check(!WindowCoverage.FullyCovered(IntPtr.Zero, clients) &&
                WindowCoverage.MainClient(null, handle, 2, 3) == null &&
                WindowCoverage.MainClient(new TargetWindow[0], handle, 2, 3) == null &&
                WindowCoverage.MainClient(clients, new IntPtr(36), 2, 3) == null &&
                WindowCoverage.MainClient(clients, handle, 5, 3) == null &&
                WindowCoverage.MainClient(clients, handle, 2, 6) == null,
                "require matching window, process and thread from the client snapshot");
            client.ProcessStart = 0;
            Check(WindowCoverage.MainClient(clients, handle, 2, 3) == null, "reject missing process stamp");
            client.ProcessStart = 4;
            client.App = "terminal";
            Check(WindowCoverage.MainClient(clients, handle, 2, 3) == null, "exclude terminals and other apps");
        }

        private static void CompareRaster()
        {
            // Compare repeated cuts against a tiny, independent cell-by-cell oracle.
            var random = new Random(1033);
            var target = new Rectangle(-7, -5, 16, 12);
            for (int i = 0; i < 240; ++i)
            {
                var area = new VisibleArea(target, new[] { target });
                var cells = new bool[target.Width, target.Height];
                int left = cells.Length;
                for (int n = 0; n < 20; ++n)
                {
                    var block = new Rectangle(random.Next(-16, 11), random.Next(-12, 9),
                        random.Next(1, 24), random.Next(1, 18));
                    area.Subtract(block);
                    for (int x = 0; x < target.Width; ++x)
                        for (int y = 0; y < target.Height; ++y)
                            if (!cells[x, y] && block.Contains(x + target.X, y + target.Y))
                            {
                                cells[x, y] = true;
                                --left;
                            }
                    Check(area.Known && area.Covered == (left == 0), "rectangle union differs from reference");
                }
            }
        }
    }
}
