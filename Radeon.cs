using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace WattTray
{
    // Read-only ADLX 1.0 C ABI. SDK/Include/{ISystem,IPerformanceMonitoring}.h.
    // No tracking session, polling thread or tuning service is started.
    sealed class Radeon : IGpuReader
    {
        const string Dll = "amdadlx64.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int ADLXInitialize(ulong version, out IntPtr system);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int ADLXInitialize2(ulong version, out IntPtr system, out IntPtr mapping);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int ADLXTerminate();

        delegate int ObjectFn(IntPtr self, out IntPtr result);
        delegate int IntFn(IntPtr self, out int value);
        delegate int DoubleFn(IntPtr self, out double value);
        delegate int CountFn(IntPtr self);
        delegate int AtFn(IntPtr self, int index, out IntPtr gpu);
        delegate int MetricsFn(IntPtr self, IntPtr gpu, out IntPtr metrics);
        bool initialized;
        IntPtr gpu, service;

        static void Release(ref IntPtr p)
        {
            if (p != IntPtr.Zero) NativeSlot.Get<CountFn>(p, 1)(p);
            p = IntPtr.Zero;
        }
        internal static bool DeviceMatches(string text, uint device)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text.Substring(2);
            return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint id) && id == device;
        }
        public Radeon(GraphicsAdapter card)
        {
            // Both root interfaces belong to the runtime. Prefer the v2 initializer
            // when exported, otherwise request the original v1.0.5.30 contract.
            IntPtr system;
            int status;
            try { status = ADLXInitialize2((2UL << 48) | 125, out system, out _); }
            catch (EntryPointNotFoundException) { status = -1; system = IntPtr.Zero; }
            if (status != 0 && ADLXInitialize((1UL << 48) | (5UL << 16) | 30, out system) != 0)
                throw new InvalidOperationException("ADLX unavailable");
            initialized = true;
            IntPtr list = IntPtr.Zero;
            try
            {
                if (NativeSlot.Get<ObjectFn>(system, 1)(system, out list) != 0)
                    throw new InvalidOperationException("ADLX GetGPUs");
                int count = NativeSlot.Get<CountFn>(list, 3)(list);
                for (int i = 0; i < count && i < 32; ++i)
                {
                    if (NativeSlot.Get<AtFn>(list, 11)(list, i, out IntPtr item) != 0 || item == IntPtr.Zero) continue;
                    try
                    {
                        // IADLXGPU::Type, DeviceId. Never substitute an APU's GPU.
                        if (NativeSlot.Get<IntFn>(item, 5)(item, out int kind) != 0 || kind != 2 ||
                            NativeSlot.Get<ObjectFn>(item, 14)(item, out IntPtr id) != 0 ||
                            !DeviceMatches(Marshal.PtrToStringAnsi(id), card.Device)) continue;
                        if (gpu != IntPtr.Zero) throw new InvalidOperationException("Ambiguous Radeon device");
                        gpu = item;
                        item = IntPtr.Zero;
                    }
                    finally { Release(ref item); }
                }
                if (gpu == IntPtr.Zero || NativeSlot.Get<ObjectFn>(system, 9)(system, out service) != 0)
                    throw new InvalidOperationException("ADLX monitoring unavailable");
            }
            catch
            {
                Release(ref list);
                Dispose();
                throw;
            }
            finally { Release(ref list); }
        }

        static double Metric(IntPtr metrics, int slot) =>
            NativeSlot.Get<DoubleFn>(metrics, slot)(metrics, out double result) == 0 ? result : double.NaN;

        public void Read(Sample sample)
        {
            if (NativeSlot.Get<MetricsFn>(service, 18)(service, gpu, out IntPtr metrics) != 0 || metrics == IntPtr.Zero)
                throw new InvalidOperationException("ADLX GetCurrentGPUMetrics");
            try
            {
                double board = Metric(metrics, 10);
                bool boardValid = Sample.ValidPower(board);
                sample.SetGpu(boardValid ? board : Metric(metrics, 9), Metric(metrics, 7), Metric(metrics, 4),
                    L.T(boardValid ? "ADLX · 整卡" : "ADLX · GPU"));
            }
            finally { Release(ref metrics); }
        }
        public void Dispose()
        {
            Release(ref service);
            Release(ref gpu);
            if (initialized) { initialized = false; ADLXTerminate(); }
        }
    }
}
