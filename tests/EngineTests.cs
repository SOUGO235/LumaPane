using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using Server = LumaPane.EngineWindow.Server;

namespace LumaPane.Tests
{
    // All cases here are offline. No desktop, engine process or Steam installation required.
    internal static class EngineTests
    {
        private const string Name = "LumaPane-15345-fae59ee9379b45e8941a28d924124abc";
        private const string Exe = @"C:\Steam Library\wallpaper_engine\wallpaper64.exe";

        internal static void Run()
        {
            Selection();
            Resolutions();
            ScopedCommands();
            CancelledOpen();
            Revisions();
            Recovery();
            Cleanup();
            RejectUnsigned();
        }

        private static void Check(bool ok, string condition)
        {
            if (!ok) throw new InvalidOperationException("Engine: " + condition);
        }

        private static void Rejected<T>(Action test, string condition) where T : Exception
        {
            try { test(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected rejection: " + condition);
        }

        private static void Selection()
        {
            var real = new Server(42, 5, 100, Exe.ToUpperInvariant(), "WPEEventWindow");
            var tray = new Server(50, 5, 150, Exe, "WPETrayWindow");
            var popup = new Server(81, 5, 190, Exe, "WPEOverlappedWallpaper");
            var helper = new Server(88, 5, 200, Exe, "IME");
            var wrongPath = new Server(18, 5, 4, @"C:\Other\wallpaper64.exe", "WPEEventWindow");
            var wrongSession = new Server(16, 1, 1, Exe, "WPEEventWindow");
            var wrongClass = new Server(99, 5, 1, Exe, "WPEEventWindow-2");
            var invalidTime = new Server(67, 5, 0, Exe, "WPETrayWindow");
            Check(EngineWindow.Oldest(new[] { real, helper }, 5, Exe) == real, "ignore a later control process");
            Check(EngineWindow.Oldest(new[] { helper, null, wrongClass, invalidTime, wrongPath, wrongSession }, 5, Exe)
                == null, "ignore invalid or unrelated processes");
            Check(EngineWindow.Oldest(new[] { popup, tray, real, wrongPath, wrongSession, helper }, 5, Exe)
                == real, "oldest resident in current session and installation");
            Check(EngineWindow.Oldest(new[] { real, popup, tray }, 5, Exe) == real, "enumeration order independent");
            Check(EngineWindow.Oldest(new[] { tray, popup }, 5, Exe) == tray, "tray identity");
            Check(EngineWindow.Oldest(new[] { popup }, 5, Exe) == popup, "existing pop-out identity");
            Check(EngineWindow.Running(null) == 0 && EngineWindow.Running(@"C:\Apps\wallpaper64.com") == 0
                && EngineWindow.Running(@"\\server\share\wallpaper64.exe") == 0, "invalid engine names");
        }

        private static void Resolutions()
        {
            const string project = @"C:\Synthetic\scene\project.json";
            var uhd = new Size(3840, 2160);
            var standard = new Size(1280, 720);
            foreach (Size frame in new[] { standard, new Size(1920, 1080), new Size(2560, 1440), uhd })
            {
                int width = frame.Width;
                Check(Preferences.ValidResolution(width) && Preferences.NormalizeResolution(width) == width,
                    "supported renderer width " + width);
                string args = EngineWindow.OpenArguments(project, Name, width, 16000, 16100);
                Check(args == "-control openWallpaper -file \"" + project + "\" -playInWindow \"" + Name +
                    "\" -width " + width + " -height " + frame.Height + " -x 16000 -y 16100 -borderless",
                    "named 16:9 window at " + width);
                Check(EngineJpeg.OutputSize(frame) == (frame == uhd ? uhd : standard),
                    "UHD keeps native pixels, lower tiers keep the lightweight page stream");
                Check(EngineJpeg.OutputSize(new Size(width, frame.Height - 1)) == Size.Empty &&
                    EngineJpeg.OutputSize(new Size(width, frame.Height + 1)) == Size.Empty,
                    "reject mismatched client bounds at " + width);
            }
            foreach (int width in new[] { Int32.MinValue, -1, 0, 1, 720, 1080, 2160, 3839, 3841, 4096, 7680, Int32.MaxValue })
            {
                Check(!Preferences.ValidResolution(width) && Preferences.NormalizeResolution(width) == 1920,
                    "invalid saved width must revert to 1080p");
                Rejected<ArgumentOutOfRangeException>(() => EngineWindow.OpenArguments(project, Name, width, 0, 0),
                    "reject invalid width before constructing an engine command");
            }
            foreach (Size frame in new[] { Size.Empty, new Size(-1, -1), new Size(0, 2160), new Size(3840, 0),
                new Size(2160, 3840), new Size(4096, 2160), new Size(7680, 4320), new Size(Int32.MaxValue, Int32.MaxValue) })
                Check(EngineJpeg.OutputSize(frame) == Size.Empty, "unsupported source must fail closed");
        }

        private static void ScopedCommands()
        {
            const string project = @"D:\Custom library\深海 (1) & 雨\project.json";
            string open = EngineWindow.OpenArguments(project, Name, 1920, 16000, 16100);
            Check(open == "-control openWallpaper -file \"" + project + "\" -playInWindow \"" + Name +
                "\" -width 1920 -height 1080 -x 16000 -y 16100 -borderless", "named borderless renderer only");
            Check(EngineWindow.CloseArguments(Name) == "-control closeWallpaper -location \"" + Name + "\"",
                "close named renderer only");
            Check(EngineWindow.MuteArguments(true) == "-control mute" &&
                EngineWindow.MuteArguments(false) == "-control unmute", "mute and unmute commands");
            const string raw = @"{""warm"":true,""mix"":0.25,""cloud"":""1 0 0""}";
            Check(EngineWindow.PresetArguments(Name, raw) == "-control applyProperties -location \"" + Name +
                "\" -properties RAW~(" + raw + ")~END", "targeted preset");
            foreach (string name in new[] { null, "", "0", "DISPLAY1", Name + "\r\n", Name.Substring(0, Name.Length - 1),
                Name + " -monitor 1", Name.Replace("15345", "0"), Name.Replace("15345", "9999999999") })
            {
                Rejected<ArgumentException>(() => EngineWindow.CloseArguments(name), "unsafe close target");
                Rejected<ArgumentException>(() => EngineWindow.PresetArguments(name, raw), "unsafe settings target");
                Rejected<ArgumentException>(() => EngineWindow.OpenArguments(project, name, 1280, 0, 0), "unsafe open target");
            }
            foreach (string bad in new[] { null, "", "project.json", @"Z:\widget\index.html", @"\\host\a\project.json",
                @"C:\x\..\project.json", @"C:\a:stream\project.json", @"C:\foo"" -monitor 1\project.json",
                @"C:\x -control pause\project.json", "D:\\x\n\\project.json", @"C:\xRAW~(data\project.json" })
                Rejected<ArgumentException>(() => EngineWindow.OpenArguments(bad, Name, 1280, 0, 0), "unsafe project path");
            foreach (string bad in new[] { null, "", "[]", "{\n}", "{a)~END}", "{a)~end}", "{RAW~(a}",
                @"{""x"":""-monitor 0""}", @"{""x"":""a -location DISPLAY1""}", "{" + new string('a', 26000) + "}" })
                Rejected<InvalidDataException>(() => EngineWindow.PresetArguments(Name, bad), "unsafe preset");
        }

        private static void CancelledOpen()
        {
            // An invalid path would fail discovery if a superseded request did any work.
            using (var selection = new CancellationTokenSource())
            {
                selection.Cancel();
                try { EngineWindow.Open(null, null, 1280, false, selection.Token); }
                catch (OperationCanceledException ex)
                {
                    Check(ex.CancellationToken == selection.Token, "propagate the cancelled selection");
                    return;
                }
                throw new InvalidOperationException("Cancelled request reached engine discovery");
            }
        }

        private static void Revisions()
        {
            var scanned = new Wallpaper { CanPlay = true, Kind = "web", RequiresWebConsent = true, Revision = "A" };
            var fresh = new Wallpaper { CanPlay = true, Kind = "web", RequiresWebConsent = true, Revision = "A" };
            EngineWindow.CheckRevision(scanned, fresh, true);
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, false), "web consent");
            using (var manager = new BackdropManager(new Preferences()))
            {
                scanned.Project = fresh.Project = @"C:\Fixture\project.json";
                manager.Accept(scanned);
                Check(!manager.NeedsConsent(fresh), "unchanged project retains consent");
                fresh.Revision = "B";
                Check(manager.NeedsConsent(fresh), "changed project cannot reuse earlier consent");
            }
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "changed entry point");
            fresh.Revision = "A";
            fresh.Kind = "scene";
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "changed project type");
            fresh.Kind = "web";
            fresh.RequiresWebConsent = false;
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "changed consent requirement");
            fresh.RequiresWebConsent = true;
            fresh.Dependency = "1234";
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "changed dependency");
            fresh.Dependency = "";
            fresh.CanPlay = false;
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "invalid project");
            fresh.CanPlay = true;
            fresh.Revision = scanned.Revision = "";
            Rejected<InvalidOperationException>(() => EngineWindow.CheckRevision(scanned, fresh, true), "missing revision");
        }

        private static void Recovery()
        {
            string[] names = { Name, Name.Replace("15345", "15346"), Name.Replace("15345", "15347") };
            int calls = 0;
            Check(EngineWindow.CloseOrphans(new string[0], name => calls++) == 0 && calls == 0, "no orphans");
            Check(EngineWindow.CloseOrphans(names, name => calls++) == names.Length && calls == names.Length,
                "successful recovery count");
            var first = new IOException("busy renderer");
            var tried = new List<string>();
            Exception reported = null;
            try
            {
                EngineWindow.CloseOrphans(names, name =>
                {
                    tried.Add(name);
                    if (name == names[0]) throw first;
                    if (name == names[1]) throw new TimeoutException("second renderer");
                });
            }
            catch (Exception ex) { reported = ex; }
            Check(reported == first && String.Join("|", tried) == String.Join("|", names),
                "a failed close does not skip later names or mask the original error");
        }

        private static void Cleanup()
        {
            int polls = 0, attempts = 0;
            bool gone = false;
            EngineWindow.RetryLateWindow(() => true, () => ++polls >= 3 && !gone, delegate
            {
                if (++attempts == 1) throw new IOException("busy");
                gone = true;
            }, new[] { 1, 1, 1, 1, 1 }).GetAwaiter().GetResult();
            Check(gone && attempts == 2 && polls == 5, "late window, busy engine, then confirmed close");
            int checks = 0;
            EngineWindow.RetryLateWindow(() => ++checks < 2, () => false,
                () => attempts++, new[] { 0, 0, 0 }).GetAwaiter().GetResult();
            Check(checks == 2 && attempts == 2, "stop after PID identity change");
            EngineWindow.RetryLateWindow(() => true, () => true,
                () => attempts++, new[] { 0, 0, 0 }).GetAwaiter().GetResult();
            Check(attempts == 5, "bounded retries for stubborn pop-outs");
        }

        private static void RejectUnsigned()
        {
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "LumaPane-engine-" + Guid.NewGuid().ToString("N"))).FullName;
            var file = Path.Combine(root, "wallpaper64.exe");
            try
            {
                File.WriteAllText(file, "Unsigned fixture. This file is never executed.");
                Check(!EngineWindow.TrustedEngine(file), "unsigned local file");
            }
            finally
            {
                if (File.Exists(file)) File.Delete(file);
                Directory.Delete(root);
            }
        }
    }
}
