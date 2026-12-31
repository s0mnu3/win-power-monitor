using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace WattTray
{
    sealed class FanPlan
    {
        public const int MinTemp = 30, MaxTemp = 95, EmergencyTemp = 96;
        public int T1 = 50, T2 = 66, T3 = 80, T4 = 90, Limit = 90;
        public int Low = 32, Mid = 50, High = 75, Top = 100, Fixed = 45;
        public bool Manual;
        public int Target(double t)
        {
            if (t >= EmergencyTemp) return 100;
            if (Manual) return t >= Limit ? 100 : Math.Max(0, Math.Min(100, Fixed));
            double v = t <= T1 ? Low
                : t < T2 ? Low + (Mid - Low) * (t - T1) / Math.Max(1, T2 - T1)
                : t < T3 ? Mid + (High - Mid) * (t - T2) / Math.Max(1, T3 - T2)
                : t < T4 ? High + (Top - High) * (t - T3) / Math.Max(1, T4 - T3)
                : Top;
            return Math.Max(0, Math.Min(100, (int)Math.Ceiling(v)));
        }
        public bool Valid =>
            T1 >= MinTemp && T1 <= T2 - 2 && T2 <= T3 - 2 && T3 <= T4 - 2 && T4 <= MaxTemp &&
            Low >= 0 && Low <= Mid && Mid <= High && High <= Top && Top <= 100 &&
            Fixed >= 0 && Fixed <= 100 && Limit >= 65 && Limit <= EmergencyTemp;
    }

    sealed class Channel
    {
        public const int SpinCheckDuty = 40;
        public string Key, Label, Chip, CustomName = "";
        public int Rpm = -1, LastRpm, Percent = -1, Target = -1;
        public DateTime Seen;
        public bool Writable, WasAuto, IsGpu;
        public FanPlan Plan;
        public Channel Copy() => (Channel)MemberwiseClone();
        public bool Controlled => Target >= 0;
        public string SourceTag => L.T(IsGpu ? "显卡" : "主板");
        public string DisplayName => string.IsNullOrWhiteSpace(CustomName) ? Label : CustomName;
        public bool HasCustomName => !string.IsNullOrWhiteSpace(CustomName) && !string.Equals(CustomName, Label, StringComparison.Ordinal);
        public string StorageId => (IsGpu ? "GPU|" : Host.Board + "|") + Key;
        // IT87xx returns null for the duty while the firmware's automatic mode is active.
        // Only accept this before takeover on the tested controller. Never waive readback after a write.
        public bool FirmwareAuto => !IsGpu && Writable && Chip == "ITE IT8613E" && Percent < 0 && !Controlled;
        public bool Ready => !IsGpu && Writable && (Controlled ? Percent >= 0 : (Rpm > 0 && (Percent >= 0 || FirmwareAuto)));
        public bool Verified => Verify(false);
        public bool Verify(bool spinGrace) =>
            !IsGpu && Writable && Controlled && Percent >= 0 && Math.Abs(Percent - Target) <= 6 &&
            (Target < SpinCheckDuty || spinGrace || Rpm > 0);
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

    sealed partial class FanHub : IDisposable
    {
        readonly object gate = new object();
        readonly Dictionary<string, Channel> channels = new Dictionary<string, Channel>();
        readonly Dictionary<string, Channel> gpuChannels = new Dictionary<string, Channel>();
        readonly Dictionary<string, IControl> controls = new Dictionary<string, IControl>();
        readonly Dictionary<string, double> downSince = new Dictionary<string, double>();
        readonly Dictionary<string, double> spinUntil = new Dictionary<string, double>();
        readonly Dictionary<string, FanPlan> pausedPlans = new Dictionary<string, FanPlan>();
        Computer pc;
        System.Threading.Timer watchdog;
        void CheckTimeout(object _)
        {
            if (!Active || !System.Threading.Monitor.TryEnter(gate)) return;
            try
            {
                if (Active && Host.Ticks - lastTick > 12) Restore(L.T("采样中断，已请求交还主板。"), alert: true);
            }
            finally { System.Threading.Monitor.Exit(gate); }
        }
        double nextScan, lastTick, highSince, calmSince;
        readonly HashSet<string> restoring = new HashSet<string>();
        readonly HashSet<string> failedRestores = new HashSet<string>();
        public volatile bool RestoreFailed;
        public volatile bool NoteAlert;
        bool requested, rescan, noteHandback, noteReadOnly, noteMissing;
        int misses;
        string note = "";
        public volatile bool Active;
        public volatile bool GamePaused;
        public volatile bool Scanning;
        public bool HasScanned { get { lock (gate) return requested; } }
        public const int ResumeCooldownSeconds = 30;
        public static bool IsHighGpuOrGame(bool fullscreenGame, int gpuUtil, double gpuWatts, int pctLimit, double wattsLimit) =>
            fullscreenGame || (gpuUtil >= 0 && gpuUtil >= pctLimit) || (gpuWatts > 0 && gpuWatts >= wattsLimit);
        public static bool IsCalmGpu(bool fullscreenGame, int gpuUtil, double gpuWatts, int pctLimit, double wattsLimit)
        {
            int calmPct = Math.Min(pctLimit - 5, Math.Max(12, pctLimit - 15));
            double calmWatts = Math.Min(wattsLimit - 5, Math.Max(48, wattsLimit - 15));
            return !fullscreenGame && gpuUtil >= 0 && gpuUtil < calmPct &&
                   gpuWatts > 0 && gpuWatts < calmWatts;
        }
        public double CpuTemp { get; private set; }
        public double CpuPower { get; private set; }
        public static bool Driver
        {
            get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")) return k != null; }
        }
        public void Scan()
        {
            lock (gate)
            {
                if (RestoreFailed || Active || GamePaused) return;
                requested = rescan = true; nextScan = 0; SetNote(L.T("正在检测主板通道…"));
            }
        }
        void SetNote(string text, bool alert = false, bool handback = false, bool readOnly = false, bool missing = false)
        {
            note = text; NoteAlert = alert; noteHandback = handback; noteReadOnly = readOnly; noteMissing = missing;
        }
        public bool Alert => RestoreFailed || NoteAlert;
        public void SyncGpu(string gpuName, GpuFan[] fans)
        {
            lock (gate)
            {
                if (fans == null || fans.Length == 0) { gpuChannels.Clear(); return; }
                string chip = string.IsNullOrWhiteSpace(gpuName) || gpuName == "GPU" ? "NVIDIA GPU" : gpuName.Replace("NVIDIA GeForce ", "GeForce ");
                var seen = new HashSet<string>();
                foreach (var f in fans)
                {
                    string key = "gpu/" + f.Index;
                    seen.Add(key);
                    if (!gpuChannels.TryGetValue(key, out var ch))
                        gpuChannels[key] = ch = new Channel { Key = key, IsGpu = true };
                    ch.IsGpu = true;
                    ch.Writable = false;
                    ch.Chip = chip;
                    ch.Label = fans.Length > 1 ? L.F("显卡风扇 #{0}", f.Index + 1) : L.T("显卡风扇");
                    ch.Rpm = f.Rpm;
                    ch.Percent = f.Percent;
                    if (f.Rpm > 0) { ch.LastRpm = f.Rpm; ch.Seen = DateTime.Now; }
                }
                foreach (var old in gpuChannels.Keys.Where(k => !seen.Contains(k)).ToArray()) gpuChannels.Remove(old);
            }
        }
        public string Message
        {
            get { lock (gate) return RestoreFailed ? L.T("恢复失败，请立即检查散热并重试交还主板。") : note; }
        }
        public Channel[] Snapshot(out string message)
        {
            lock (gate)
            {
                message = Message;
                return channels.Values.Concat(gpuChannels.Values)
                    .OrderByDescending(c => c.Controlled)
                    .ThenByDescending(c => !c.IsGpu && c.Rpm > 0)
                    .ThenByDescending(c => c.IsGpu)
                    .ThenBy(c => c.Key)
                    .Select(c => c.Copy()).ToArray();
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
        public void Tick(bool conflict, double gpuTemp, bool gpuExpected, bool fullscreenGame = false, int gpuUtil = -1, double gpuWatts = 0, int gameMode = 0, int gameGpuPct = 35, double gameGpuWatts = 75)
        {
            lock (gate)
            {
                if (!requested || RestoreFailed) return;
                double now = Host.Ticks;
                try
                {
                    if (!Host.Admin || conflict || !Driver)
                    {
                        bool wasActive = Active || GamePaused;
                        if (pc != null) CloseHardware();
                        SetNote(wasActive ? L.T("检测到冲突或驱动异常，已请求交还主板。") : conflict ? L.T("请先完全退出 FanControl 或 SpeedFan。") : !Host.Admin ? L.T("请以管理员身份运行后检测主板。") : L.T("未检测到 PawnIO 驱动。"), alert: wasActive);
                        return;
                    }
                    if ((Active || GamePaused) && now - lastTick > 12)
                    {
                        Restore(L.T("采样中断，请重新确认风扇方案。"), alert: true);
                        return;
                    }
                    if (rescan || (pc == null && now >= nextScan))
                    {
                        Scanning = true;
                        Discover();
                        SetNote(L.T("只读检测中，尚未接管任何通道。"), readOnly: true);
                    }
                    if (pc == null) return;
                    ReadBoard(); lastTick = now;
                    foreach (var key in restoring.ToArray())
                    {
                        if (!channels.TryGetValue(key, out var prior) || !prior.Writable) continue;
                        if (prior.Percent >= 0)
                            SetNote(L.T("未确认自动模式恢复，请检查散热与 BIOS 设置。"), alert: true);
                        else restoring.Remove(key);
                    }
                    if ((Active || GamePaused) && gpuExpected && !(gpuTemp > 0 && gpuWatts > 0))
                    {
                        Restore(L.T("独显读数中断，已请求交还主板，请重新确认方案。"), alert: true);
                        return;
                    }
                    bool highNow = gameMode > 0 && IsHighGpuOrGame(fullscreenGame, gpuUtil, gpuWatts, gameGpuPct, gameGpuWatts);
                    if (highNow) { if (highSince == 0) highSince = now; }
                    else highSince = 0;
                    if (Active && gameMode > 0 && (fullscreenGame || (highSince > 0 && now - highSince >= 4)))
                    {
                        if (gameMode == 2 && gpuExpected && gpuUtil >= 0)
                        {
                            pausedPlans.Clear();
                            foreach (var c in channels.Values.Where(x => x.Plan != null)) pausedPlans[c.Key] = c.Plan;
                            GamePaused = pausedPlans.Count > 0;
                            calmSince = 0;
                        }
                        else { pausedPlans.Clear(); GamePaused = false; }
                        string reason = L.T(fullscreenGame ? "检测到全屏 3D 游戏" : "检测到显卡高负载");
                        EventLog.Note(reason + "，请求交还主板");
                        Restore(GamePaused ? L.F("{0}，已请求交还主板（低载 {1} 秒后恢复）。", reason, ResumeCooldownSeconds) : L.F("{0}，已请求交还主板控制。", reason), GamePaused, handback: true);
                        return;
                    }
                    if (GamePaused)
                    {
                        if (gameMode != 2 || pausedPlans.Count == 0) { pausedPlans.Clear(); GamePaused = false; calmSince = 0; }
                        else if (!gpuExpected || gpuUtil < 0 || !(CpuTemp > 0 && gpuTemp > 0) || restoring.Count > 0)
                        {
                            Restore(L.T("读数异常或主板恢复未确认，已取消自动接管。"), alert: true);
                            return;
                        }
                        else if (IsCalmGpu(fullscreenGame, gpuUtil, gpuWatts, gameGpuPct, gameGpuWatts))
                        {
                            if (calmSince == 0) calmSince = now;
                            double elapsed = now - calmSince;
                            if (elapsed >= ResumeCooldownSeconds)
                            {
                                if (pausedPlans.Keys.Any(key => !channels.TryGetValue(key, out var channel) || !channel.Ready))
                                {
                                    Restore(L.T("风扇反馈异常，已取消自动接管，请检查后重新应用。"), alert: true);
                                    return;
                                }
                                foreach (var kv in pausedPlans)
                                {
                                    var ch = channels[kv.Key];
                                    if (ch.FirmwareAuto) ch.WasAuto = true;
                                    ch.Plan = kv.Value;
                                    Write(ch, kv.Value.Target(Math.Max(CpuTemp, gpuTemp)));
                                }
                                pausedPlans.Clear(); GamePaused = false; calmSince = 0; highSince = 0;
                                Active = true;
                                if (watchdog == null) watchdog = new System.Threading.Timer(CheckTimeout, null, 2000, 2000);
                                EventLog.Note("游戏或高载结束，已自动恢复风扇方案");
                                SetNote(L.T("显卡已恢复低载，已自动恢复风扇方案。"));
                                return;
                            }
                            else
                            {
                                int leftSec = Math.Max(1, (int)Math.Ceiling(ResumeCooldownSeconds - elapsed));
                                SetNote(L.F("显卡已回落低载，{0} 秒后自动恢复风扇方案…", leftSec));
                            }
                        }
                        else
                        {
                            calmSince = 0;
                            if (!noteHandback) SetNote(L.F("游戏或显卡高载中，已交还主板（低载 {0} 秒后自动恢复）。", ResumeCooldownSeconds));
                        }
                    }
                    bool intentionalStop = channels.Values.Any(c => c.Controlled && c.Target < Channel.SpinCheckDuty);
                    bool lost = (!intentionalStop && !channels.Values.Any(c => c.Rpm > 0)) ||
                                channels.Values.Any(c => !c.Controlled && c.LastRpm > 0 && !c.Ready && c.Rpm <= 0);
                    misses = lost ? misses + 1 : 0;
                    if (!Active && !GamePaused && misses >= 3 && now >= nextScan) rescan = true;
                    if (!Active && !GamePaused && lost && misses >= 3 && restoring.Count == 0) SetNote(L.T("部分转速信号缺失，将每分钟重新检测。"), missing: true);
                    if (!lost && !Active && !GamePaused && (noteMissing || noteReadOnly)) SetNote(L.T("已检测到转速信号 · 主板自动控制"));
                    foreach (var c in channels.Values.Where(x => x.Plan != null))
                    {
                        bool grace = spinUntil.TryGetValue(c.Key, out double until) && now < until;
                        if (c.Rpm > 0) spinUntil.Remove(c.Key);
                        if (!c.Verify(grace) || CpuTemp <= 0 || (gpuExpected && gpuTemp <= 0))
                        {
                            Restore(L.T("转速、温度或 PWM 回读异常，已请求交还主板。"), alert: true); break;
                        }
                        int duty = c.Plan.Target(Math.Max(CpuTemp, gpuTemp));
                        if (duty < c.Target)
                        {
                            if (!downSince.TryGetValue(c.Key, out double since)) downSince[c.Key] = since = now;
                            if (now - since < 15) continue;
                            duty = Math.Max(duty, c.Target - 8);
                        }
                        else downSince.Remove(c.Key);
                        if (duty != c.Target) Write(c, duty);
                    }
                }
                catch (Exception ex)
                {
                    Restore(L.F("硬件访问失败，已请求交还主板。{0}", ex.Message), alert: true);
                    nextScan = now + 60; rescan = false;
                    try { CloseHardware(); } catch { }
                }
                finally { Scanning = false; }
            }
        }
        void Write(Channel ch, int duty)
        {
            var ctl = controls[ch.Key];
            if (duty < 0 || duty < ctl.MinSoftwareValue || duty > ctl.MaxSoftwareValue) throw new InvalidOperationException(L.T("目标超出通道范围"));
            if (duty >= Channel.SpinCheckDuty && ch.Rpm <= 0) spinUntil[ch.Key] = Host.Ticks + 8;
            else if (duty < Channel.SpinCheckDuty) spinUntil.Remove(ch.Key);
            ch.Target = duty;
            ctl.SetSoftware(duty);
        }
        public bool Apply(string key, FanPlan plan, Sample sample)
        {
            lock (gate)
            {
                if (RestoreFailed || GamePaused || restoring.Contains(key) || !Host.Admin || !plan.Valid || sample.Conflict || CpuTemp <= 0 || Host.Ticks - lastTick > 7 ||
                   pc == null || !channels.TryGetValue(key, out var c) || !c.Ready ||
                   !sample.GpuFeedbackOk) return false;
                try
                {
                    if (System.Diagnostics.Process.GetProcessesByName("FanControl").Length != 0 ||
                       System.Diagnostics.Process.GetProcessesByName("SpeedFan").Length != 0) return false;
                    if (c.Plan == null && c.FirmwareAuto) c.WasAuto = true;
                    pausedPlans.Remove(key);
                    if (pausedPlans.Count == 0) GamePaused = false;
                    highSince = 0; calmSince = 0;
                    c.Plan = plan; Active = true;
                    if (watchdog == null) watchdog = new System.Threading.Timer(CheckTimeout, null, 2000, 2000);
                    downSince.Remove(key);
                    Write(c, plan.Target(Math.Max(CpuTemp, sample.GpuTemp)));
                    EventLog.Note($"请求接管风扇通道，初始占空比 {c.Target}%");
                    SetNote(L.T("已发送调速指令，持续校验转速和 PWM。"));
                    return true;
                }
                catch (Exception ex) { Restore(L.F("应用失败。{0}", ex.Message), alert: true); return false; }
            }
        }
        public int AutoApply(Dictionary<string, FanPlan> plans, Sample sample, bool fromResume = false)
        {
            lock (gate)
            {
                if (plans == null || plans.Count == 0 || RestoreFailed || GamePaused || !Host.Admin || sample.Conflict ||
                    CpuTemp <= 0 || Host.Ticks - lastTick > 7 || pc == null || !sample.GpuFeedbackOk) return 0;
                try
                {
                    if (System.Diagnostics.Process.GetProcessesByName("FanControl").Length != 0 ||
                        System.Diagnostics.Process.GetProcessesByName("SpeedFan").Length != 0) return 0;
                    int applied = 0;
                    foreach (var kv in plans)
                    {
                        if (restoring.Contains(kv.Key) || !kv.Value.Valid) continue;
                        if (!channels.TryGetValue(kv.Key, out var c) || !c.Ready) continue;
                        if (c.Plan == null && c.FirmwareAuto) c.WasAuto = true;
                        c.Plan = kv.Value;
                        downSince.Remove(kv.Key);
                        Write(c, kv.Value.Target(Math.Max(CpuTemp, sample.GpuTemp)));
                        applied++;
                    }
                    if (applied > 0)
                    {
                        highSince = 0; calmSince = 0;
                        Active = true;
                        if (watchdog == null) watchdog = new System.Threading.Timer(CheckTimeout, null, 2000, 2000);
                        EventLog.Note($"{(fromResume ? "唤醒" : "启动")}自动恢复 {applied} 路风扇方案");
                        SetNote(L.F("已自动应用 {0} 路已保存的风扇方案。", applied));
                    }
                    return applied;
                }
                catch (Exception ex) { Restore(L.F("应用失败。{0}", ex.Message), alert: true); return 0; }
            }
        }
        public bool EnterGamePaused(Dictionary<string, FanPlan> plans, string reason)
        {
            lock (gate)
            {
                if (plans == null || plans.Count == 0 || RestoreFailed || !Host.Admin || pc == null) return false;
                pausedPlans.Clear();
                foreach (var kv in plans)
                    if (kv.Value.Valid && channels.TryGetValue(kv.Key, out var c) && c.Ready) pausedPlans[kv.Key] = kv.Value;
                if (pausedPlans.Count == 0) return false;
                GamePaused = true; calmSince = 0; highSince = 0;
                EventLog.Note(reason + "，暂保持主板控制（退出后自动应用方案）");
                SetNote(L.F("{0}，已请求交还主板（低载 {1} 秒后恢复）。", reason, ResumeCooldownSeconds), handback: true);
                return true;
            }
        }
        public void Restore(string message = null, bool keepPaused = false, bool alert = false, bool handback = false)
        {
            lock (gate)
            {
                foreach (var c in channels.Values.Where(x => x.Plan != null || failedRestores.Contains(x.Key)))
                {
                    try
                    {
                        controls[c.Key].SetDefault();
                        failedRestores.Remove(c.Key);
                        if (c.WasAuto) restoring.Add(c.Key);
                        c.WasAuto = false;
                    }
                    catch { failedRestores.Add(c.Key); }
                    c.Plan = null; c.Target = -1;
                }
                RestoreFailed = failedRestores.Count > 0;
                if (RestoreFailed) { keepPaused = false; EventLog.Note("请求恢复风扇控制失败，自动接管已取消"); }
                else if (Active && !keepPaused) EventLog.Note("已请求交还主板控制");
                if (!keepPaused) { pausedPlans.Clear(); GamePaused = false; calmSince = 0; }
                downSince.Clear(); spinUntil.Clear(); Active = false;
                watchdog?.Dispose(); watchdog = null;
                SetNote(message ?? L.T("已请求恢复主板自动控制。"), alert: alert || RestoreFailed, handback: handback);
            }
        }
        void CloseHardware(bool exiting = false)
        {
            if (Active || GamePaused || RestoreFailed) Restore();
            if (RestoreFailed && !exiting) return;
            controls.Clear();
            foreach (var c in channels.Values) { c.Rpm = c.Percent = -1; c.Writable = false; }
            CpuTemp = CpuPower = 0;
            var old = pc; pc = null; old?.Close();
        }
        public void Dispose() { lock (gate) { CloseHardware(true); } }
    }
}

