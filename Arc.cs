using System;
using System.Runtime.InteropServices;

namespace WattTray
{
    // IGCL 1.1, Windows x64. Only enumerate and read the matching adapter's counters.
    sealed class Arc : IGpuReader
    {
        const string Dll = "ControlLib.dll";
        [StructLayout(LayoutKind.Sequential)]
        internal struct InitArgs
        {
            public uint Size;
            public byte Version;
            public uint AppVersion, Flags, SupportedVersion;
            public Guid ApplicationId;
        }
        // ctl_device_adapter_properties_t. The unnamed firmware, name and reserved fields
        // remain zeroed. The driver returns the Windows LUID in the caller-owned buffer.
        [StructLayout(LayoutKind.Explicit, Size = 320)]
        internal struct DeviceProperties
        {
            [FieldOffset(0)] public uint Size;
            [FieldOffset(4)] public byte Version;
            [FieldOffset(8)] public IntPtr DeviceId;
            [FieldOffset(16)] public uint IdSize;
            [FieldOffset(20)] public uint Type;
            [FieldOffset(64)] public uint Vendor;
            [FieldOffset(188)] public uint Flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Counter
        {
            public uint Size;
            public byte Version;
            public ulong Value, Timestamp;
            public double Delta(Counter old)
            {
                if (old.Size == 0 || Timestamp <= old.Timestamp || Value < old.Value ||
                    Timestamp - old.Timestamp > 20000000) return double.NaN;
                return (double)(Value - old.Value) / (Timestamp - old.Timestamp);
            }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct TempProperties { public uint Size; public byte Version; public int Type; public double Max; }
        [StructLayout(LayoutKind.Sequential)]
        struct EngineProperties { public uint Size; public byte Version; public int Type; }

        delegate int Enumerate(IntPtr parent, ref uint count, [Out] IntPtr[] items);
        [DllImport(Dll)] static extern int ctlInit(ref InitArgs args, out IntPtr handle);
        [DllImport(Dll)] static extern int ctlClose(IntPtr handle);
        [DllImport(Dll)] static extern int ctlEnumerateDevices(IntPtr api, ref uint count, [Out] IntPtr[] items);
        [DllImport(Dll)] static extern int ctlGetDeviceProperties(IntPtr adapter, ref DeviceProperties props);
        [DllImport(Dll)] static extern int ctlEnumPowerDomains(IntPtr adapter, ref uint count, [Out] IntPtr[] items);
        [DllImport(Dll)] static extern int ctlPowerGetEnergyCounter(IntPtr domain, ref Counter counter);
        [DllImport(Dll)] static extern int ctlEnumTemperatureSensors(IntPtr adapter, ref uint count, [Out] IntPtr[] items);
        [DllImport(Dll)] static extern int ctlTemperatureGetProperties(IntPtr sensor, ref TempProperties props);
        [DllImport(Dll)] static extern int ctlTemperatureGetState(IntPtr sensor, out double degrees);
        [DllImport(Dll)] static extern int ctlEnumEngineGroups(IntPtr adapter, ref uint count, [Out] IntPtr[] items);
        [DllImport(Dll)] static extern int ctlEngineGetProperties(IntPtr group, ref EngineProperties props);
        [DllImport(Dll)] static extern int ctlEngineGetActivity(IntPtr group, ref Counter counter);

        IntPtr api, domain, engine, sensor;
        Counter energy, activity;

        static IntPtr[] Handles(IntPtr parent, Enumerate enumerate)
        {
            uint n = 0;
            if (enumerate(parent, ref n, null) != 0 || n == 0 || n > 128) return Array.Empty<IntPtr>();
            var result = new IntPtr[n];
            if (enumerate(parent, ref n, result) != 0 || n > result.Length) return Array.Empty<IntPtr>();
            if (n < result.Length) Array.Resize(ref result, (int)n);
            return result;
        }

        public unsafe Arc(GraphicsAdapter card)
        {
            var args = new InitArgs { Size = (uint)sizeof(InitArgs), AppVersion = 0x10001, Flags = 1 };
            if (ctlInit(ref args, out api) != 0) throw new InvalidOperationException("IGCL unavailable");
            try
            {
                foreach (var device in Handles(api, ctlEnumerateDevices))
                {
                    ulong luid = 0;
                    var p = new DeviceProperties { Size = (uint)sizeof(DeviceProperties), Version = 2, DeviceId = (IntPtr)(&luid), IdSize = 8 };
                    if (ctlGetDeviceProperties(device, ref p) != 0 || p.Type != 1 || p.Vendor != GraphicsAdapter.IntelId ||
                        (p.Flags & 1) != 0 || luid != card.Luid) continue;

                    foreach (var d in Handles(device, ctlEnumPowerDomains))
                    {
                        var test = new Counter { Size = 24 };
                        if (ctlPowerGetEnergyCounter(d, ref test) == 0) { domain = d; break; }
                    }
                    foreach (var s in Handles(device, ctlEnumTemperatureSensors))
                    {
                        var t = new TempProperties { Size = 24 };
                        if (ctlTemperatureGetProperties(s, ref t) != 0) continue;
                        if (t.Type == 1) { sensor = s; break; }
                        if (t.Type == 0) sensor = s;
                    }
                    foreach (var e in Handles(device, ctlEnumEngineGroups))
                    {
                        var g = new EngineProperties { Size = 12 };
                        if (ctlEngineGetProperties(e, ref g) == 0 && g.Type == 0) { engine = e; break; }
                    }
                    break;
                }
                if (domain == IntPtr.Zero && sensor == IntPtr.Zero) throw new InvalidOperationException("IGCL sensors unavailable");
            }
            catch { Dispose(); throw; }
        }
        public void Read(Sample sample)
        {
            double watts = 0, temperature = 0, utilization = -1;
            var next = new Counter { Size = 24 };
            if (domain != IntPtr.Zero && ctlPowerGetEnergyCounter(domain, ref next) == 0)
            {
                watts = next.Delta(energy); // microjoules / microseconds
                energy = next;
            }
            else energy = default;
            next = new Counter { Size = 24 };
            if (engine != IntPtr.Zero && ctlEngineGetActivity(engine, ref next) == 0)
            {
                utilization = 100 * next.Delta(activity);
                activity = next;
            }
            else activity = default;
            if (sensor != IntPtr.Zero && ctlTemperatureGetState(sensor, out double value) == 0) temperature = value;
            sample.SetGpu(watts, temperature, utilization, "Intel IGCL");
        }
        public void Dispose()
        {
            if (api != IntPtr.Zero) { ctlClose(api); api = IntPtr.Zero; }
        }
    }
}
