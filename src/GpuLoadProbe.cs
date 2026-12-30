using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    // One background sampler per controller. PDH computes each rate between
    // collections. A global 3D peak and a per-app peak on different GPUs are
    // not comparable, so the two percentages always refer to the same engine.
    internal sealed class GpuLoadProbe : IDisposable
    {
        private const string CounterPath = @"\GPU Engine(*engtype_3D)\Utilization Percentage";
        private const uint MoreData = 0x800007D2, FormatDouble = 0x200;
        private const int MaxBytes = 8 * 1024 * 1024;
        private QueryHandle query;
        private IntPtr counter;
        private long birth, retryAfter;
        private int pid, state; // idle, sampling, disposed
        private byte[] bytes;
        private readonly Totals totals = new Totals();
        private readonly HashSet<int> lastPids = new HashSet<int>();
        private readonly List<EngineWindow.Server> tree = new List<EngineWindow.Server>();
        private HashSet<int> owners;
        private long nextSnapshot;

        internal bool Sample(int enginePid, out int total3D, out int wallpaper3D)
        {
            total3D = wallpaper3D = 0;
            if (Interlocked.CompareExchange(ref state, 1, 0) != 0) return false;
            try
            {
                if (enginePid <= 0) { Reset(); return false; }
                if (Stopwatch.GetTimestamp() < retryAfter) return false;
                var engine = EngineWindow.Describe(enginePid, null);
                if (engine == null || !IsEngine(Path.GetFileName(engine.Path)))
                {
                    Reset();
                    return false;
                }
                if (query == null || pid != engine.Id || birth != engine.Created)
                {
                    Reset();
                    if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) != 0 ||
                        PdhAddEnglishCounterW(query, CounterPath, IntPtr.Zero, out counter) != 0 ||
                        PdhCollectQueryData(query) != 0) return BackOff();
                    pid = engine.Id;
                    birth = engine.Created;
                    return false; // a utilization rate needs two samples
                }
                if (PdhCollectQueryData(query) != 0) return BackOff();
                totals.Clear();
                if (!Collect()) return BackOff();
                if (!RefreshOwners(engine) || !engine.IsCurrent()) return false;
                return totals.Peak(owners, out total3D, out wallpaper3D);
            }
            catch (Exception) { return BackOff(); }
            finally
            {
                // Dispose never waits for a driver or an in-progress PDH call.
                if (Interlocked.CompareExchange(ref state, 0, 1) == 2) Reset();
            }
        }

        private bool BackOff()
        {
            Reset();
            retryAfter = Stopwatch.GetTimestamp() + 30 * Stopwatch.Frequency;
            return false;
        }

        private void Reset()
        {
            if (query != null) query.Dispose();
            query = null;
            counter = IntPtr.Zero;
            pid = 0;
            birth = retryAfter = 0;
            bytes = null;
            totals.Clear();
            lastPids.Clear();
            tree.Clear();
            owners = null;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref state, 2) == 0) Reset();
        }

        private bool Collect()
        {
            // Reuse the array. PDH requires a fresh size query on growth, not
            // the size returned from a non-empty, undersized buffer.
            for (int attempt = 0; attempt < 3; ++attempt)
            {
                int size = 0, count;
                if (bytes == null)
                {
                    if (PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out count, IntPtr.Zero) != MoreData ||
                        size <= 0 || size > MaxBytes) return false;
                    bytes = new byte[Math.Min(MaxBytes, size + 4096)];
                }
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    IntPtr data = pin.AddrOfPinnedObject();
                    size = bytes.Length;
                    uint result = PdhGetFormattedCounterArrayW(counter, FormatDouble, ref size, out count, data);
                    if (result == MoreData) { bytes = null; continue; }
                    // PDH_FMT_COUNTERVALUE_ITEM_W has 8-byte alignment on both
                    // x86 and x64. The value union is a double at offset 16.
                    const int stride = 24;
                    if (result != 0 || size > bytes.Length || count <= 0 || count > size / stride) return false;
                    for (int i = 0; i < count; ++i)
                    {
                        int offset = i * stride;
                        uint status = unchecked((uint)Marshal.ReadInt32(data, offset + 8));
                        if (status > 1) continue; // PDH_CSTATUS_VALID_DATA or NEW_DATA only
                        IntPtr name = Marshal.ReadIntPtr(data, offset);
                        long pos = name.ToInt64() - data.ToInt64();
                        string instance = InstanceName(bytes, size, count * stride, pos);
                        if (instance != null) totals.Add(instance, BitConverter.ToDouble(bytes, offset + 16));
                    }
                    return true;
                }
                finally { pin.Free(); }
            }
            return false;
        }

        // The reusable buffer may contain old bytes beyond the range PDH
        // returned. Require a complete UTF-16 terminator inside that range.
        internal static string InstanceName(byte[] buffer, int used, int tableBytes, long position)
        {
            const int maxChars = 128;
            if (buffer == null || used < 2 || used > buffer.Length || tableBytes < 0 ||
                position < tableBytes || position > used - 2 || (position & 1) != 0) return null;
            int start = (int)position;
            int limit = start + Math.Min(used - start, (maxChars + 1) * 2);
            for (int end = start; end < limit - 1; end += 2)
                if (buffer[end] == 0 && buffer[end + 1] == 0)
                    return end == start ? null : Encoding.Unicode.GetString(buffer, start, end - start);
            return null;
        }

        internal sealed class Totals
        {
            private static readonly Regex Instance = new Regex(
                @"\Apid_[0-9]{1,10}_luid_0x[0-9a-f]{1,8}_0x[0-9a-f]{1,8}_phys_[0-9]+_eng_[0-9]+_engtype_3D\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            private sealed class Load { internal double Total, Wallpaper; }
            private readonly Dictionary<string, Load> engines = new Dictionary<string, Load>(StringComparer.OrdinalIgnoreCase);
            private struct Row { internal int Pid; internal string Key; internal double Percent; }
            private readonly List<Row> active = new List<Row>();
            internal readonly HashSet<int> Pids = new HashSet<int>();
            internal void Clear() { Pids.Clear(); active.Clear(); engines.Clear(); }

            internal void Add(string instance, double percent)
            {
                // pid_N_luid_0xHIGH_0xLOW_phys_N_eng_N_engtype_3D
                const string suffix = "_engtype_3D";
                if (!(percent >= 0 && percent <= 100) || instance == null || !Instance.IsMatch(instance)) return;
                int split = instance.IndexOf('_', 4), id;
                if (!Int32.TryParse(instance.Substring(4, split - 4), NumberStyles.None,
                    CultureInfo.InvariantCulture, out id)) return;
                Pids.Add(id);
                if (percent > 0) active.Add(new Row {
                    Pid = id, Key = instance.Substring(split, instance.Length - split - suffix.Length), Percent = percent
                });
            }

            internal bool Peak(HashSet<int> owners, out int total, out int wallpaper)
            {
                total = wallpaper = 0;
                if (!Pids.Overlaps(owners)) return false;
                engines.Clear();
                foreach (var row in active)
                {
                    Load load;
                    if (!engines.TryGetValue(row.Key, out load)) engines[row.Key] = load = new Load();
                    load.Total += row.Percent;
                    if (owners.Contains(row.Pid)) load.Wallpaper += row.Percent;
                }
                double busy = 0, share = 0;
                foreach (var load in engines.Values)
                {
                    if (load.Total < busy || (load.Total == busy && load.Wallpaper <= share)) continue;
                    busy = load.Total;
                    share = load.Wallpaper;
                }
                total = (int)Math.Round(Math.Min(100, busy), MidpointRounding.AwayFromZero);
                wallpaper = (int)Math.Round(Math.Min(100, share), MidpointRounding.AwayFromZero);
                return true;
            }
        }

        private static bool IsEngine(string name)
        {
            return String.Equals(name, "wallpaper32.exe", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "wallpaper64.exe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRenderer(string name)
        {
            return String.Equals(name, "webwallpaper32.exe", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(name, "webwallpaper64.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsHelper(EngineWindow.Server engine, EngineWindow.Server parent, EngineWindow.Server child)
        {
            if (engine == null || parent == null || child == null || child.Id <= 0 || child.Id == parent.Id ||
                child.Session != engine.Session || parent.Session != engine.Session || parent.Created < engine.Created ||
                child.Created < parent.Created || String.IsNullOrEmpty(engine.Path) || String.IsNullOrEmpty(child.Path)) return false;
            string dir = Path.GetDirectoryName(engine.Path), exe = Path.GetFileName(child.Path);
            bool web = IsRenderer(exe);
            return (web || IsEngine(exe)) && (String.Equals(child.Path, Path.Combine(dir, exe), StringComparison.OrdinalIgnoreCase) ||
                (web && String.Equals(child.Path, Path.Combine(dir, "bin", exe), StringComparison.OrdinalIgnoreCase)));
        }

        // Taking a complete process snapshot is much more expensive than PDH.
        // A new 3D process appears in Pids before its load can be attributed.
        // Revalidate the cached identities, including intermediate parents, on
        // every tick. Rebuild periodically even without visible process churn.
        private bool RefreshOwners(EngineWindow.Server engine)
        {
            long now = Stopwatch.GetTimestamp();
            if (owners != null && now < nextSnapshot && lastPids.SetEquals(totals.Pids))
            {
                int i = 1;
                while (i < tree.Count && tree[i].IsCurrent()) ++i;
                if (i == tree.Count) return true;
            }
            tree.Clear();
            owners = Owners(engine, tree);
            if (owners == null) return false;
            nextSnapshot = now + 30 * Stopwatch.Frequency;
            lastPids.Clear();
            lastPids.UnionWith(totals.Pids);
            return true;
        }

        private static HashSet<int> Owners(EngineWindow.Server engine, List<EngineWindow.Server> queue)
        {
            // Snapshot only the parent links of known helper names. Open a
            // process for identity checks only after its parent was verified.
            var candidates = new List<ProcessEntry>();
            using (var snapshot = CreateToolhelp32Snapshot(2, 0))
            {
                if (snapshot.IsInvalid) return null;
                var item = new ProcessEntry { Size = Marshal.SizeOf(typeof(ProcessEntry)) };
                if (!Process32FirstW(snapshot, ref item)) return null;
                do
                {
                    if (item.Id != engine.Id && (IsRenderer(item.Name) || IsEngine(item.Name))) candidates.Add(item);
                }
                while (Process32NextW(snapshot, ref item));
                if (Marshal.GetLastWin32Error() != 18) return null; // ERROR_NO_MORE_FILES
            }
            var owners = new HashSet<int> { engine.Id };
            queue.Add(engine);
            for (int i = 0; i < queue.Count; ++i)
            {
                var parent = queue[i];
                foreach (var item in candidates)
                {
                    if (item.Parent != parent.Id || owners.Contains(item.Id)) continue;
                    var child = EngineWindow.Describe(item.Id, null);
                    if (!IsHelper(engine, parent, child)) continue;
                    owners.Add(item.Id);
                    queue.Add(child);
                }
            }
            return owners;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            internal int Size, Usage, Id;
            internal IntPtr Heap;
            internal int Module, Threads, Parent, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Name;
        }

        private sealed class QueryHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            private QueryHandle() : base(true) { }
            protected override bool ReleaseHandle() { return PdhCloseQuery(handle) == 0; }
        }

        [DllImport("kernel32.dll")] private static extern SafeFileHandle CreateToolhelp32Snapshot(int flags, int id);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);
        [DllImport("pdh.dll", ExactSpelling = true)] private static extern uint PdhOpenQueryW(IntPtr source, IntPtr context, out QueryHandle query);
        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(QueryHandle query, string path, IntPtr context, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(QueryHandle query);
        [DllImport("pdh.dll", ExactSpelling = true)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref int size, out int count, IntPtr buffer);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    }
}
