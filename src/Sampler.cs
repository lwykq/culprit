// Looks at the PC once a second and remembers the last five minutes. Nothing of it is written down.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace Culprit
{
    public class Sampler
    {
        public const int Remember = 300;
        readonly Names names;
        readonly LinkedList<Sample> samples = new LinkedList<Sample>();
        readonly Dictionary<long, Before> before = new Dictionary<long, Before>();
        readonly Dictionary<string, uint> alive = new Dictionary<string, uint>();
        readonly Counters disk, graphics;
        readonly Router router = new Router();
        readonly Stopwatch clock = Stopwatch.StartNew();
        Dictionary<uint, string> services = new Dictionary<uint, string>();
        DateTime servicesRead;
        IntPtr buffer = IntPtr.Zero;
        int bufferSize = 1 << 20;
        double lastTime;
        long lastIdle, lastBusy;
        int beat;
        double gpuTotal = -1;
        Dictionary<uint, double> gpuUses = new Dictionary<uint, double>();
        volatile bool stop;

        class Before { public long Cpu, Io; public string Key; public uint Id; public int Seen; }

        public Sampler(Names names)
        {
            this.names = names;
            disk = new Counters(@"\PhysicalDisk(*)\% Idle Time", @"\PhysicalDisk(*)\Avg. Disk sec/Transfer", @"\Memory\Pages Input/sec");
            graphics = new Counters(@"\GPU Engine(*)\Utilization Percentage");
        }

        public void Start()
        {
            // A bit more important than normal, because it has to look exactly when nothing else gets a turn.
            new Thread(Run) { IsBackground = true, Name = "Watching", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void Stop() { stop = true; }

        void Run()
        {
            while (!stop)
            {
                double start = clock.Elapsed.TotalMilliseconds;
                try { Look(); }
                catch (Exception e) { Log.Write("Looking: " + e); }
                Thread.Sleep((int)Math.Max(200, 1000 - (clock.Elapsed.TotalMilliseconds - start)));
            }
        }

        public List<Sample> All() { lock (samples) return samples.ToList(); }

        /// <summary>One of the running processes of this app, or 0.</summary>
        public uint ProcessOf(string key) { lock (alive) { uint id; return alive.TryGetValue(key, out id) ? id : 0; } }

        /// <summary>One look at everything.</summary>
        void Look()
        {
            beat++;
            double time = clock.Elapsed.TotalSeconds, seconds = time - lastTime;
            bool first = lastTime == 0;
            lastTime = time;
            var sample = new Sample { Time = DateTime.Now, Seconds = Math.Min(seconds, 30) };

            long idle, kernel, user;
            Native.GetSystemTimes(out idle, out kernel, out user);
            long busy = kernel + user; // idle is counted in kernel
            if (!first && busy > lastBusy) sample.Cpu = 100.0 * (1 - (double)(idle - lastIdle) / (busy - lastBusy));
            lastIdle = idle;
            lastBusy = busy;

            var memory = new Native.Memory { Size = (uint)Marshal.SizeOf(typeof(Native.Memory)) };
            if (Native.GlobalMemoryStatusEx(ref memory)) { sample.MemoryTotal = memory.Total; sample.MemoryFree = memory.Free; }

            if (disk.Collect())
            {
                double least = 100, wait = 0;
                foreach (var one in disk.Read(0)) if (one.Key != "_Total") least = Math.Min(least, one.Value);
                foreach (var one in disk.Read(1)) if (one.Key != "_Total") wait = Math.Max(wait, one.Value);
                sample.Disk = Math.Max(0, 100 - least);
                sample.DiskWait = wait * 1000;
                foreach (var one in disk.Read(2)) sample.PagesIn = one.Value;
            }
            if (beat % 2 == 0 || first) LookAtGraphics(); // the most expensive question, so only every other time
            sample.Gpu = gpuTotal;

            LookAtProcesses(sample, seconds, first);
            LookAtFront(sample);
            if (beat % 2 == 0) sample.Router = router.Ask();
            if (first) return; // there's nothing to compare it with yet
            lock (samples)
            {
                samples.AddLast(sample);
                while (samples.Count > 0 && (sample.Time - samples.First.Value.Time).TotalSeconds > Remember) samples.RemoveFirst();
            }
        }

        void LookAtGraphics()
        {
            gpuTotal = -1;
            gpuUses = new Dictionary<uint, double>();
            if (!graphics.Collect()) return;
            var engines = new Dictionary<string, double>();
            foreach (var one in graphics.Read(0))
            {
                // pid_1234_luid_0x00000000_0x0000D3F5_phys_0_eng_0_engtype_3D
                int end = one.Key.IndexOf("_luid", StringComparison.Ordinal);
                uint process;
                if (end < 5 || !uint.TryParse(one.Key.Substring(4, end - 4), out process)) continue;
                double old;
                string engine = one.Key.Substring(end);
                engines.TryGetValue(engine, out old);
                engines[engine] = old + one.Value;
                gpuUses.TryGetValue(process, out old);
                gpuUses[process] = Math.Max(old, one.Value);
            }
            if (engines.Count > 0) gpuTotal = Math.Min(100, engines.Values.Max());
        }

        void LookAtProcesses(Sample sample, double seconds, bool first)
        {
            int needed;
            while (true)
            {
                if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(bufferSize);
                int result = Native.NtQuerySystemInformation(5, buffer, bufferSize, out needed);
                if (result == 0) break;
                if (result != unchecked((int)0xC0000004)) throw new InvalidOperationException("The list of processes: 0x" + result.ToString("X8"));
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                bufferSize = needed + (1 << 18);
            }

            var uses = new Dictionary<string, Use>();
            var running = new Dictionary<string, uint>();
            int cores = Environment.ProcessorCount;
            for (IntPtr at = buffer; ; )
            {
                int next = Marshal.ReadInt32(at);
                uint id = (uint)Marshal.ReadInt64(at, 0x50);
                if (id != 0)
                {
                    long created = Marshal.ReadInt64(at, 0x20);
                    long cpu = Marshal.ReadInt64(at, 0x28) + Marshal.ReadInt64(at, 0x30);
                    long io = Marshal.ReadInt64(at, 0xE8) + Marshal.ReadInt64(at, 0xF0);
                    long number = created ^ ((long)id << 40);
                    Before old;
                    bool fresh = !before.TryGetValue(number, out old);
                    if (fresh)
                    {
                        string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(at, 0x40), Marshal.ReadInt16(at, 0x38) / 2) ?? "";
                        // Something that started after the last look did all of its work since then.
                        before[number] = old = new Before { Id = id, Key = names.KeyFor(name, ServiceOf(name, id), Native.PathOf(id)), Cpu = first ? cpu : 0, Io = first ? io : 0 };
                    }
                    Use use;
                    if (!uses.TryGetValue(old.Key, out use)) uses[old.Key] = use = new Use { Key = old.Key };
                    use.Cpu += Math.Max(0, 100.0 * (cpu - old.Cpu) / 1e7 / Math.Max(.05, seconds) / cores);
                    use.Io += Math.Max(0, (io - old.Io) / Math.Max(.05, seconds));
                    use.Memory += Marshal.ReadInt64(at, 0x08);
                    double gpu;
                    if (gpuUses.TryGetValue(id, out gpu)) use.Gpu += gpu;
                    old.Cpu = cpu;
                    old.Io = io;
                    old.Seen = beat;
                    running[old.Key] = id;
                }
                if (next == 0) break;
                at = IntPtr.Add(at, next);
            }
            foreach (long gone in before.Where(b => b.Value.Seen != beat).Select(b => b.Key).ToList()) before.Remove(gone);
            lock (alive) { alive.Clear(); foreach (var one in running) alive[one.Key] = one.Value; }
            foreach (var use in uses.Values)
            {
                use.Cpu = Math.Min(100, use.Cpu);
                use.Gpu = Math.Min(100, use.Gpu);
                if (use.Cpu >= .3 || use.Gpu >= 1 || use.Io >= 500000 || use.Memory >= sample.MemoryTotal * .02) sample.Uses.Add(use);
            }
        }

        /// <summary>Lots of Windows services are called svchost.exe. This finds out which one it is.</summary>
        string ServiceOf(string name, uint process)
        {
            if (!name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) return null;
            string service;
            if (services.TryGetValue(process, out service)) return service;
            if ((DateTime.UtcNow - servicesRead).TotalSeconds < 5) return null;
            servicesRead = DateTime.UtcNow;
            services = ReadServices();
            return services.TryGetValue(process, out service) ? service : null;
        }

        static Dictionary<uint, string> ReadServices()
        {
            var found = new Dictionary<uint, string>();
            IntPtr manager = Native.OpenSCManagerW(null, null, 4); // only enough to read the list
            if (manager == IntPtr.Zero) return found;
            IntPtr list = Marshal.AllocHGlobal(1 << 18);
            try
            {
                uint resume = 0;
                bool more = true;
                while (more)
                {
                    uint needed, count;
                    more = !Native.EnumServicesStatusExW(manager, 0, 0x30, 1, list, 1 << 18, out needed, out count, ref resume, null) && Marshal.GetLastWin32Error() == 234;
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr one = IntPtr.Add(list, i * 56);
                        uint process = (uint)Marshal.ReadInt32(one, 44);
                        // The number at the end is only for the logged in user: "cbdhsvc_5f3a1".
                        string name = (Marshal.PtrToStringUni(Marshal.ReadIntPtr(one)) ?? "").Split('_')[0];
                        if (process != 0 && !found.ContainsKey(process)) found[process] = name;
                    }
                    if (count == 0) break;
                }
            }
            finally { Marshal.FreeHGlobal(list); Native.CloseServiceHandle(manager); }
            return found;
        }

        void LookAtFront(Sample sample)
        {
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero) return;
            bool frozen = Native.IsHungAppWindow(window);
            try
            {
                // When an app freezes, Windows puts a copy of its window on top. That copy isn't frozen and belongs to somebody else.
                IntPtr real = Native.HungWindowFromGhostWindow(window);
                if (real != IntPtr.Zero) { window = real; frozen = true; }
            }
            catch (EntryPointNotFoundException) { }
            uint process;
            Native.GetWindowThreadProcessId(window, out process);
            Before who = before.Values.FirstOrDefault(b => b.Id == process);
            string key = who != null ? who.Key : null;
            if (key == null)
            {
                string path = Native.PathOf(process);
                if (path != "") key = names.KeyFor(System.IO.Path.GetFileName(path), null, path);
            }
            sample.Front = key ?? "";
            // The desktop itself and the Start menu aren't "what you were doing".
            if (sample.Front == "explorer" || sample.Front == "searchhost") sample.Front = "";
            sample.Frozen = frozen && sample.Front != "";
        }
    }

    /// <summary>Numbers that Windows counts anyway, the same ones the Task Manager shows.</summary>
    class Counters
    {
        readonly IntPtr query;
        readonly List<IntPtr> counters = new List<IntPtr>();
        IntPtr buffer = IntPtr.Zero;
        uint size;

        public Counters(params string[] paths)
        {
            if (Native.PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            foreach (string path in paths)
            {
                IntPtr counter;
                if (Native.PdhAddEnglishCounterW(query, path, IntPtr.Zero, out counter) != 0) { Log.Write("Not on this PC: " + path); counter = IntPtr.Zero; }
                counters.Add(counter);
            }
        }

        public bool Collect() { return query != IntPtr.Zero && counters.Any(c => c != IntPtr.Zero) && Native.PdhCollectQueryData(query) == 0; }

        public List<KeyValuePair<string, double>> Read(int which)
        {
            var values = new List<KeyValuePair<string, double>>();
            if (counters[which] == IntPtr.Zero) return values;
            uint needed = size, count = 0;
            const uint numbers = 0x200 | 0x8000; // with decimals, and not cut off at 100
            uint result = Native.PdhGetFormattedCounterArrayW(counters[which], numbers, ref needed, ref count, buffer);
            for (int tries = 0; result == 0x800007D2 && tries < 4; tries++)
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                size = needed + 16384;
                buffer = Marshal.AllocHGlobal((int)size);
                needed = size;
                result = Native.PdhGetFormattedCounterArrayW(counters[which], numbers, ref needed, ref count, buffer);
            }
            if (result != 0) return values;
            int step = Marshal.SizeOf(typeof(Native.CounterItem));
            for (int i = 0; i < count; i++)
            {
                var item = (Native.CounterItem)Marshal.PtrToStructure(IntPtr.Add(buffer, i * step), typeof(Native.CounterItem));
                if (item.Status == 0 || item.Status == 1) values.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
            return values;
        }
    }

    /// <summary>Asks the router "are you there?" every two seconds. That stays at home, nothing goes to the internet.</summary>
    class Router
    {
        readonly Ping ping = new Ping();
        volatile bool waiting;
        double? answer;
        DateTime looked, asked;
        System.Net.IPAddress address;
        public static bool Wireless;

        public Router()
        {
            ping.PingCompleted += (s, e) =>
            {
                lock (ping) answer = e.Error == null && !e.Cancelled && e.Reply != null && e.Reply.Status == IPStatus.Success ? e.Reply.RoundtripTime : -1;
                waiting = false;
            };
        }

        /// <summary>The answer to the last question. Then it asks the next one.</summary>
        public double? Ask()
        {
            double? last;
            if (waiting) return (DateTime.UtcNow - asked).TotalSeconds > 2 ? -1 : (double?)null;
            lock (ping) { last = answer; answer = null; }
            if ((DateTime.UtcNow - looked).TotalSeconds > 30) { looked = DateTime.UtcNow; address = Find(); }
            if (address == null) return null;
            asked = DateTime.UtcNow;
            waiting = true;
            try { ping.SendAsync(address, 1500, null); }
            catch (Exception) { waiting = false; }
            return last;
        }

        static System.Net.IPAddress Find()
        {
            try
            {
                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback || card.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var gateway = card.GetIPProperties().GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any));
                    if (gateway == null) continue;
                    Wireless = card.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                    return gateway;
                }
            }
            catch (NetworkInformationException) { }
            return null;
        }
    }
}
