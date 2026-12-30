using System;
using System.Drawing;
using System.Windows;

namespace LumaPane.Tests
{
    internal static class DockTests
    {
        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Dock: " + message);
        }

        internal static void Run()
        {
            ButtonBounds();
            DrawerBounds();
            AutoStartFormatting();
            StillSelection();
            WheelAndThemeAndGuard();
        }

        private static void ButtonBounds()
        {
            var frame = new Rectangle(100, 50, 1200, 800);
            Rectangle b96 = DockButton.ComputeBounds(frame, 96, 156, false);
            Require(b96.Width == 28 && b96.Height == 28 &&
                b96.X == 1300 - 156 - 28 && b96.Y == 57, "96 DPI normal");

            Rectangle bMax = DockButton.ComputeBounds(frame, 96, 206, true);
            Require(bMax.Width == 28 && bMax.X == 1300 - 206 - 28 && bMax.Y == 60, "96 DPI maximized");

            Rectangle b120 = DockButton.ComputeBounds(frame, 120, 156, false);
            Require(b120.Width == 35 && b120.Height == 35 &&
                b120.X == 1300 - 195 - 35 && b120.Y == 59, "120 DPI scaling");

            Rectangle b144 = DockButton.ComputeBounds(frame, 144, 156, false);
            Require(b144.Width == 42 && b144.Height == 42 &&
                b144.X == 1300 - 234 - 42 && b144.Y == 61, "144 DPI scaling");

            Rectangle b192 = DockButton.ComputeBounds(frame, 192, 206, false);
            Require(b192.Width == 56 && b192.Height == 56 &&
                b192.X == 1300 - 412 - 56 && b192.Y == 64, "192 DPI scaling");

            // Multi-monitor negative coordinates
            var neg = new Rectangle(-1920, -100, 1600, 900);
            Rectangle bNeg = DockButton.ComputeBounds(neg, 96, 156, false);
            Require(bNeg.X == -320 - 156 - 28 && bNeg.Y == -93, "negative monitor origin");

            // Narrow window clamping keeps button inside [Left+48 .. Right-Size-12]
            var narrow = new Rectangle(100, 50, 140, 200);
            Rectangle bNarrow = DockButton.ComputeBounds(narrow, 96, 500, false);
            Require(bNarrow.X == 148 && bNarrow.Y == 57, "narrow left clamp");

            // Out-of-range offsets clamp to [48 .. 640]
            Rectangle bLow = DockButton.ComputeBounds(frame, 96, 5, false);
            Rectangle bHigh = DockButton.ComputeBounds(frame, 96, 999, false);
            Require(bLow.X == 1300 - 48 - 28, "minimum offset clamp");
            Require(bHigh.X == 1300 - 640 - 28, "maximum offset clamp");
        }

        private static void DrawerBounds()
        {
            var work = new Rect(0, 0, 1920, 1040);
            var target = new Rect(200, 80, 1280, 820);
            Rect normal = DockDrawer.ComputeBounds(target, work, 392);
            Require(normal.Width == 392 && normal.Right == target.Right - 10 &&
                normal.Top == target.Top + 44 && normal.Height == 720, "normal right-edge dock");

            // Target pushed past right & bottom edges -> clamped into work area
            var offscreen = new Rect(1400, 600, 900, 700);
            Rect clamped = DockDrawer.ComputeBounds(offscreen, work, 392);
            Require(clamped.Right <= work.Right - 8 && clamped.Bottom <= work.Bottom - 8 &&
                clamped.Left >= work.Left + 8 && clamped.Top >= work.Top + 8, "work area clamp");

            // Narrow target shrinks drawer width cleanly within min floor
            var slim = new Rect(100, 50, 340, 500);
            Rect narrow = DockDrawer.ComputeBounds(slim, work, 392);
            Require(narrow.Width == 316 && narrow.Height == 444, "narrow target sizing");
        }

