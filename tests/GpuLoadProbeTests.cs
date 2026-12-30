using System;
using System.Collections.Generic;
using System.Text;

namespace LumaPane.Tests
{
    // Synthetic PDH names and process identities only. No driver is required.
    internal static class GpuLoadProbeTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("GPU load: " + message);
        }

        private static void CheckNames(string value)
        {
            const int table = 24;
            var buffer = new byte[table + 300];
            int end = table + Encoding.Unicode.GetBytes(value, 0, value.Length, buffer, table);
            Check(GpuLoadProbe.InstanceName(buffer, end + 2, table, table) == value,
                "last complete UTF-16 terminator");
            Check(GpuLoadProbe.InstanceName(buffer, end + 1, table, table) == null &&
                GpuLoadProbe.InstanceName(buffer, end, table, table) == null,
                "truncated or stale terminator");
            Check(GpuLoadProbe.InstanceName(buffer, end + 2, table, table + 1) == null &&
                GpuLoadProbe.InstanceName(buffer, end + 2, table, table - 2) == null &&
                GpuLoadProbe.InstanceName(buffer, end + 2, table, Int64.MaxValue) == null &&
                GpuLoadProbe.InstanceName(buffer, buffer.Length + 1, table, table) == null,
                "misaligned pointer, table overlap or invalid range");
            Encoding.Unicode.GetBytes(new string('a', 129), 0, 129, buffer, table);
            Check(GpuLoadProbe.InstanceName(buffer, buffer.Length, table, table) == null, "overlong instance");
            buffer[table + 256] = 0;
            Check(GpuLoadProbe.InstanceName(buffer, buffer.Length, table, table).Length == 128, "maximum length");
        }

        internal static void Run()
        {
            const string first = "_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_3D";
            const string second = "_luid_0x00000000_0x00000002_phys_0_eng_0_engtype_3D";
            CheckNames("pid_42" + first);
            var ids = new HashSet<int> { 42, 84 };
            var totals = new GpuLoadProbe.Totals();
            int all, app;
            totals.Add("pid_420" + first, 56);
            totals.Add("pid_42" + first.Replace("_3D", "_VideoDecode"), 100);
            totals.Add("pid_42" + first, Double.NaN);
            totals.Add("pid_42" + first, -4);
            totals.Add("pid_42" + first, Double.PositiveInfinity);
            totals.Add("pid_42_3D", 100);
            totals.Add("pid_42" + first.Replace("eng_0", "eng_bad"), 100);
            totals.Add("pid_42" + first.Replace("phys_0", "phys_"), 100);
            Check(!totals.Peak(ids, out all, out app) && all == 0 && app == 0, "absent owner or invalid data");
            totals.Add("pid_42" + first, 1.5);
            totals.Add("pid_84" + first.ToLowerInvariant(), 5);
            totals.Add("pid_42" + second, 59);
            totals.Add("pid_42" + first.Replace("phys_0", "phys_1"), 27);
            totals.Add("pid_42" + first.Replace("eng_0", "eng_1"), 35);
            Check(totals.Peak(ids, out all, out app) && all == 63 && app == 7, "same busiest adapter, physical GPU and engine");
            totals.Add("pid_7" + second, 45);
            Check(totals.Peak(ids, out all, out app) && all == 100 && app == 59, "switch engine and clamp rate");
            totals.Clear();
            totals.Add("pid_84" + first, 0);
            Check(totals.Peak(ids, out all, out app) && all == 0 && app == 0, "idle versus unavailable");
            totals.Add("pid_12" + second, 94);
            Check(totals.Peak(ids, out all, out app) && all == 94 && app == 0, "peak is on a different GPU");
            const string root = @"C:\Steam\wallpaper_engine\";
            var engine = new EngineWindow.Server(42, 2, 501, root + "wallpaper64.exe", null);
            var parent = new EngineWindow.Server(47, 2, 504, root + @"bin\webwallpaper64.exe", null);
            Func<int, long, string, bool> helper = (session, time, file) => GpuLoadProbe.IsHelper(engine, parent,
                new EngineWindow.Server(84, session, time, file, null));
            Check(GpuLoadProbe.IsHelper(engine, engine, parent) && helper(2, 505, root + "WEBWALLPAPER32.EXE"),
                "known local renderer and child");
            Check(!helper(2, 503, parent.Path) && !helper(3, 505, parent.Path) &&
                !helper(2, 505, root + @"bin\chrome.exe") && !helper(2, 505, @"D:\bin\webwallpaper64.exe"),
                "reject reused PID, wrong session, process and directory");
            var probe = new GpuLoadProbe();
            Check(!probe.Sample(0, out all, out app), "disabled");
            probe.Dispose();
            probe.Dispose();
            Check(!probe.Sample(42, out all, out app) && all == 0 && app == 0, "disposed");
        }
    }
}
