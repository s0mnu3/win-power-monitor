using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WattTray
{
    internal static class Host
    {
        public static readonly string Cpu = Read(@"CentralProcessor\0", "ProcessorNameString").Replace(" Processor", "").Trim();
        public static readonly string Board = ReadBoard();
        public static readonly bool HasBattery = DetectBattery();
        public static readonly int ChassisType = ReadChassisType();
        public static readonly bool DetectedLaptop = ClassifyLaptop(ChassisType, HasBattery);
        public static string DetectedDeviceName => L.T(DetectedLaptop ? "笔记本" : "台式机");
        public static string DisplayBoard => Board == "未知主板" ? L.T("未知主板") : Board;
        public static readonly GraphicsInventory Graphics = new GraphicsInventory();
        public static string IntegratedGpu => Graphics.Integrated;
        public static bool HasIntegratedGpu => !string.IsNullOrEmpty(IntegratedGpu);

        static Host()
        {
            InspectGpus();
        }

        static string Read(string path, string name) =>
            (string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\" + path, name, "") ?? "";

        static bool InvalidBoardText(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return true;
            string t = s.Trim();
            return t.Equals("INVALID", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("Default string", StringComparison.OrdinalIgnoreCase) ||
                   t.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                   t.IndexOf("To be filled", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string ReadBoard()
        {
            string mfg = Read("BIOS", "BaseBoardManufacturer").Trim();
            string prod = Read("BIOS", "BaseBoardProduct").Trim();
            if (InvalidBoardText(prod))
            {
                string sysMfg = Read("BIOS", "SystemManufacturer").Trim();
                string sysProd = Read("BIOS", "SystemProductName").Trim();
                if (!InvalidBoardText(sysProd))
                {
                    if (!InvalidBoardText(sysMfg)) mfg = sysMfg;
                    prod = sysProd;
                }
            }
            if (InvalidBoardText(mfg)) mfg = "";
            if (InvalidBoardText(prod)) prod = "";
            string joined = (mfg + " " + prod).Trim();
            return joined.Length > 0 ? joined : "未知主板";
        }

        static bool DetectBattery()
        {
            try
            {
                var status = SystemInformation.PowerStatus.BatteryChargeStatus;
                return status != BatteryChargeStatus.Unknown && (status & BatteryChargeStatus.NoSystemBattery) == 0;
            }
            catch { return false; }
        }

        // Windows SYSTEM_BATTERY_STATE. Rate is signed mW even though the native field is a DWORD.
        [StructLayout(LayoutKind.Sequential, Size = 32)]
        struct BatteryState
        {
            public byte Ac, Present, Charging, Discharging;
            public uint Spare, MaxCapacity, Remaining;
            public int Rate;
        }
        [DllImport("powrprof.dll")]
        static extern uint CallNtPowerInformation(int level, IntPtr input, int inputLength, out BatteryState output, int outputLength);

        public static void ReadSupply(Sample sample)
        {
            var status = SystemInformation.PowerStatus;
            sample.Line = status.PowerLineStatus;
            var flags = status.BatteryChargeStatus;
            if (flags == BatteryChargeStatus.Unknown || (flags & BatteryChargeStatus.NoSystemBattery) != 0) return;
            sample.Charging = (flags & BatteryChargeStatus.Charging) != 0;
            float fraction = status.BatteryLifePercent;
            if (fraction >= 0 && fraction <= 1) sample.BatteryPercent = (int)Math.Round(fraction * 100);
            if (CallNtPowerInformation(5, IntPtr.Zero, 0, out var state, Marshal.SizeOf<BatteryState>()) == 0 &&
                state.Present != 0 && state.Rate > -1000000 && state.Rate < 1000000 &&
                ((state.Discharging != 0 && state.Rate < 0) || (state.Charging != 0 && state.Rate > 0)))
                sample.BatteryRate = state.Rate / 1000.0;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint GetSystemFirmwareTable(uint signature, uint tableId, byte[] buffer, uint size);

        static int ReadChassisType()
        {
            try
            {
                const uint rsmb = 0x52534D42; // 'RSMB'
                uint len = GetSystemFirmwareTable(rsmb, 0, null, 0);
                if (len < 16 || len > 1024 * 1024) return 0;
                var data = new byte[len];
                if (GetSystemFirmwareTable(rsmb, 0, data, len) != len) return 0;
                int i = 8; // RawSMBIOSData header
                while (i + 4 <= data.Length)
                {
                    byte type = data[i], size = data[i + 1];
                    if (size < 4 || i + size > data.Length) break;
                    if (type == 3 && size > 5) return data[i + 5] & 0x7F;
                    if (type == 127) break;
                    i += size;
                    while (i + 1 < data.Length && !(data[i] == 0 && data[i + 1] == 0)) i++;
                    i += 2;
                }
            }
            catch { }
            return 0;
        }

        internal static bool ClassifyLaptop(int chassis, bool hasBattery)
        {
            switch (chassis)
            {
                case 8: case 9: case 10: case 11: case 14: case 30: case 31: case 32:
                    return true;
                case 3: case 4: case 5: case 6: case 7: case 13: case 15: case 24: case 35: case 36:
                    return false;
                default:
                    return hasBattery;
            }
        }

        [DllImport("dxgi.dll")]
        static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DxgiAdapterDesc1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public uint LuidLow;
            public int LuidHigh;
            public uint Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnumAdapters1Fn(IntPtr factory, uint index, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetDesc1Fn(IntPtr adapter, out DxgiAdapterDesc1 desc);

        [DllImport("dxcore.dll")]
        static extern int DXCoreCreateAdapterFactory(ref Guid riid, out IntPtr factory);
        delegate int GetByLuid(IntPtr factory, ref ulong luid, ref Guid iid, out IntPtr adapter);
        delegate int GetProperty(IntPtr adapter, int key, UIntPtr length, out byte result);
        static bool? IntegratedFlag(ulong luid)
        {
            // DXCore IsIntegrated is independent of the display connection and reserved VRAM.
            IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero;
            try
            {
                var fid = new Guid("78ee5945-c36e-4b13-a669-005dd11c0f06");
                var aid = new Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");
                if (DXCoreCreateAdapterFactory(ref fid, out factory) == 0 &&
                    NativeSlot.Get<GetByLuid>(factory, 4)(factory, ref luid, ref aid, out adapter) == 0 &&
                    NativeSlot.Get<GetProperty>(adapter, 6)(adapter, 12, (UIntPtr)1, out byte flag) == 0)
                    return flag != 0;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (adapter != IntPtr.Zero) Marshal.Release(adapter);
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }
            return null;
        }

        static unsafe void InspectGpus()
        {
            IntPtr factory = IntPtr.Zero;
            try
            {
                var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
                if (CreateDXGIFactory1(ref iid, out factory) != 0 || factory == IntPtr.Zero) return;
                IntPtr* fv = *(IntPtr**)factory;
                var enumAdapters = Marshal.GetDelegateForFunctionPointer<EnumAdapters1Fn>(fv[12]);
                for (uint i = 0; i < 16; i++)
                {
                    if (enumAdapters(factory, i, out IntPtr adapter) != 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        IntPtr* av = *(IntPtr**)adapter;
                        var getDesc = Marshal.GetDelegateForFunctionPointer<GetDesc1Fn>(av[10]);
                        if (getDesc(adapter, out var desc) != 0) continue;
                        if ((desc.Flags & 2) != 0 || desc.VendorId == 0x1414) continue; // Software / Microsoft Basic
                        string name = (desc.Description ?? "").Trim();
                        if (name.Length == 0) continue;
                        ulong luid = ((ulong)(uint)desc.LuidHigh << 32) | desc.LuidLow;
                        bool? integrated = IntegratedFlag(luid);
                        Graphics.Add(new GraphicsAdapter(name, desc.VendorId, desc.DeviceId, luid),
                            integrated ?? IsIntegratedAdapter(desc.VendorId, name, desc.DedicatedVideoMemory.ToUInt64()));
                    }
                    finally { Marshal.Release(adapter); }
                }
            }
            catch { }
            finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
        }

        internal static bool IsIntegratedAdapter(uint vendorId, string name, ulong dedicatedVramBytes)
        {
            if (vendorId == 0x10DE) return false;
            const ulong twoGiB = 2UL * 1024 * 1024 * 1024;
            if (vendorId == 0x8086)
            {
                string clean = name.Replace("(TM)", "").Replace("(tm)", "");
                return clean.IndexOf("Arc A", StringComparison.OrdinalIgnoreCase) < 0 &&
                       clean.IndexOf("Arc B", StringComparison.OrdinalIgnoreCase) < 0 &&
                       clean.IndexOf("Arc Pro", StringComparison.OrdinalIgnoreCase) < 0 &&
                       clean.IndexOf("Iris Xe MAX", StringComparison.OrdinalIgnoreCase) < 0;
            }
            if (vendorId == 0x1002)
            {
                bool discreteName = name.IndexOf("RX ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("PRO W", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("Radeon VII", StringComparison.OrdinalIgnoreCase) >= 0;
                if (discreteName) return false;
                return dedicatedVramBytes < twoGiB ||
                    System.Text.RegularExpressions.Regex.IsMatch(name, @"Radeon(?:\(TM\))?\s+(?:Graphics|[6789]\d\dM\b|Vega\b)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            return dedicatedVramBytes < 512UL * 1024 * 1024;
        }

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
        readonly string gpuLuidFilter;
        public readonly Dictionary<int, double> Usage = new Dictionary<int, double>();
        public double Package, Cores;
        public bool GpuAvailable;
        public Meters(bool apps, string gpuLuidFilter = null)
        {
            this.gpuLuidFilter = string.IsNullOrWhiteSpace(gpuLuidFilter) ? null : gpuLuidFilter;
            if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) != 0) return;
            PdhAddEnglishCounterW(query, @"\Energy Meter(*)\Power", IntPtr.Zero, out cpu);
            if (apps) PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
        }
        internal static bool MatchesGpuLuid(string instance, string luidFilter)
        {
            if (string.IsNullOrEmpty(luidFilter)) return true;
            if (string.IsNullOrEmpty(instance)) return false;
            return instance.IndexOf(luidFilter, StringComparison.OrdinalIgnoreCase) >= 0;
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
                    if (gpuLuidFilter != null)
                    {
                        string inst = new string(key);
                        if (!MatchesGpuLuid(inst, gpuLuidFilter)) continue;
                    }
                    int id = 0;
                    for (int j = 4; key[j] >= '0' && key[j] <= '9'; j++) id = id * 10 + key[j] - '0';
                    Usage.TryGetValue(id, out double prev);
                    Usage[id] = prev + value;
                }
                else
                {
                    string name = new string(key);
                    AddCpuMeter(name, value);
                }
            }
            return true;
        }
        internal void AddCpuMeter(string name, double milliwatts)
        {
            if (!name.StartsWith("RAPL_Package", StringComparison.OrdinalIgnoreCase)) return;
            // A core, graphics or DRAM domain is not a second package.
            int suffix = name.LastIndexOf('#');
            if (suffix > 0 && uint.TryParse(name.Substring(suffix + 1), out _)) name = name.Substring(0, suffix);
            if (name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)) Package += milliwatts / 1000;
            if (name.EndsWith("_CORE", StringComparison.OrdinalIgnoreCase)) Cores += milliwatts / 1000;
        }
        public void Dispose() { if (query != IntPtr.Zero) PdhCloseQuery(query); Marshal.FreeHGlobal(buffer); }
    }

    internal struct GpuFan
    {
        public int Index, Rpm, Percent;
    }

    sealed class Nvidia : IGpuReader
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
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetNumFans(IntPtr dev, out uint count);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed(IntPtr dev, out uint speed);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr dev, uint fan, out uint speed);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr dev, ref FanSpeedInfo info);
        bool init, canCount = true, canSpeedV2 = true, canSpeed = true, canRpm = true, canUtil = true;
        IntPtr device;
        double retry;
        public double Power, Temp;
        public int Util = -1;
        public bool Online;
        public GpuFan[] Fans = Array.Empty<GpuFan>();
        public void Read(Sample sample)
        {
            ReadDevice();
            if (Online)
            {
                sample.SetGpu(Power, Temp, Util, "NVML");
                sample.GpuFans = Fans;
            }
        }
        void ReadDevice()
        {
            Power = Temp = 0; Util = -1; Online = false; Fans = Array.Empty<GpuFan>();
            if (device == IntPtr.Zero && Host.Ticks < retry) return;
            try
            {
                if (device == IntPtr.Zero)
                {
                    retry = Host.Ticks + 60;
                    if (!init) init = nvmlInit_v2() == 0;
                    if (!init || nvmlDeviceGetHandleByIndex_v2(0, out device) != 0) return;
                }
                if (nvmlDeviceGetTemperature(device, 0, out uint t) == 0) Temp = t;
                if (nvmlDeviceGetPowerUsage(device, out uint mw) == 0) { Power = mw / 1000.0; Online = true; }
                else { Dispose(); return; }
                if (canUtil)
                {
                    try { if (nvmlDeviceGetUtilizationRates(device, out Utilization u) == 0 && u.Gpu <= 100) Util = (int)u.Gpu; }
                    catch (EntryPointNotFoundException) { canUtil = false; }
                }
                ReadFans();
            }
            catch (ExternalException) { Dispose(); }
            catch (DllNotFoundException) { retry = Host.Ticks + 300; }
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
        public void Dispose() { if (init) nvmlShutdown(); device = IntPtr.Zero; init = false; Online = false; }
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
                if (needed <= 0 || needed > 128 * 1024 * 1024) throw new InvalidOperationException(L.T("进程列表过大"));
                capacity = needed + 131072;
                Marshal.FreeHGlobal(buffer); buffer = Marshal.AllocHGlobal(capacity);
            }
            if (result != 0) throw new InvalidOperationException(L.T("无法读取进程计时"));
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
