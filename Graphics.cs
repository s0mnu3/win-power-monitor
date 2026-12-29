using System;
using System.Runtime.InteropServices;

namespace WattTray
{
    static class NativeSlot
    {
        public static T Get<T>(IntPtr instance, int slot) where T : Delegate
        {
            if (instance == IntPtr.Zero) throw new InvalidOperationException("Missing native interface");
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));
        }
    }

    sealed class GraphicsAdapter
    {
        public const uint NvidiaId = 0x10DE, AmdId = 0x1002, IntelId = 0x8086;
        public readonly string Name;
        public readonly uint Vendor, Device;
        public readonly ulong Luid;
        public string EngineId => $"luid_0x{Luid >> 32:X8}_0x{(uint)Luid:X8}";
        public GraphicsAdapter(string name, uint vendor, uint device, ulong luid)
        {
            Name = name; Vendor = vendor; Device = device; Luid = luid;
        }
    }

    sealed class GraphicsInventory
    {
        public string Integrated { get; private set; } = "";
        public GraphicsAdapter Selected { get; private set; }
        public int DiscreteCount { get; private set; }
        public void Add(GraphicsAdapter adapter, bool integrated)
        {
            if (integrated)
            {
                if (Integrated.Length == 0) Integrated = adapter.Name;
                return;
            }
            DiscreteCount++;
            // Preserve the existing NVML preference if several discrete cards are installed.
            if (Selected == null || (Selected.Vendor != GraphicsAdapter.NvidiaId && adapter.Vendor == GraphicsAdapter.NvidiaId))
                Selected = adapter;
        }
    }

    // Ask Windows for the last reported device state before calling a vendor driver.
    // An unknown state must never be taken as evidence that the card is asleep.
    sealed class AdapterPower
    {
        const int PresentPci = 0x101, PowerData = 0x1F;
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out uint length, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] names, uint length, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint node, string name, int flags);
        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_DevNode_Registry_PropertyW(uint node, int property, out uint type, [Out] uint[] data, ref uint size, int flags);

        readonly uint node;
        readonly uint[] data = new uint[32];
        public AdapterPower(GraphicsAdapter card)
        {
            if (CM_Get_Device_ID_List_SizeW(out uint size, "PCI", PresentPci) != 0 || size < 2 || size > 1048576) return;
            var ids = new char[size];
            if (CM_Get_Device_ID_ListW("PCI", ids, size, PresentPci) != 0) return;
            string prefix = $@"PCI\VEN_{card.Vendor:X4}&DEV_{card.Device:X4}&";
            string match = null;
            foreach (string id in new string(ids).Split('\0'))
            {
                if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) return;
                match = id;
            }
            if (match != null && CM_Locate_DevNodeW(out uint value, match, 0) == 0) node = value;
        }
        public bool Sleeping()
        {
            uint bytes = (uint)data.Length * 4;
            return node != 0 && CM_Get_DevNode_Registry_PropertyW(node, PowerData, out uint type, data, ref bytes, 0) == 0 &&
                type == 3 && bytes >= 8 && data[0] >= 8 && data[1] == 4; // CM_POWER_DATA, PowerDeviceD3
        }
    }

    interface IGpuReader : IDisposable
    {
        void Read(Sample sample);
    }

    sealed class GpuMonitor : IDisposable
    {
        readonly GraphicsInventory graphics;
        readonly GraphicsAdapter card;
        readonly Func<bool> sleeping;
        readonly Func<GraphicsAdapter, IGpuReader> open;
        IGpuReader reader;
        double retry;
        public GpuMonitor(GraphicsInventory graphics, Func<bool> isSleeping = null, Func<GraphicsAdapter, IGpuReader> create = null)
        {
            this.graphics = graphics;
            card = graphics.Selected;
            open = create ?? Open;
            if (card != null) sleeping = isSleeping ?? new AdapterPower(card).Sleeping;
        }
        static IGpuReader Open(GraphicsAdapter adapter)
        {
            switch (adapter.Vendor)
            {
                case GraphicsAdapter.NvidiaId: return new Nvidia();
                case GraphicsAdapter.AmdId: return new Radeon(adapter);
                case GraphicsAdapter.IntelId: return new Arc(adapter);
                default: throw new InvalidOperationException("Unsupported GPU");
            }
        }
        public void Read(Sample s)
        {
            s.IdentifyGpu(graphics);
            if (card == null) return;
            if (sleeping())
            {
                s.GpuSleeping = true;
                s.GpuSource = L.T("独显休眠 · 暂停轮询");
                Dispose();
                retry = 0;
                return;
            }
            if (Host.Ticks < retry) return;
            try
            {
                if (reader == null) reader = open(card);
                reader.Read(s);
            }
            catch (Exception ex) when (ex is ExternalException || ex is DllNotFoundException ||
                ex is EntryPointNotFoundException || ex is BadImageFormatException || ex is InvalidOperationException)
            {
                Dispose();
                retry = Host.Ticks + 60;
                s.Gpu = s.GpuTemp = 0; s.GpuUtil = -1;
                s.GpuSource = L.T("驱动未提供可用读数");
            }
        }
        public void Dispose()
        {
            var old = reader;
            reader = null;
            try { old?.Dispose(); }
            catch (Exception e) when (e is ExternalException || e is EntryPointNotFoundException)
            {
                EventLog.Note("显卡驱动释放失败 " + e.GetType().Name);
            }
        }
    }
}
