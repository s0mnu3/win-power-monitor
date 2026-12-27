using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WattTray
{
    internal static class Host
    {
        public static readonly string Cpu = Read(@"CentralProcessor\0", "ProcessorNameString").Replace(" Processor", "").Trim();
        public static readonly string Board = Read("BIOS", "BaseBoardManufacturer") + " " + Read("BIOS", "BaseBoardProduct");
        static string Read(string path, string name) =>
            (string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\" + path, name, "") ?? "";
        public static readonly bool Admin = new System.Security.Principal.WindowsPrincipal(
            System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        [DllImport("kernel32")] static extern bool QueryUnbiasedInterruptTime(out long time);
        [DllImport("kernel32")] static extern long GetTickCount64();
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        public static double Ticks => GetTickCount64() / 1000.0;
        public static double Awake => QueryUnbiasedInterruptTime(out long t) ? t / 1e7 : Ticks;
        public static bool FullscreenGame
        {
            get { try { return SHQueryUserNotificationState(out int s) == 0 && s == 3; } catch { return false; } }
        }
    }

    // x64 PDH_FMT_COUNTERVALUE_ITEM_W consists of a pointer, status, padding and a double.
    sealed unsafe class Meters : IDisposable
    {
        [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(IntPtr source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        IntPtr query, cpu, gpu, buffer;
        uint size;
        public readonly Dictionary<int, double> Usage = new Dictionary<int, double>();
        public double Package, Cores;
        public bool GpuAvailable;
        public Meters(bool apps)
        {
            if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) != 0) return;
            PdhAddEnglishCounterW(query, @"\Energy Meter(*)\Power", IntPtr.Zero, out cpu);
            if (apps) PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
        }
        public void Read()
        {
            Package = Cores = 0; Usage.Clear(); GpuAvailable = false;
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0) return;
            ReadArray(cpu, false);
            if (gpu != IntPtr.Zero) GpuAvailable = ReadArray(gpu, true);
        }
        bool ReadArray(IntPtr counter, bool engines)
        {
            if (counter == IntPtr.Zero) return false;
            uint n = size;
            uint rc = PdhGetFormattedCounterArrayW(counter, 0x200, ref n, out uint count, buffer);
            if (rc == 0x800007D2 && n > 0 && n < 64 * 1024 * 1024)
            {
                size = n + 4096;
                Marshal.FreeHGlobal(buffer); buffer = Marshal.AllocHGlobal((int)size);
                n = size; rc = PdhGetFormattedCounterArrayW(counter, 0x200, ref n, out count, buffer);
            }
            if (rc != 0) return false;
            for (int i = 0; i < count; i++)
            {
                byte* p = (byte*)buffer + i * 24;
                if (*(uint*)(p + 8) > 1) continue;
                double value = *(double*)(p + 16);
                if (!(value > 0 && value < 1e7)) continue;
                char* key = *(char**)p;
                if (engines)
                {
                    if (key[0] != 'p' || key[1] != 'i' || key[2] != 'd' || key[3] != '_') continue;
                    int id = 0;
                    for (int j = 4; key[j] >= '0' && key[j] <= '9'; j++) id = id * 10 + key[j] - '0';
                    Usage.TryGetValue(id, out double prev);
                    Usage[id] = prev + value;
                }
                else
                {
                    string name = new string(key);
                    if (!name.StartsWith("RAPL_Package", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)) Package += value / 1000;
                    if (name.EndsWith("_CORE", StringComparison.OrdinalIgnoreCase)) Cores += value / 1000;
                }
            }
            return true;
        }
        public void Dispose() { if (query != IntPtr.Zero) PdhCloseQuery(query); Marshal.FreeHGlobal(buffer); }
    }

    internal struct GpuFan
    {
        public int Index, Rpm, Percent;
    }

    sealed class Nvidia : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FanSpeedInfo { public uint Version, Fan, Speed; }
        [StructLayout(LayoutKind.Sequential)]
        struct Utilization { public uint Gpu, Memory; }
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr dev, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr dev, uint sensor, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr dev, out Utilization util);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr dev, System.Text.StringBuilder sb, int size);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetNumFans(IntPtr dev, out uint count);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed(IntPtr dev, out uint speed);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr dev, uint fan, out uint speed);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr dev, ref FanSpeedInfo info);
        bool init, canCount = true, canSpeedV2 = true, canSpeed = true, canRpm = true, canUtil = true;
        IntPtr device;
        double retry;
        public string Name = "GPU";
        public double Power, Temp;
        public int Util = -1;
        public GpuFan[] Fans = Array.Empty<GpuFan>();
        public void Read()
        {
            Power = Temp = 0; Util = -1; Fans = Array.Empty<GpuFan>();
            if (device == IntPtr.Zero && Host.Ticks < retry) return;
            try
            {
                if (device == IntPtr.Zero)
                {
                    retry = Host.Ticks + 60;
                    if (!init) init = nvmlInit_v2() == 0;
                    if (!init || nvmlDeviceGetHandleByIndex_v2(0, out device) != 0) return;
                    var text = new System.Text.StringBuilder(128);
                    if (nvmlDeviceGetName(device, text, text.Capacity) == 0) Name = text.ToString();
                }
                if (nvmlDeviceGetTemperature(device, 0, out uint t) == 0) Temp = t;
                if (nvmlDeviceGetPowerUsage(device, out uint mw) == 0) Power = mw / 1000.0;
                else { Dispose(); return; }
                if (canUtil)
                {
                    try { if (nvmlDeviceGetUtilizationRates(device, out Utilization u) == 0 && u.Gpu <= 100) Util = (int)u.Gpu; }
                    catch (EntryPointNotFoundException) { canUtil = false; }
                }
                ReadFans();
            }
            catch (ExternalException) { Dispose(); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { Dispose(); }
        }
        void ReadFans()
        {
            uint count = 0;
            if (canCount)
            {
                try { if (nvmlDeviceGetNumFans(device, out count) != 0) count = 0; }
                catch (EntryPointNotFoundException) { canCount = false; }
            }
            if (count == 0)
            {
                if (!canSpeed) return;
                try
                {
                    if (nvmlDeviceGetFanSpeed(device, out uint pct) == 0 && pct <= 100)
                        Fans = new[] { new GpuFan { Index = 0, Percent = (int)pct, Rpm = ReadRpm(0) } };
                }
                catch (EntryPointNotFoundException) { canSpeed = false; }
                return;
            }
            count = Math.Min(count, 6);
            var list = new List<GpuFan>((int)count);
            for (uint i = 0; i < count; i++)
            {
                int pct = -1;
                if (canSpeedV2)
                {
                    try { if (nvmlDeviceGetFanSpeed_v2(device, i, out uint s) == 0 && s <= 100) pct = (int)s; }
                    catch (EntryPointNotFoundException) { canSpeedV2 = false; }
                }
                if (pct < 0 && i == 0 && canSpeed)
                {
                    try { if (nvmlDeviceGetFanSpeed(device, out uint s) == 0 && s <= 100) pct = (int)s; }
                    catch (EntryPointNotFoundException) { canSpeed = false; }
                }
                int rpm = ReadRpm(i);
                if (pct >= 0 || rpm >= 0) list.Add(new GpuFan { Index = (int)i, Percent = pct, Rpm = rpm });
            }
            Fans = list.ToArray();
        }
        int ReadRpm(uint fan)
        {
            if (!canRpm) return -1;
            try
            {
                var info = new FanSpeedInfo { Version = (uint)(Marshal.SizeOf(typeof(FanSpeedInfo)) | (1 << 24)), Fan = fan };
                if (nvmlDeviceGetFanSpeedRPM(device, ref info) == 0 && info.Speed <= 30000) return (int)info.Speed;
            }
            catch (EntryPointNotFoundException) { canRpm = false; }
            return -1;
        }
        public void Dispose() { if (init) nvmlShutdown(); device = IntPtr.Zero; init = false; }
    }

    internal sealed class Share
    {
        public double Cpu, Gpu;
        public double Sum => Cpu + Gpu;
    }

    // One system-wide snapshot, no per-process handles or executable paths.
    sealed unsafe class Processes : IDisposable
    {
        [DllImport("ntdll")] static extern int NtQuerySystemInformation(int type, IntPtr data, int length, out int needed);
        struct Record { public long Born, Time; public string Name; }
        Dictionary<int, Record> previous = new Dictionary<int, Record>(), next = new Dictionary<int, Record>();
        IntPtr buffer;
        int capacity;
        public double Busy;
        public bool Conflict;
        public Dictionary<string, Share> Read(Meters meters, bool apps)
        {
            var shares = new Dictionary<string, Share>(StringComparer.OrdinalIgnoreCase);
            int result;
            while ((result = NtQuerySystemInformation(5, buffer, capacity, out int needed)) == unchecked((int)0xC0000004))
            {
                if (needed <= 0 || needed > 128 * 1024 * 1024) throw new InvalidOperationException("进程列表过大");
                capacity = needed + 131072;
                Marshal.FreeHGlobal(buffer); buffer = Marshal.AllocHGlobal(capacity);
            }
            if (result != 0) throw new InvalidOperationException("无法读取进程计时");
            next.Clear(); Conflict = false;
            long idle = 0, work = 0;
            // SYSTEM_PROCESS_INFORMATION x64: CreateTime, UserTime, KernelTime, UNICODE_STRING, PID.
            for (byte* p = (byte*)buffer; ; p += *(uint*)p)
            {
                long born = *(long*)(p + 32), time = *(long*)(p + 40) + *(long*)(p + 48);
                int id = *(int*)(p + 80);
                bool known = previous.TryGetValue(id, out Record last) && last.Born == born;
                string name = known ? last.Name : (*(ushort*)(p + 56) == 0 ? "System" : new string(*(char**)(p + 64), 0, *(ushort*)(p + 56) / 2));
                next[id] = new Record { Born = born, Time = time, Name = name };
                if (name.Equals("FanControl.exe", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("SpeedFan.exe", StringComparison.OrdinalIgnoreCase)) Conflict = true;
                long delta = known ? Math.Max(0, time - last.Time) : 0;
                if (id == 0) idle += delta;
                else
                {
                    work += delta;
                    meters.Usage.TryGetValue(id, out double engine);
                    if (apps && (delta > 0 || engine > 0))
                    {
                        if (!shares.TryGetValue(name, out Share item)) shares[name] = item = new Share();
                        item.Cpu += delta; item.Gpu += engine;
                    }
                }
                if (*(uint*)p == 0) break;
            }
            var temp = previous; previous = next; next = temp;
            Busy = work / (double)Math.Max(1, work + idle);
            return shares;
        }
        public static void Allocate(Dictionary<string, Share> items, double cpu, double gpu)
        {
            double cpuTotal = 0, gpuTotal = 0;
            foreach (var s in items.Values) { cpuTotal += s.Cpu; gpuTotal += s.Gpu; }
            foreach (var s in items.Values)
            {
                s.Cpu = cpuTotal > 0 ? cpu * s.Cpu / cpuTotal : 0;
                s.Gpu = gpuTotal > 0 ? gpu * s.Gpu / gpuTotal : 0;
            }
        }
        public void Dispose() => Marshal.FreeHGlobal(buffer);
    }
}