        private static void AutoStartFormatting()
        {
            string exe = @"D:\Apps\Luma Pane\LumaPane.exe";
            string cmd = AutoStart.FormatCommand(exe);
            Require(cmd == "\"D:\\Apps\\Luma Pane\\LumaPane.exe\" --resident", "quoted resident command");
            Require(AutoStart.MatchesCommand(cmd, exe), "exact match");
            Require(AutoStart.MatchesCommand("  \"d:\\apps\\luma pane\\lumapane.exe\" --resident  ", exe), "case-insensitive trimmed match");
            Require(!AutoStart.MatchesCommand("\"D:\\Other\\LumaPane.exe\" --resident", exe), "different path rejected");
            Require(!AutoStart.MatchesCommand("\"D:\\Apps\\Luma Pane\\LumaPane.exe\"", exe), "missing --resident rejected");
            Require(!AutoStart.MatchesCommand(cmd + " --extra", exe) &&
                !AutoStart.MatchesCommand("\"%LOCALAPPDATA%\\LumaPane.exe\" --resident", exe),
                "preserve startup commands with different arguments or unexpanded variables");
            foreach (string bad in new[] { null, "", "relative\\LumaPane.exe", @"D:\Apps\LumaPane.bat", @"\\server\share\LumaPane.exe", "D:\\Bad\"Quote\\LumaPane.exe" })
            {
                bool threw = false;
                try { AutoStart.FormatCommand(bad); }
                catch (ArgumentException) { threw = true; }
                Require(threw, "invalid executable path accepted");
            }
        }

        private static void StillSelection()
        {
            // Non-playable items always force static cover, even if user unchecked it.
            Require(DockDrawer.ResolveStill(false, false, false, false, false), "unplayable defaults still");
            Require(DockDrawer.ResolveStill(false, true, false, true, false), "unplayable overrides unchecked");

            // Switching from an active static wallpaper to a different playable item resets to live.
            Require(!DockDrawer.ResolveStill(true, false, true, false, true), "switch to different playable item resets live");

            // Staying on the same active static wallpaper keeps profile setting until user toggles.
            Require(DockDrawer.ResolveStill(true, true, true, false, false), "same active static wallpaper keeps still");
            Require(!DockDrawer.ResolveStill(true, true, false, false, true), "same active live wallpaper keeps live");

            // Explicit user toggle is respected for playable items.
            Require(!DockDrawer.ResolveStill(true, true, true, true, false), "user uncheck switches to live");
            Require(DockDrawer.ResolveStill(true, false, false, true, true), "user check keeps still");
        }

        private static void WheelAndThemeAndGuard()
        {
            Require(DockController.AdjustWheelValue(20, 0, 85, 1, 5, false) == 25, "wheel up increases opacity");
            Require(DockController.AdjustWheelValue(84, 0, 85, 1, 5, false) == 85, "wheel up clamps max");
            Require(DockController.AdjustWheelValue(2, 0, 85, -1, 5, false) == 0, "wheel down clamps min");
            Require(DockController.AdjustWheelValue(28, 0, 100, 1, 5, true) == 23, "inverted wheel up lowers shade");
            Require(DockController.AdjustWheelValue(98, 0, 100, -1, 5, true) == 100, "inverted wheel clamps max");

            Require(DockDrawer.ResolveThemeIsDark("dark", true), "explicit dark");
            Require(!DockDrawer.ResolveThemeIsDark("light", false), "explicit light");
            Require(DockDrawer.ResolveThemeIsDark("auto", false), "auto dark");
            Require(!DockDrawer.ResolveThemeIsDark("auto", true), "auto light");

            Require(PrivacyGuard.MatchActiveApp(new[] { "explorer", "obs64" }) == "OBS Studio", "OBS detected");
            Require(PrivacyGuard.MatchActiveApp(new[] { "WeMeetApp" }) == "腾讯会议", "WeMeet case-insensitive");
            Require(PrivacyGuard.MatchActiveApp(new[] { "Zoom" }) == "Zoom", "Zoom detected");
            Require(PrivacyGuard.MatchActiveApp(new[] { "ms-teams" }) == "Microsoft Teams", "Teams detected");
            Require(PrivacyGuard.MatchActiveApp(new[] { "Code", "chrome", "WeChat", "Discord" }) == null, "non-meeting ignored");
            Require(PrivacyGuard.DetectActive(() => { throw new InvalidOperationException(); }) != null,
                "losing the process snapshot cannot resume hidden wallpapers");
            Require(PrivacyGuard.DetectActive(() => new System.Diagnostics.Process[0]) == null, "valid empty snapshot");
        }
    }
}
