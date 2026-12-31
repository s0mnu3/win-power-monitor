using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace WattTray
{
    sealed partial class FanHub
    {
        // No hardware is opened. A missing control simulates a failed SetDefault.
        internal static bool TestRestoreFailure()
        {
            using (var hub = new FanHub())
            {
                var plan = new FanPlan { Manual = true, Fixed = 0 };
                hub.channels.Add("test", new Channel { Key = "test", Plan = plan, Target = 0 });
                hub.pausedPlans.Add("test", plan);
                hub.GamePaused = hub.Active = true;
                hub.Restore("test", true);
                hub.Scan();
                hub.Snapshot(out string message);
                return hub.RestoreFailed && message.Contains("失败") && !hub.Active && !hub.GamePaused &&
                    hub.pausedPlans.Count == 0 && !hub.requested && hub.failedRestores.Contains("test");
            }
        }
    }

    static class Checks
    {
        sealed class TestGpu : IGpuReader
        {
            public int Reads, Closes;
            public void Read(Sample s) { Reads++; s.SetGpu(40, 52, 50, "test"); }
            public void Dispose() { Closes++; }
        }

        static void CheckAdapters(History store, Options settings, GraphicsAdapter[] discrete)
        {
            const ulong fourGiB = 4UL << 30;
            Assert(Host.IsIntegratedAdapter(0x1002, "AMD Radeon(TM) Graphics", fourGiB) &&
                Host.IsIntegratedAdapter(0x1002, "AMD Radeon 780M Graphics", fourGiB) &&
                !Host.IsIntegratedAdapter(0x1002, "AMD Radeon RX 7800 XT", fourGiB), "large UMA allocations do not turn an APU into a discrete card");
            Assert(!Host.IsIntegratedAdapter(0x8086, "Intel(R) Arc(TM) B580 Graphics", fourGiB) &&
                Host.IsIntegratedAdapter(0x8086, "Intel(R) Arc(TM) 140V GPU", fourGiB), "Arc discrete versus integrated fallback");
            Assert(Engine.IntervalSeconds(false, false, false) == 10 && Engine.IntervalSeconds(false, false, true) == 15 &&
                Engine.IntervalSeconds(false, true, true) == 3 && Engine.IntervalSeconds(true, true, true) == 2 &&
                Engine.IntervalSeconds(true, false, false) == 2, "fan, panel, background and battery sampling priorities");
            Assert(Dashboard.SampleWeight(15.1) == 15.1 && Dashboard.SampleWeight(30) == 0, "battery jitter accepted and long chart gaps excluded");
            Assert(Marshal.SizeOf<Arc.InitArgs>() == 36 && Marshal.SizeOf<Arc.Counter>() == 24 &&
                Marshal.SizeOf<Arc.DeviceProperties>() == 320 && Marshal.OffsetOf<Arc.Counter>("Value").ToInt32() == 8, "IGCL Windows x64 layouts");
            var before = new Arc.Counter { Size = 24, Value = 20000000, Timestamp = 1000000 };
            var after = new Arc.Counter { Size = 24, Value = 620000000, Timestamp = 16000000 };
            Assert(after.Delta(before) == 40 && double.IsNaN(before.Delta(after)) && double.IsNaN(after.Delta(default)), "IGCL delta in watts, counter reset and warmup");
            Assert(Radeon.DeviceMatches("0x73BF", 0x73bf) && Radeon.DeviceMatches("73bf", 0x73bf) &&
                !Radeon.DeviceMatches("164e", 0x73bf), "ADLX PCI device selection");
            using (var meters = new Meters(false))
            {
                meters.AddCpuMeter("RAPL_Package0_PKG", 24000);
                meters.AddCpuMeter("RAPL_Package0_CORE", 12000);
                meters.AddCpuMeter("RAPL_Package0_GT", 6000);
                meters.AddCpuMeter("RAPL_Package0_DRAM", 1000);
                Assert(meters.Package == 24 && meters.Cores == 12, "RAPL package and component domains are not added together");
                meters.AddCpuMeter("RAPL_Package1_PKG#1", 30000);
                Assert(meters.Package == 54, "RAPL numbered instances and multiple CPU sockets");
            }
            foreach (var d in discrete)
            {
                foreach (bool onboardFirst in new[] { true, false })
                {
                    var onboard = new GraphicsAdapter("Integrated", d.Vendor == 0x10DE ? 0x8086U : d.Vendor, 9, 0xAAAA);
                    var inventory = new GraphicsInventory();
                    inventory.Add(onboardFirst ? onboard : d, onboardFirst);
                    inventory.Add(onboardFirst ? d : onboard, !onboardFirst);
                    var s = new Sample { Cpu = 24, Other = 25 };
                    var test = new TestGpu();
                    using (var monitor = new GpuMonitor(inventory, () => false, device => device == d ? test : throw new Exception("wrong GPU")))
                        monitor.Read(s);
                    string id = inventory.Selected.EngineId;
                    Assert(s.Hybrid && s.Complete && !s.IntegratedOnly && s.GpuName == d.Name && s.Watts == 89 &&
                        Meters.MatchesGpuLuid("pid_1_" + d.EngineId + "_phys_0", id) &&
                        !Meters.MatchesGpuLuid("pid_2_" + onboard.EngineId + "_phys_0", id),
                        $"desktop {d.Name} with iGPU first={onboardFirst}: one discrete reading and matching engine only");
                }
            }
            var cards = new GraphicsInventory(); cards.Add(discrete[0], false);
            var multiple = new GraphicsInventory();
            multiple.Add(discrete[1], false); multiple.Add(discrete[0], false);
            var first = new Sample { Cpu = 12, Gpu = 55, GpuTemp = 46 };
            first.IdentifyGpu(multiple);
            Assert(first.MultiDiscrete && !first.Complete && !first.GpuFeedbackOk, "one discrete reading cannot represent two discrete cards");
            var reader = new TestGpu();
            bool asleep = true;
            using (var monitor = new GpuMonitor(cards, () => asleep, _ => reader))
            {
                var sleep = new Sample { Cpu = 10 };
                monitor.Read(sleep);
                Assert(sleep.GpuSleeping && reader.Reads == 0 && !sleep.GpuFeedbackOk, "D3 skips driver queries without authorizing fan control");
                asleep = false;
                var awake = new Sample { Cpu = 10 }; monitor.Read(awake);
                asleep = true; monitor.Read(new Sample());
                Assert(awake.Gpu == 40 && reader.Reads == 1 && reader.Closes == 1, "resume and release the driver on return to D3");
            }
            var now = new DateTimeOffset(DateTime.Today.AddDays(-4).AddHours(10));
            var b = new Sample { At = now.AddSeconds(15), Cpu = 10, Time = 16, Awake = 16 };
            using (var monitor = new GpuMonitor(cards, () => false, _ => throw new DllNotFoundException()))
                monitor.Read(b);
            Assert(b.HasDiscreteGpu && !b.Complete && !b.GpuFeedbackOk, "missing driver preserves hardware identity and blocks fan writes");
            store.Record(new Sample { At = now, Time = 1, Awake = 1 }, b, settings);
            var total = store.Range(now.LocalDateTime, 1)[0];
            Assert(total.Partial && total.Active == 15 && Math.Abs(total.Cpu - 150.0 / 3600) < 1e-9, "partial GPU coverage and 15 second energy integration");
            var invalid = new Sample { HasDiscreteGpu = true };
            invalid.SetGpu(double.NaN, 255, -1, "test");
            Assert(!invalid.GpuFeedbackOk && invalid.Gpu == 0 && invalid.GpuTemp == 0 && invalid.GpuUtil < 0, "invalid readings cannot masquerade as valid sensors");
        }
        static void Assert(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }
        public static int Run()
        {
            string path = Path.GetTempFileName();
            try
            {
                L.Apply(1);
                var o = new Options { DeviceMode = 1, Other = 30, Rate = .72, Wall = true, Dark = true, Language = 1 };
                var midnight = new DateTimeOffset(DateTime.Today);
                using (var store = new History(path))
                {
                    Assert(store.Load(true).Other == 8 && store.Load(false).Other == 25, "automatic defaults on an empty database");
                    store.Save(new Options { Rate = .72, Dark = true, CpuBase = 9 });
                    store.db.Exec("DELETE FROM prefs WHERE key='DeviceMode'");
                    var migrated = store.Load(true);
                    Assert(migrated.IsLaptop && migrated.Rated == 100 && migrated.Grade == 2 && migrated.Other == 8 &&
                        migrated.Sleep == .8 && migrated.GpuBase == 3 && migrated.GameGpuWatts == 55, "v1.2 laptop migration");
                    Assert(migrated.CpuBase == 9 && migrated.Rate == .72 && migrated.Dark && store.Load(false).Other == 25, "legacy calibrations and desktop profiles preserved");
                    migrated.Other = 25;
                    store.Save(migrated);
                    Assert(store.Load(true).Other == 25, "migration does not overwrite saved v1.3 values");
                    var start = new DateTimeOffset(DateTime.Today.AddDays(-3).AddHours(10));
                    var on = new Sample { At = start, Time = 1, Awake = 1 };
                    var battery = new Sample { At = start.AddSeconds(10), Time = 11, Awake = 11, Line = PowerLineStatus.Offline, Cpu = 20, Other = 8 };
                    store.Record(on, battery, migrated);
                    var unplugged = store.Range(start.LocalDateTime, 1)[0];
                    Assert(unplugged.Ac == 0 && unplugged.AcPeak == 0 && unplugged.All > 0 && unplugged.Peak == 28, "battery keeps DC energy without charging wall Wh");
                    var wake = new Sample { At = start.AddSeconds(610), Time = 611, Awake = 11 };
                    store.Record(battery, wake, migrated);
                    var slept = store.Range(start.LocalDateTime, 1)[0];
                    Assert(slept.Ac == 0 && slept.SleepWh > 0 && slept.Sleep == 600, "unplugged sleep does not add wall energy");
                    var connected = new Sample { At = start.AddSeconds(615), Time = 616, Awake = 16, Cpu = 20, Other = 8, Charging = true };
                    store.Record(wake, connected, migrated);
                    Assert(Math.Abs(store.Range(start.LocalDateTime, 1)[0].Ac - migrated.Input(28) * 5 / 3600) < 1e-8, "wall energy resumes on AC");
                    connected.Line = PowerLineStatus.Unknown;
                    Assert(connected.WallWatts(migrated) == 0, "unknown power source pauses billing");
                    store.Save(o);
                    var a = new Sample { At = midnight.AddSeconds(-2), Time = 10, Awake = 10 };
                    var b = new Sample { At = midnight.AddSeconds(3), Time = 15, Awake = 15, Cpu = 40, Gpu = 20, Other = 30 };
                    b.Apps["程序'1.exe"] = new Share { Cpu = 30, Gpu = 10 };
                    b.Apps["two.exe"] = new Share { Cpu = 10, Gpu = 10 };
                    Processes.Allocate(b.Apps, 20, 10);
                    Assert(b.Apps["程序'1.exe"].Cpu == 15 && b.Apps.Values.Sum(v => v.Sum) == 30, "CPU and GPU attribution");
                    store.Record(a, b, o);
                    var days = store.Range(DateTime.Today.AddDays(-1), 2);
                    Assert(days[0].Active == 2 && days[1].Active == 3 && Math.Abs(days[1].Average - 90) < 1e-7, "midnight split");
                    Assert(Math.Abs(days[0].Cpu - 40 * 2 / 3600.0) < 1e-8 && Math.Abs(days[0].Gpu - 20 * 2 / 3600.0) < 1e-8, "separate CPU and GPU Wh");
                    var c = new Sample { At = b.At.AddSeconds(3605), Time = 3620, Awake = 20, Gpu = 20, Other = 30 };
                    store.Record(b, c, o);
                    var t = store.Range(DateTime.Today, 1)[0];
                    Assert(t.Sleep == 3600 && t.Active == 8 && Math.Abs(t.SleepWh - 1.875) < .00001 && Math.Abs(t.Average - 65) < 1e-7 && Math.Abs(t.AcSleep - 2.5) < 1e-7, "sleep rail separate from operating curve");
                    Assert(Math.Abs(Supply.Input(425, 850) - 425 / .942) < .00001 && Math.Abs(Supply.Input(850, 850) - 850 / .923) < .00001, "850 W Platinum efficiency anchors");
                    Assert(Enumerable.Range(1, 1000).All(w => Supply.Input(w, 850) > w && Supply.Input(w, 850) > Supply.Input(w - 1, 850)), "wall input monotone");
                    double expected = (Supply.Input(90, 850) * 3 + Supply.Input(50, 850) * 5) / 3600;
                    Assert(Math.Abs(t.AcRun - expected) < 1e-8 && Math.Abs(t.AcRun - Supply.Input(65, 850) * 8 / 3600) > 1e-6, "integrate wall energy per sample before aggregating");
                    Assert(Math.Abs(t.AcPeak - Supply.Input(90, 850)) < .0001 && t.Peak == 90, "separate wall and DC peaks");
                    var d = new Sample { At = c.At.AddSeconds(59), Time = 3679, Awake = 79, Cpu = 500 };
                    store.Record(c, d, o);
                    var clock = new Sample { At = d.At.AddDays(1), Time = 3684, Awake = 84, Cpu = 500 };
                    store.Record(d, clock, o);
                    Assert(store.Range(DateTime.Today, 1)[0].Active == 8 && !store.Range(DateTime.Today.AddDays(1), 1)[0].Has, "stalls and clock changes excluded");
                    var apps = store.Ranking(DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));
                    var trend = store.Trend("程序'1.exe", DateTime.Today.AddDays(-6));
                    Assert(Math.Abs(apps["程序'1.exe"].Sum - 20 * 5 / 3600.0) < 1e-8 && trend.Count(v => v.Has) == 2, "UTF-16 binding and app history");
                    foreach (bool v in new[] { false, true })
                        for (int grade = 0; grade < Supply.Grades.Length; grade++)
                            foreach (int watts in Supply.Presets)
                            {
                                double last = 0;
                                for (int i = 1; i <= 110; i++)
                                {
                                    double dc = i * watts / 100.0;
                                    double input = Supply.Input(dc, watts, grade, v);
                                    if (!(input > last && input >= dc && input < 2 * dc)) throw new Exception("nonphysical PSU estimate");
                                    last = input;
                                }
                            }
                    Assert(Supply.Presets.Length == 18 && Supply.Grades.Length == 6, "216 supply profiles across load ranges");
                    foreach (bool v in new[] { false, true })
                        for (int grade = 0; grade < Supply.LaptopGrades.Length; grade++)
                            foreach (int watts in Supply.LaptopPresets)
                            {
                                double last = 0;
                                for (int i = 1; i <= 110; i++)
                                {
                                    double dc = i * watts / 100.0;
                                    double input = Supply.Input(dc, watts, grade, v, true);
                                    if (!(input > last && input >= dc && input < 2 * dc)) throw new Exception("nonphysical laptop adapter estimate");
                                    last = input;
                                }
                            }
                    Assert(Supply.LaptopPresets.Length == 18 && Supply.LaptopGrades.Length == 4, "144 laptop adapter profiles across load ranges");
                    Assert(Math.Abs(Supply.Input(50, 100, 2, false, true) - 50 / .932) < 1e-6 && Supply.Input(50, 100, 2, true, true) > Supply.Input(50, 100, 2, false, true), "laptop GaN efficiency anchors and 115V delta");
                    Assert(Math.Abs(new Options().Rate - .60) < 1e-9, "default electricity rate is 0.60");
                    Assert(Host.ClassifyLaptop(10, false) && Host.ClassifyLaptop(9, true) && Host.ClassifyLaptop(31, false) && !Host.ClassifyLaptop(3, false) && !Host.ClassifyLaptop(7, true) && Host.ClassifyLaptop(0, true) && !Host.ClassifyLaptop(0, false), "device classification by SMBIOS chassis and battery");
                    Assert(Host.IsIntegratedAdapter(0x8086, "Intel(R) Iris(R) Xe Graphics", 128UL * 1024 * 1024) && Host.IsIntegratedAdapter(0x1002, "AMD Radeon(TM) Graphics", 512UL * 1024 * 1024) && !Host.IsIntegratedAdapter(0x10DE, "NVIDIA GeForce RTX 2060", 6UL * 1024 * 1024 * 1024) && !Host.IsIntegratedAdapter(0x1002, "AMD Radeon RX 7800 XT", 16UL * 1024 * 1024 * 1024), "integrated vs discrete GPU detection");
                    var igpuSample = new Sample { Cpu = 18.5, Gpu = 0, Other = 8, IntegratedOnly = true, HasDiscreteGpu = false };
                    Assert(igpuSample.Complete && Math.Abs(igpuSample.Watts - 26.5) < 1e-9, "iGPU-only sample complete without double counting");
                    var integrated = new GraphicsAdapter("Intel Graphics", 0x8086, 1, 0xAAAA);
                    var nv = new GraphicsAdapter("NVIDIA", 0x10DE, 2, 0xD5FB);
                    var amd = new GraphicsAdapter("Radeon RX", 0x1002, 3, 0xD5FB);
                    var intel = new GraphicsAdapter("Intel Arc", 0x8086, 4, 0xD5FB);
                    CheckAdapters(store, o, new[] { nv, amd, intel });
                    var cards = new GraphicsInventory();
                    cards.Add(integrated, true); cards.Add(nv, false);
                    igpuSample.IdentifyGpu(cards);
                    Assert(!igpuSample.Complete && igpuSample.HasDiscreteGpu && !igpuSample.IntegratedOnly && !igpuSample.GpuFeedbackOk, "offline NVIDIA on hybrid system is not iGPU-only");
                    cards = new GraphicsInventory(); cards.Add(nv, false);
                    igpuSample.IdentifyGpu(cards);
                    Assert(!igpuSample.Complete && !igpuSample.IntegratedOnly && !igpuSample.GpuFeedbackOk, "NVIDIA power outage on desktop");
                    cards = new GraphicsInventory(); cards.Add(integrated, true); cards.Add(amd, false);
                    igpuSample.IdentifyGpu(cards);
                    Assert(!igpuSample.Complete && !igpuSample.IntegratedOnly && !igpuSample.GpuFeedbackOk, "unmetered discrete GPU is not integrated");
                    cards = new GraphicsInventory(); cards.Add(integrated, true);
                    igpuSample.IdentifyGpu(cards);
                    Assert(igpuSample.Complete && igpuSample.GpuFeedbackOk && igpuSample.IntegratedOnly, "integrated GPU does not require discrete telemetry");
                    igpuSample.IdentifyGpu(new GraphicsInventory());
                    Assert(!igpuSample.Complete && !igpuSample.IntegratedOnly, "unknown hardware is not identified as integrated");
                    Assert(!Meters.MatchesGpuLuid("pid_1234_phys_0", "luid_0x00000000_0x0000D5FB"), "reject unattributed GPU engines");
                    Assert(Meters.MatchesGpuLuid("pid_1234_luid_0x00000000_0x0000D5FB_phys_0_eng_0_engtype_3D", "luid_0x00000000_0x0000D5FB") && !Meters.MatchesGpuLuid("pid_1234_luid_0x00000000_0x0000AAAA_phys_0_eng_0_engtype_3D", "luid_0x00000000_0x0000D5FB"), "hybrid GPU engine LUID filtering");
                    var laptopOpt = new Options { DeviceMode = 1 };
                    Assert(laptopOpt.SetDeviceMode(2) && laptopOpt.IsLaptop && laptopOpt.Rated == 100 && laptopOpt.Grade == 2 && Math.Abs(laptopOpt.Other - 8) < 1e-9 && Math.Abs(laptopOpt.Sleep - .8) < 1e-9 && Math.Abs(laptopOpt.GpuBase - 3) < 1e-9 && Math.Abs(laptopOpt.CpuBase - 5) < 1e-9 && Math.Abs(laptopOpt.Rate - .60) < 1e-9, "laptop mode applies laptop defaults and keeps rate");
                    store.Save(laptopOpt);
                    var restoredLaptop = store.Load();
                    Assert(restoredLaptop.DeviceMode == 2 && restoredLaptop.IsLaptop && restoredLaptop.Rated == 100 && restoredLaptop.Grade == 2, "laptop device profile persisted");
                    var other = o.Copy(); other.Rated = 1000; other.Grade = 3; other.Use115 = true;
                    store.Save(other);
                    var restored = store.Load();
                    Assert(restored.Grade == 3 && restored.Use115 && restored.Rated == 1000 && restored.Input(100) > o.Input(100), "supply profile persisted");
                    Assert(Math.Abs(store.Range(DateTime.Today, 1)[0].Ac - t.Ac) < 1e-8, "historical AC unchanged by supply edits");
                    store.Save(o);
                    var curve = new FanPlan();
                    Assert(curve.Valid && curve.Target(0) == 32 && curve.Target(66) == 50 && curve.Target(80) == 75 && curve.Target(90) == 100, "fan curve endpoints");
                    var zeroCurve = new FanPlan { T1 = 55, Low = 0, T2 = 68, Mid = 35, T3 = 82, High = 68, T4 = 92, Top = 90 };
                    Assert(zeroCurve.Valid && zeroCurve.Target(52) == 0 && zeroCurve.Target(55) == 0 && zeroCurve.Target(68) == 35 && zeroCurve.Target(94) == 90 && zeroCurve.Target(96) == 100, "custom X-axis temperatures and zero-RPM stop");
                    curve.Manual = true; curve.Fixed = 0; curve.Limit = 90;
                    Assert(curve.Valid && curve.Target(50) == 0 && curve.Target(85) == 0 && curve.Target(89) == 0 && curve.Target(90) == 100, "fan stop holds up to custom thermal limit");
                    var channel = new Channel { Chip = "ITE IT8613E", Rpm = 1500, Writable = true };
                    Assert(channel.FirmwareAuto && channel.Ready && !channel.Controlled, "IT8613E automatic PWM unavailable, RPM valid");
                    channel.Target = 65;
                    Assert(channel.Controlled && !channel.Verified && !channel.Ready, "null PWM rejected after takeover");
                    channel.Percent = 66;
                    Assert(channel.Verified && channel.Ready, "PWM feedback within tolerance");
                    channel.Rpm = 0;
                    Assert(!channel.Verified && channel.Verify(true) && channel.Ready, "lost tachometer blocks high-duty control unless spinning up");
                    channel.Target = 0; channel.Percent = 0; channel.Rpm = 0;
                    Assert(channel.Controlled && channel.Verified && channel.Ready, "zero-RPM fan stop verified and stays adjustable");
                    var gpuChannel = new Channel { Key = "gpu/0", Label = "显卡风扇", Chip = "GeForce RTX 5070", Rpm = 1400, Percent = 45, Writable = true, IsGpu = true };
                    Assert(!gpuChannel.Ready && !gpuChannel.Verified && gpuChannel.SourceTag == "显卡" && channel.SourceTag == "主板", "GPU and motherboard fan channels distinguished");
                    store.SaveFanName(channel.StorageId, "  CPU 散热器  ");
                    Assert(store.FanNames()[channel.StorageId] == "CPU 散热器", "custom fan rename persisted");
                    store.SaveFanName(channel.StorageId, "   ");
                    Assert(!store.FanNames().ContainsKey(channel.StorageId), "empty fan rename clears override");
                    Assert(!FanHub.IsHighGpuOrGame(false, 9, 48, 35, 75) && FanHub.IsCalmGpu(false, 9, 48, 35, 75), "browser scrolling does not trigger game handback");
                    Assert(FanHub.IsHighGpuOrGame(true, 5, 40, 35, 75) && FanHub.IsHighGpuOrGame(false, 40, 50, 35, 75) && FanHub.IsHighGpuOrGame(false, 10, 85, 35, 75), "fullscreen 3D or high GPU load triggers handback");
                    Assert(!FanHub.IsCalmGpu(false, 25, 50, 35, 75) && !FanHub.IsCalmGpu(false, 10, 65, 35, 75), "game resume hysteresis prevents loading screen flapping");
                    Assert(new Options().GameMode == 2, "default game fan policy is auto-resume");
                    Assert(new Options().AutoApplyFans, "default auto-apply fan profile on boot/launch is enabled");
                    var autoPlan = new FanPlan { T1 = 52, Low = 20, T2 = 66, Mid = 45, T3 = 80, High = 72, T4 = 90, Top = 100 };
                    store.SaveFanProfile("TestBoard", "/lpc/it8613e/0/1", autoPlan, true);
                    Assert(store.HasEnabledFans("TestBoard") && store.EnabledFanPlans("TestBoard")["/lpc/it8613e/0/1"].Low == 20, "enabled fan profile persisted for auto-apply");
                    store.ClearEnabledFans("TestBoard");
                    Assert(!store.HasEnabledFans("TestBoard"), "explicit handback clears auto-apply flag");
                    Assert(!FanHub.IsCalmGpu(false, -1, 0, 35, 75) && !FanHub.IsCalmGpu(false, 5, 0, 35, 75) &&
                        !FanHub.IsCalmGpu(false, -1, 19, 35, 75), "missing GPU readings cannot start cooldown");
                    Assert(FanHub.TestRestoreFailure(), "failed handback cancels all pending fan writes and preserves the error");
                    using (var eng = new Engine(path))
                    {
                        var manualOpt = new Options { AutoApplyFans = false };
                        Assert(!eng.ShouldAutoApply(manualOpt) && eng.ShouldAutoApply(new Options { AutoApplyFans = true }), "initial auto-apply respects AutoApplyFans setting");
                        eng.RestoreFans();
                        Assert(!eng.ShouldAutoApply(new Options { AutoApplyFans = true }), "explicit restore cancels pending auto-apply");
                        eng.Fans.Active = true;
                        eng.OnSuspend();
                        Assert(!eng.Fans.Active && !eng.ShouldAutoApply(manualOpt), "suspend hands back to board and waits for resume");
                        Assert(!eng.ConsumeResume(false, false) && !eng.ShouldAutoApply(manualOpt), "pre-sleep tick preserves pending resume state");
                        eng.OnResume();
                        Assert(eng.ConsumeResume(false, false) && eng.ShouldAutoApply(manualOpt), "power resume restores prior fan policy even after suspend handback");
                        eng.RestoreFans();
                        Assert(!eng.ShouldAutoApply(manualOpt), "manual restore clears resume auto-apply");
                        eng.OnSuspend();
                        eng.OnResume();
                        Assert(!eng.ConsumeResume(true, false) && !eng.ShouldAutoApply(manualOpt), "sleep without active fan control stays on motherboard control");
                        Assert(eng.ConsumeResume(true, true) && eng.ShouldAutoApply(manualOpt), "sleep gap after active control schedules resume even if watchdog restored first");
                    }
                    Assert(new SafeDefaults().GetValue("/lpc/control/1/control/value", "0") == "100", "control initialization duty");
                    Assert(L.Detect("zh-CN") == Locale.Zh && L.Detect("en-US") == Locale.En && L.Detect("ja-JP") == Locale.Ja && L.Detect("ko-KR") == Locale.Ko && L.Detect("de-DE") == Locale.En, "locale detection from UI culture");
                    int Placeholders(string text)
                    {
                        int count = 0;
                        for (int i = 0; i < 6; i++) if (text.Contains("{" + i + "}")) count++;
                        return count;
                    }
                    foreach (var kv in L.Table)
                    {
                        int n = Placeholders(kv.Key);
                        if (string.IsNullOrWhiteSpace(kv.Value.En) || string.IsNullOrWhiteSpace(kv.Value.Ja) || string.IsNullOrWhiteSpace(kv.Value.Ko) ||
                            Placeholders(kv.Value.En) != n || Placeholders(kv.Value.Ja) != n || Placeholders(kv.Value.Ko) != n)
                            throw new Exception("Invalid i18n entry: " + kv.Key);
                    }
                    Assert(L.Table.Count > 150, "all zh/en/ja/ko translations complete and placeholder-matched");
                    L.Apply(2);
                    Assert(L.Current == Locale.En && L.FontFamily == "Segoe UI" && L.T("能耗概览") == "Overview" && L.FormatDuration(3660) == "1h 1m", "English localization and typography");
                    L.Apply(3);
                    Assert(L.Current == Locale.Ja && L.FontFamily == "Yu Gothic UI" && L.T("能耗概览") == "電力概要" && L.Weekdays[0] == "月", "Japanese localization and typography");
                    L.Apply(4);
                    Assert(L.Current == Locale.Ko && L.FontFamily == "Malgun Gothic" && L.T("能耗概览") == "전력 개요" && L.Currency == "₩", "Korean localization and typography");
                    var langOpt = o.Copy(); langOpt.Language = 3;
                    store.Save(langOpt);
                    Assert(store.Load().Language == 3 && L.Current == Locale.Ja, "language preference persisted");
                    store.Save(o);
                    Assert(Program.VersionTag.StartsWith("v") && Program.VersionTag.Split('.').Length == 3, "assembly version tag formatted cleanly");
                    var tipSample = new Sample { Cpu = 123.4, Gpu = 345.6, Other = 25, HasDiscreteGpu = true, TodayAcWh = 1250, TodayHasData = true };
                    var tipOpt = o.Copy(); tipOpt.Rate = 0.60;
                    foreach (int langMode in new[] { 1, 2, 3, 4 })
                    {
                        L.Apply(langMode);
                        string tipNormal = Tray.FormatTooltip(tipSample, tipOpt, false, false, false, "");
                        string tipWorst = Tray.FormatTooltip(new Sample { Cpu = 123.4, Gpu = 345.6, Other = 25, HasDiscreteGpu = true, TodayAcWh = 0.5, TodayHasData = true }, tipOpt, false, true, false, "");
                        Assert(tipNormal.Contains(L.T("今日电费")) && tipNormal.Contains(L.FormatCost(1250, 0.60)) && tipNormal.Length <= 63 && tipWorst.Length <= 63, $"tray tooltip daily cost and <=63 char limit ({L.Current})");
                    }
                    double acToday = store.TodayAcWh(out bool hasToday);
                    Assert(hasToday && acToday >= 0, "today AC Wh query succeeds");
                    L.Apply(1);
                }
                using (var engine = new Engine(path))
                {
                    Assert(engine.Settings.Dark && engine.Settings.Wall && engine.Settings.Rate == .72, "settings round trip");
                    engine.Latest.Conflict = true;
                    using (var win = new Dashboard(engine, SystemIcons.Application, () => { }))
                    {
                        win.TestPanels(Assert);
                    }
                    Assert(!engine.Fans.Active, "render all panels without taking control");
                }
                return 0;
            }
            finally { File.Delete(path); }
        }
        public static int Smoke()
        {
            string path = Path.GetTempFileName();
            try
            {
                using (var engine = new Engine(path))
                using (var show = new EventWaitHandle(false, EventResetMode.AutoReset))
                using (var tray = new Tray(engine, show, true, false))
                using (var timer = new System.Windows.Forms.Timer { Interval = 1000 })
                {
                    int step = 0;
                    bool foreground = false, background = false;
                    var p = Process.GetCurrentProcess();
                    var start = p.TotalProcessorTime;
                    var clock = Stopwatch.StartNew();
                    timer.Tick += (s, a) =>
                    {
                        step++;
                        if (step == 3) { start = p.TotalProcessorTime; clock.Restart(); }
                        if (step == 23)
                        {
                            p.Refresh();
                            Console.WriteLine($"Tray CPU {(p.TotalProcessorTime - start).TotalSeconds / clock.Elapsed.TotalSeconds / Environment.ProcessorCount:P3}   Private {p.PrivateMemorySize64 / 1048576.0:F1} MiB   Working set {p.WorkingSet64 / 1048576.0:F1} MiB");
                            background = engine.Interval == (engine.Latest.Line == PowerLineStatus.Offline ? 15 : 10);
                            show.Set();
                        }
                        if (step >= 25)
                        {
                            var win = Application.OpenForms.OfType<Dashboard>().FirstOrDefault();
                            if (win != null)
                            {
                                Console.WriteLine("Tray window opened");
                                foreground = engine.Interval == 3;
                                win.Close();
                                Console.WriteLine($"foreground={foreground} background={background} afterClose={engine.Interval}s");
                            }
                            tray.ExitThread();
                        }
                    };
                    timer.Start();
                    Application.Run(tray);
                    using (var store = new History(path))
                    {
                        var stats = store.Range(DateTime.Today, 1)[0];
                        Console.WriteLine($"CPU {stats.Cpu:F4} Wh   GPU {stats.Gpu:F4} Wh   apps {store.Ranking(DateTime.Today, DateTime.Today.AddDays(1)).Count}");
                        return stats.Has && engine.Error == "" && foreground && background && engine.Interval >= 10 ? 0 : 1;
                    }
                }
            }
            finally { File.Delete(path); }
        }
        public static int Probe()
        {
            Console.WriteLine($"{Host.Cpu} | {Host.Board} | Admin={Host.Admin} | PawnIO={FanHub.Driver}");
            string path = Path.GetTempFileName();
            try
            {
                using (var engine = new Engine(path))
                {
                    var process = Process.GetCurrentProcess();
                    var start = process.TotalProcessorTime;
                    var clock = Stopwatch.StartNew();
                    using (var done = new ManualResetEvent(false))
                    {
                        int count = 0;
                        engine.Updated += () =>
                        {
                            var s = engine.Latest;
                            Console.WriteLine($"{s.At:HH:mm:ss}  CPU {s.Cpu:F2} W ({s.CpuSource})  {s.GpuName} {s.Gpu:F2} W {s.GpuTemp} C ({s.GpuSource}) iGPU={Host.IntegratedGpu}  apps {s.Apps.Count} GPU engines {s.Engines}  interval={engine.Interval}s  conflict {s.Conflict} {engine.Error}");
                            if (++count == 2) { start = process.TotalProcessorTime; clock.Restart(); }
                            if (count >= 4 || engine.Error != "") done.Set();
                        };
                        engine.Start();
                        if (!done.WaitOne(40000) || engine.Error != "") return 1;
                        process.Refresh();
                        Console.WriteLine($"CPU {(process.TotalProcessorTime - start).TotalSeconds / clock.Elapsed.TotalSeconds / Environment.ProcessorCount:P3}  Private {process.PrivateMemorySize64 / 1048576.0:F1} MiB  Working set {process.WorkingSet64 / 1048576.0:F1} MiB");
                    }
                    using (var store = new History(path))
                    {
                        var day = store.Range(DateTime.Today, 1)[0];
                        Console.WriteLine($"CPU {day.Cpu:F4} Wh, GPU {day.Gpu:F4} Wh, apps {store.Ranking(DateTime.Today, DateTime.Today.AddDays(1)).Count}");
                    }
                }
                return 0;
            }
            finally { File.Delete(path); }
        }
    }
}
