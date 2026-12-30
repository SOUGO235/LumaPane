using System;
using System.Threading;

namespace LumaPane.Tests
{
    // Never touch an actual user's mixer during offline or UI tests.
    internal static class AudioTests
    {
        private sealed class Session : EngineAudio.IChannel
        {
            internal float Value = 0.63f;
            internal bool Off, Ignore;
            internal string Writes = "";
            internal Action OnGain;
            public float Gain
            {
                get { return Value; }
                set { Writes += "G"; if (!Ignore) Value = value; if (OnGain != null) OnGain(); }
            }
            public bool Muted
            {
                get { return Off; }
                set { Writes += value ? "M" : "U"; if (!Ignore) Off = value; }
            }
        }

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Audio: " + label);
        }

        private static void CheckOwners()
        {
            const string path = @"C:\Steam\wallpaper_engine\wallpaper64.exe";
            const string helper = @"C:\Steam\wallpaper_engine\bin\webwallpaper64.exe";
            var engine = new EngineWindow.Server(25, 3, 100, path, "WPEEventWindow");
            Func<int,int,long,string,bool> allowed = (id,session,birth,file) =>
                EngineAudio.IsOwner(engine, new EngineWindow.Server(id,session,birth,file,""));
            Check(allowed(25,3,100,path) && allowed(27,3,102,helper) &&
                allowed(28,3,109,helper.Replace("64","32")), "engine and known web renderer");
            Check(!allowed(26,3,100,path) && !allowed(25,3,101,path) && !allowed(25,4,100,path) &&
                !allowed(0,3,100,path) && !allowed(27,4,102,helper) && !allowed(27,3,102,helper.Replace("Steam","Other")) &&
                !allowed(27,3,102,helper.Replace("webwallpaper64","chrome")) && !EngineAudio.IsOwner(engine,null),
                "other processes, endpoints and recycled PIDs must not receive audio commands");
        }

        internal static void Run()
        {
            CheckOwners();
            var active = new Session();
            var first = new EngineAudio.Reading { Running = true };
            EngineAudio.Sync(active,-1,null,true,first);
            Check(active.Writes == "" && first.Verified && first.Highest == 63 && first.Active == 1, "read-only probe");
            var quiet = new EngineAudio.Reading { Running = true };
            EngineAudio.Sync(active,-1,true,true,quiet);
            Check(active.Writes == "M" && quiet.AllMuted && quiet.Verified && active.Value == 0.63f, "mute preserves gain");
            EngineAudio.Sync(active,-1,true,true,quiet);
            Check(active.Writes == "M", "no redundant writes");
            var restore = new EngineAudio.Reading { Running = true };
            EngineAudio.Sync(active,37,false,true,restore);
            Check(active.Writes == "MGU" && restore.Highest == 37 && !restore.AllMuted && restore.Verified,
                "set the gain before unmuting");
            var ignored = new Session { Ignore = true };
            EngineAudio.Sync(ignored,37,true,false,restore);
            Check(!restore.Verified && restore.Count == 2 && restore.Active == 1 &&
                !restore.Describe(true).Contains("已静音"), "partial success is reported");
            var mixed = new EngineAudio.Reading { Running = true };
            EngineAudio.Sync(new Session { Value = 1 },-1,null,false,mixed);
            EngineAudio.Sync(new Session { Value = 0.17f },-1,null,true,mixed);
            EngineAudio.Sync(new Session { Value = 0.89f },-1,null,false,mixed);
            Check(mixed.Highest == 17 && mixed.Active == 1 && mixed.Count == 3 && mixed.Verified,
                "an idle endpoint cannot mask the playing volume");
            EngineAudio.Sync(new Session { Value = 0.27f },-1,null,true,mixed);
            Check(mixed.Highest == 27 && mixed.Active == 2, "report the loudest active session");
            using (var cts = new CancellationTokenSource())
            {
                var stale = new Session { Off = true, OnGain = cts.Cancel };
                try { EngineAudio.Sync(stale,15,false,true,mixed,cts.Token); throw new Exception("obsolete unmute"); }
                catch (OperationCanceledException) { }
                Check(stale.Writes == "G" && stale.Off, "a superseded request cannot unmute after a gain update");
                try { EngineAudio.Sync(stale,33,false,true,mixed,cts.Token); throw new Exception("obsolete gain"); }
                catch (OperationCanceledException) { }
                Check(stale.Writes == "G", "a canceled request cannot reach the mixer");
                try { EngineWindow.SetMute(new EngineWindow.Server(1,1,1,"missing",""),false,cts.Token);
                    throw new Exception("canceled engine command ran"); }
                catch (OperationCanceledException) { }
            }
            var empty = new EngineAudio.Reading { Running = true, CommandSent = true };
            Check(!empty.Verified && !empty.Describe(true).Contains("已静音"), "no mixer session is no confirmation");
            var zero = new Session { Value = 0 };
            EngineAudio.Sync(zero,-1,null,true,empty);
            Check(empty.AllMuted && empty.Highest == 0 && zero.Writes == "", "zero level is silent");
            var noGain = new EngineAudio.Reading { Running = true };
            EngineAudio.Sync(zero,-1,false,true,noGain);
            Check(!noGain.Verified && noGain.Describe(false).Contains("0%") && zero.Writes == "",
                "do not report an audible unmute or increase an external zero level");
            foreach (int invalid in new[] { -2,0,101,Int32.MaxValue })
            {
                try { EngineAudio.Sync(active,invalid,true,false,empty); throw new Exception("invalid gain accepted"); }
                catch (ArgumentOutOfRangeException) { }
            }
            Check(active.Writes == "MGU", "bad input changed the mixer");
        }
    }
}
