using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace WattTray
{
    sealed class FanPlan
    {
        public int Low = 50, Mid = 68, High = 85, Fixed = 70;
        public bool Manual;
        public int Target(double t)
        {
            if (t >= 80) return 100;
            if (Manual) return Math.Max(Fixed, t >= 75 ? 90 : 50);
            double v = t <= 40 ? Low : t < 60 ? Low + (Mid - Low) * (t - 40) / 20 :
                t < 72 ? Mid + (High - Mid) * (t - 60) / 12 : High + (100 - High) * (t - 72) / 8;
            return Math.Max(50, Math.Min(100, (int)Math.Ceiling(v)));
        }
        public bool Valid => Low >= 50 && Low <= Mid && Mid <= High && High <= 100 && Fixed >= 50 && Fixed <= 100;
    }

    sealed class Channel
    {
        public string Key, Label, Chip;
        public int Rpm = -1, LastRpm, Percent = -1, Target;
        public DateTime Seen;
        public bool Writable, WasAuto;
        public FanPlan Plan;
        public Channel Copy() => (Channel)MemberwiseClone();
        // IT87xx returns null for the duty while the firmware's automatic mode is active.
        // Only accept this before takeover on the tested controller. Never waive readback after a write.
        public bool FirmwareAuto => Writable && Chip == "ITE IT8613E" && Percent < 0 && Target == 0;
        public bool Ready => Writable && Rpm > 0 && (Percent >= 0 || FirmwareAuto);
        public bool Verified => Writable && Rpm > 0 && Percent >= 0 && Math.Abs(Percent - Target) <= 6;
    }

    // Never reload a previous control mode. LHM writes the stored duty when switching
    // to software mode, before writing the requested duty. Seed this first write at 100%.
    sealed class SafeDefaults : ISettings
    {
        public bool Contains(string name) => false;
        public void SetValue(string name, string value) { }
        public void Remove(string name) { }
        public string GetValue(string name, string fallback) => name.EndsWith("/control/value", StringComparison.Ordinal) ? "100" : fallback;
    }

    sealed class FanHub : IDisposable
    {
        readonly object gate = new object();
        readonly Dictionary<string, Channel> channels = new Dictionary<string, Channel>();
        readonly Dictionary<string, IControl> controls = new Dictionary<string, IControl>();
        readonly Dictionary<string, double> downSince = new Dictionary<string, double>();
        Computer pc;
        System.Threading.Timer watchdog;
        void CheckTimeout(object _)
        {
            if (!Active || !System.Threading.Monitor.TryEnter(gate)) return;
            try
            {
                if (Active && Host.Ticks - lastTick > 12) Restore("采样中断，已请求交还主板。");
            }
            finally { System.Threading.Monitor.Exit(gate); }
        }
        double nextScan, lastTick;
        readonly HashSet<string> restoring = new HashSet<string>();
        bool requested, rescan;
        int misses;
        string note = "";
        public volatile bool Active;
        public volatile bool Scanning;
        public double CpuTemp { get; private set; }
        public double CpuPower { get; private set; }
        public static bool Driver
        {
            get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")) return k != null; }
        }
        public void Scan()
        {
            lock (gate) { requested = rescan = true; nextScan = 0; note = "正在检测主板通道…"; }
        }
        public Channel[] Snapshot(out string message)
        {
            lock (gate)
            {
                message = note;
                return channels.Values.OrderByDescending(c => c.Target > 0).ThenByDescending(c => c.Rpm > 0)
                    .ThenBy(c => c.Key).Select(c => c.Copy()).ToArray();
            }
        }
        static IEnumerable<IHardware> Tree(IHardware h)
        {
            yield return h;
            foreach (var sub in h.SubHardware)
                foreach (var child in Tree(sub)) yield return child;
        }
        void Discover()
        {
            CloseHardware();
            pc = new Computer(new SafeDefaults()) { IsCpuEnabled = true, IsMotherboardEnabled = true };
            pc.Open();
            rescan = false;
            nextScan = Host.Ticks + 60;
            misses = 0;
        }
        void ReadBoard()
        {
            CpuTemp = CpuPower = 0;
            foreach (var c in channels.Values) { c.Rpm = c.Percent = -1; c.Writable = false; }
            foreach (var h in pc.Hardware.SelectMany(Tree))
            {
                if (h.HardwareType != HardwareType.Cpu && h.HardwareType != HardwareType.SuperIO) continue;
                h.Update();
                foreach (var s in h.Sensors)
                {
                    if (h.HardwareType == HardwareType.Cpu)
                    {
                        if (s.SensorType == SensorType.Power && (s.Name == "Package" || s.Name == "CPU Package") && s.Value > 0 && s.Value < 2000)
                            CpuPower += s.Value.Value;
                        if (s.SensorType == SensorType.Temperature && s.Value > 0 && s.Value < 125 &&
                            (s.Name.Contains("Package") || s.Name.Contains("Tctl") || s.Name.Contains("Tdie") || s.Name == "Core Max"))
                            CpuTemp = Math.Max(CpuTemp, s.Value.Value);
                        continue;
                    }
                    if (s.SensorType != SensorType.Fan && s.SensorType != SensorType.Control) continue;
                    string key = h.Identifier.ToString() + "/" + s.Index;
                    if (!channels.TryGetValue(key, out var ch))
                        channels[key] = ch = new Channel { Key = key, Label = s.Name, Chip = h.Name };
                    if (s.SensorType == SensorType.Fan)
                    {
                        ch.Label = s.Name;
                        if (s.Value >= 0 && s.Value <= 30000)
                        {
                            ch.Rpm = (int)Math.Round(s.Value.Value);
                            if (ch.Rpm > 0) { ch.LastRpm = ch.Rpm; ch.Seen = DateTime.Now; }
                        }
                    }
                    else if (s.Control != null)
                    {
                        controls[key] = s.Control;
                        ch.Writable = true;
                        if (s.Value >= 0 && s.Value <= 100) ch.Percent = (int)Math.Round(s.Value.Value);
                    }
                }
            }
        }
        public void Tick(bool conflict, double gpuTemp, bool gpuExpected)
        {
            lock (gate)
            {
                if (!requested) return;
                double now = Host.Ticks;
                try
                {
                    if (!Host.Admin || conflict || !Driver)
                    {
                        bool wasActive = Active;
                        if (pc != null) CloseHardware();
                        note = wasActive ? "检测到冲突或驱动异常，已请求交还主板。" : conflict ? "请先完全退出 FanControl 或 SpeedFan。" : !Host.Admin ? "请以管理员身份运行后检测主板。" : "未检测到 PawnIO 驱动。";
                        return;
                    }
                    if (Active && now - lastTick > 12) Restore("采样中断，已请求交还主板。");
                    if (rescan || (pc == null && now >= nextScan))
                    {
                        Scanning = true;
                        Discover();
                        note = "只读检测中，尚未接管任何通道。";
                    }
                    if (pc == null) return;
                    ReadBoard(); lastTick = now;
                    foreach (var key in restoring.ToArray())
                    {
                        if (!channels.TryGetValue(key, out var prior) || !prior.Writable) continue;
                        if (prior.Percent >= 0)
                            note = "未确认自动模式恢复，请检查散热与 BIOS 设置。";
                        else restoring.Remove(key);
                    }
                    bool lost = !channels.Values.Any(c => c.Rpm > 0) || channels.Values.Any(c => c.LastRpm > 0 && !c.Ready && c.Rpm <= 0);
                    misses = lost ? misses + 1 : 0;
                    if (!Active && misses >= 3 && now >= nextScan) rescan = true;
                    if (!Active && lost && misses >= 3 && restoring.Count == 0) note = "部分转速信号缺失，将每分钟重新检测。";
                    if (!lost && !Active && (note.StartsWith("部分") || note.StartsWith("只读"))) note = "已检测到转速信号 · 主板自动控制";
                    foreach (var c in channels.Values.Where(x => x.Plan != null))
                    {
                        if (!c.Verified || CpuTemp <= 0 || (gpuExpected && gpuTemp <= 0))
                        {
                            Restore("转速、温度或 PWM 回读异常，已请求交还主板。"); break;
                        }
                        int duty = c.Plan.Target(Math.Max(CpuTemp, gpuTemp));
                        if (duty < c.Target)
                        {
                            if (!downSince.TryGetValue(c.Key, out double since)) downSince[c.Key] = since = now;
                            if (now - since < 15) continue;
                            duty = Math.Max(duty, c.Target - 5);
                        }
                        else downSince.Remove(c.Key);
                        if (duty != c.Target) Write(c, duty);
                    }
                }
                catch (Exception ex)
                {
                    Restore("硬件访问失败，已请求交还主板。" + ex.Message);
                    nextScan = now + 60; rescan = false;
                    try { CloseHardware(); } catch { }
                }
                finally { Scanning = false; }
            }
        }
        void Write(Channel ch, int duty)
        {
            var ctl = controls[ch.Key];
            if (duty < 50 || duty < ctl.MinSoftwareValue || duty > ctl.MaxSoftwareValue) throw new InvalidOperationException("目标超出通道范围");
            ch.Target = duty;
            ctl.SetSoftware(duty);
        }
        public bool Apply(string key, FanPlan plan, Sample sample)
        {
            lock (gate)
            {
                if (restoring.Contains(key) || !Host.Admin || !plan.Valid || sample.Conflict || CpuTemp <= 0 || Host.Ticks - lastTick > 7 ||
                   pc == null || !channels.TryGetValue(key, out var c) || !c.Ready ||
                   ((sample.Gpu > 0 || sample.GpuName != "GPU") && sample.GpuTemp <= 0)) return false;
                try
                {
                    if (System.Diagnostics.Process.GetProcessesByName("FanControl").Length != 0 ||
                       System.Diagnostics.Process.GetProcessesByName("SpeedFan").Length != 0) return false;
                    if (c.Plan == null && c.FirmwareAuto) c.WasAuto = true;
                    c.Plan = plan; Active = true;
                    if (watchdog == null) watchdog = new System.Threading.Timer(CheckTimeout, null, 2000, 2000);
                    downSince.Remove(key);
                    Write(c, plan.Target(Math.Max(CpuTemp, sample.GpuTemp)));
                    EventLog.Note($"请求接管风扇通道，初始占空比 {c.Target}%");
                    note = "已发送调速指令，持续校验转速和 PWM。";
                    return true;
                }
                catch (Exception ex) { Restore("应用失败。" + ex.Message); return false; }
            }
        }
        public void Restore(string message = "已请求恢复主板自动控制。")
        {
            lock (gate)
            {
                bool failed = false;
                foreach (var c in channels.Values.Where(x => x.Plan != null))
                {
                    try
                    {
                        controls[c.Key].SetDefault();
                        if (c.WasAuto) restoring.Add(c.Key);
                    }
                    catch { failed = true; }
                    c.Plan = null; c.Target = 0; c.WasAuto = false;
                }
                if (Active) EventLog.Note(failed ? "请求恢复风扇控制失败" : "已请求交还主板控制");
                downSince.Clear(); Active = false;
                watchdog?.Dispose(); watchdog = null;
                note = failed ? "恢复失败，请立即检查散热并重启。" : message;
            }
        }
        void CloseHardware()
        {
            if (Active) Restore();
            controls.Clear();
            foreach (var c in channels.Values) { c.Rpm = c.Percent = -1; c.Writable = false; }
            CpuTemp = CpuPower = 0;
            var old = pc; pc = null; old?.Close();
        }
        public void Dispose() { lock (gate) { CloseHardware(); } }
    }
}

