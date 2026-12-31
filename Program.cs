using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace WattTray
{
    sealed class Engine : IDisposable
    {
        public readonly FanHub Fans = new FanHub();
        public volatile Sample Latest = new Sample();
        public volatile Options Settings;
        public volatile string Error = "";
        public readonly string Path;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop;
        Thread thread;
        public event Action Updated;
        public Engine(string path)
        {
            Path = path;
            using (var store = new History(path)) Settings = store.Load();
        }
        public void Start()
        {
            thread = new Thread(Loop) { Name = "WattTray sampler", IsBackground = true };
            thread.Start();
        }
        public void Scan() { Fans.Scan(); wake.Set(); }
        public void SampleSoon() => wake.Set();
        volatile bool panelVisible;
        volatile bool autoApplyPending = true;
        volatile bool resumeApplyPending;
        int suspendedWithFans;
        int powerResumed;
        internal bool ShouldAutoApply(Options settings) =>
            resumeApplyPending || (autoApplyPending && settings.AutoApplyFans);
        public void OnSuspend()
        {
            if (Fans.Active || Fans.GamePaused || resumeApplyPending)
            {
                Interlocked.Exchange(ref suspendedWithFans, 1);
                resumeApplyPending = false;
                if (Fans.Active || Fans.GamePaused)
                    Fans.Restore(L.T("进入睡眠，已请求恢复主板控制。"));
            }
        }
        public void OnResume()
        {
            Interlocked.Exchange(ref powerResumed, 1);
            SampleSoon();
        }
        public void RestoreFans()
        {
            Interlocked.Exchange(ref suspendedWithFans, 0);
            autoApplyPending = false;
            resumeApplyPending = false;
            Fans.Restore();
        }
        internal bool ConsumeResume(bool slept, bool wasControlled)
        {
            bool resumed = Interlocked.Exchange(ref powerResumed, 0) != 0 || slept;
            if (!resumed) return false;
            bool hadFans = Interlocked.Exchange(ref suspendedWithFans, 0) != 0 || wasControlled || Fans.Active || Fans.GamePaused;
            if (Fans.Active || Fans.GamePaused)
                Fans.Restore(L.T(hadFans ? "系统已唤醒，正在恢复风扇方案…" : "系统已唤醒，请重新选择通道。"));
            if (hadFans)
            {
                resumeApplyPending = true;
                EventLog.Note("系统已唤醒，等待恢复上次风扇方案");
            }
            return hadFans;
        }
        public void SetPanelVisible(bool visible)
        {
            if (visible == panelVisible) return;
            panelVisible = visible;
            if (visible && thread != null) SampleSoon();
        }
        internal static int IntervalSeconds(bool fanControl, bool panel, bool battery) =>
            fanControl ? 2 : panel ? 3 : battery ? 15 : 10;
        public int Interval => IntervalSeconds(Fans.Active || Fans.GamePaused || (ShouldAutoApply(Settings) && Host.Admin && FanHub.Driver), panelVisible, Latest.Line == PowerLineStatus.Offline);
        void Loop()
        {
            double autoApplyWaitUntil = 0;
            int autoApplyTries = 0;
            while (!stop)
            {
                try
                {
                    using (var db = new History(Path))
                    using (var gpu = new GpuMonitor(Host.Graphics))
                    using (var processes = new Processes())
                    {
                        var apps = Settings.Apps;
                        var luid = Host.Graphics.Selected?.EngineId;
                        using (var meters = new Meters(apps && luid != null && Host.Graphics.DiscreteCount == 1, luid))
                        {
                            Sample previous = null;
                            bool wasControlled = false;
                            while (!stop && apps == Settings.Apps)
                            {
                                var settings = Settings;
                                var now = new Sample { Other = settings.Other };
                                if (settings.IsLaptop) Host.ReadSupply(now);
                                meters.Read();
                                gpu.Read(now);
                                now.Apps = processes.Read(meters, apps);
                                now.Conflict = processes.Conflict;
                                now.Load = processes.Busy;
                                now.GameFull = (Fans.Active || Fans.GamePaused || ShouldAutoApply(settings)) && Host.FullscreenGame;
                                now.Engines = meters.GpuAvailable && now.Gpu > 0;
                                Fans.SyncGpu(now.GpuName, now.GpuFans);
                                bool slept = previous != null && History.SleepBetween(previous, now) > 0;
                                if (ConsumeResume(slept, wasControlled))
                                {
                                    autoApplyTries = 0;
                                    autoApplyWaitUntil = Host.Ticks + 4;
                                }
                                if (Fans.Active || Fans.GamePaused)
                                {
                                    autoApplyPending = false;
                                    resumeApplyPending = false;
                                }
                                if (ShouldAutoApply(settings) && Host.Admin && FanHub.Driver && !now.Conflict && !Fans.Active && !Fans.GamePaused)
                                {
                                    var saved = db.EnabledFanPlans(Host.Board);
                                    if (saved.Count == 0) { autoApplyPending = false; resumeApplyPending = false; }
                                    else if (!Fans.HasScanned) Fans.Scan();
                                }
                                Fans.Tick(now.Conflict, now.GpuTemp, now.HasDiscreteGpu, now.GameFull, now.GpuUtil, now.Gpu, settings.GameMode, settings.GameGpuPct, settings.GameGpuWatts);
                                now.CpuTemp = Fans.CpuTemp;
                                if (ShouldAutoApply(settings) && Host.Admin && FanHub.Driver && !now.Conflict && !Fans.Active && !Fans.GamePaused && Host.Ticks >= autoApplyWaitUntil)
                                {
                                    var saved = db.EnabledFanPlans(Host.Board);
                                    if (saved.Count == 0) { autoApplyPending = false; resumeApplyPending = false; }
                                    else if (now.CpuTemp > 0 && now.GpuFeedbackOk)
                                    {
                                        if (settings.GameMode > 0 && FanHub.IsHighGpuOrGame(now.GameFull, now.GpuUtil, now.Gpu, settings.GameGpuPct, settings.GameGpuWatts))
                                        {
                                            if (settings.GameMode == 2)
                                                Fans.EnterGamePaused(saved, L.T(now.GameFull ? "检测到全屏 3D 游戏" : "检测到显卡高负载"));
                                            autoApplyPending = false;
                                            resumeApplyPending = false;
                                        }
                                        else
                                        {
                                            int applied = Fans.AutoApply(saved, now, resumeApplyPending);
                                            if (applied > 0 || ++autoApplyTries >= 10)
                                            {
                                                autoApplyPending = false;
                                                resumeApplyPending = false;
                                            }
                                        }
                                    }
                                    else if (++autoApplyTries >= 15)
                                    {
                                        autoApplyPending = false;
                                        resumeApplyPending = false;
                                    }
                                }
                                wasControlled = Fans.Active || Fans.GamePaused;
                                if (previous != null && !slept && meters.Package > 0 && meters.Package < 2000)
                                {
                                    now.Cpu = meters.Package;
                                    now.CpuSource = "RAPL";
                                }
                                else if (previous != null && !slept && Fans.CpuPower > 0)
                                {
                                    now.Cpu = Fans.CpuPower; now.CpuSource = "LHM";
                                }
                                else now.CpuSource = L.T(previous == null || slept ? "等待采样" : "系统未提供 CPU 封装功耗");
                                double core = meters.Cores > 0 && meters.Cores <= now.Cpu ? meters.Cores : Math.Max(0, now.Cpu - settings.CpuBase);
                                double gpuAlloc = now.HasDiscreteGpu ? Math.Max(0, now.Gpu - settings.GpuBase) : 0;
                                Processes.Allocate(now.Apps, core, gpuAlloc);
                                if (previous != null) db.Record(previous, now, settings);
                                now.TodayAcWh = db.TodayAcWh(out bool hasToday);
                                now.TodayHasData = hasToday;
                                if (Error != "") EventLog.Note("采集恢复");
                                Error = "";
                                Latest = now;
                                Updated?.Invoke();
                                int ms = previous == null ? 1000 : Interval * 1000;
                                previous = now;
                                if (stop) break;
                                wake.WaitOne(Math.Max(100, ms - (int)((Host.Ticks - now.Time) * 1000)));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Fans.Restore(L.T("采集异常，已请求恢复主板控制。"), alert: true);
                    if (Error != ex.Message) EventLog.Note("采集异常 " + ex.GetType().Name);
                    Error = ex.Message;
                    Updated?.Invoke();
                    if (!stop) wake.WaitOne(10000);
                }
            }
        }
        public void Dispose()
        {
            stop = true; wake.Set();
            if (thread != null) thread.Join();
            Fans.Dispose(); wake.Dispose();
        }
    }

    sealed class Tray : ApplicationContext
    {
        readonly Engine engine;
        readonly NotifyIcon notify;
        readonly Icon icon;
        readonly Control dispatch = new Control();
        readonly RegisteredWaitHandle wait, waitStop;
        Dashboard window;
        ToolStripMenuItem mOpen, mFans, mRestore, mExit;
        Locale lastLocale;
        string lastNote = "";
        bool closing;
        public Tray(Engine e, EventWaitHandle show, bool hidden, bool fanPage, EventWaitHandle stopEvent = null)
        {
            engine = e;
            icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var menu = new ContextMenuStrip();
            mOpen = (ToolStripMenuItem)menu.Items.Add("", null, (s, a) => Open());
            mFans = (ToolStripMenuItem)menu.Items.Add("", null, (s, a) => Open(3));
            mRestore = (ToolStripMenuItem)menu.Items.Add("", null, (s, a) => engine.RestoreFans());
            menu.Items.Add(new ToolStripSeparator());
            mExit = (ToolStripMenuItem)menu.Items.Add("", null, (s, a) => ExitThread());
            UpdateMenuText();
            notify = new NotifyIcon { Icon = icon, Visible = true, Text = $"WattTray {Program.VersionTag}", ContextMenuStrip = menu };
            notify.MouseClick += (s, a) => { if (a.Button == MouseButtons.Left) Open(); };
            dispatch.CreateControl();
            wait = ThreadPool.RegisterWaitForSingleObject(show, (o, b) => Post(() => Open()), null, -1, false);
            if (stopEvent != null) waitStop = ThreadPool.RegisterWaitForSingleObject(stopEvent, (o, b) => Post(ExitThread), null, -1, true);
            e.Updated += () => Post(Refresh);
            SystemEvents.PowerModeChanged += Power;
            SystemEvents.SessionEnding += Ending;
            if (!hidden) Open(fanPage ? 3 : 0);
            e.Start();
        }
        void UpdateMenuText()
        {
            lastLocale = L.Current;
            mOpen.Text = $"{L.T("打开 WattTray")}  {Program.VersionTag}";
            mFans.Text = L.T("风扇散热");
            mRestore.Text = L.T("恢复主板控制");
            mExit.Text = L.T("退出并停止记录");
        }
        void Power(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) engine.OnSuspend();
            if (e.Mode == PowerModes.Resume) engine.OnResume();
            if (e.Mode == PowerModes.StatusChange) engine.SampleSoon();
        }
        void Ending(object s, SessionEndingEventArgs e) { if (engine.Fans.Active) engine.Fans.Restore(); }
        void Post(Action fn)
        {
            try { if (!closing) dispatch.BeginInvoke(fn); } catch (InvalidOperationException) { }
        }
        void Open(int page = -1)
        {
            if (window == null || window.IsDisposed)
            {
                window = new Dashboard(engine, icon, ExitThread);
                window.Resize += (s, e) => engine.SetPanelVisible(((Form)s).WindowState != FormWindowState.Minimized);
                window.FormClosed += (s, e) => { engine.SetPanelVisible(false); window = null; BufferedGraphicsManager.Current.Invalidate(); };
            }
            if (page >= 0) window.Navigate(page);
            window.Show(); window.WindowState = FormWindowState.Normal; window.Activate();
            engine.SetPanelVisible(true);
        }
        internal static string FormatTooltip(Sample s, Options o, bool fanActive, bool gamePaused, bool restoreFailed, string error)
        {
            if (restoreFailed) return L.T("WattTray · 交还主板失败，请立即检查散热");
            if (!string.IsNullOrEmpty(error)) return L.T("WattTray · 采集异常，正在重试");
            string F(double v) => v > 0 ? v.ToString("0.0") + " W" : "—";
            string gpuLine = s.IntegratedOnly ? L.T("核显不另计") : s.GpuSleeping ? L.T("独显休眠") : $"GPU {F(s.Gpu)}";
            string stateLine = fanActive ? L.T("调速中") : gamePaused ? L.T("游戏交还主板") : s.Complete ? L.T("整机估算") : L.T("读数不全");
            string costText = s.TodayHasData ? L.FormatCost(s.TodayAcWh, o.Rate) : "—";
            string tip = $"CPU {F(s.Cpu)}  {gpuLine}\n{stateLine} {F(s.Complete ? s.Watts : 0)}\n{L.T("今日电费")} {costText}";
            return tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }
        void Refresh()
        {
            if (lastLocale != L.Current) UpdateMenuText();
            notify.Text = FormatTooltip(engine.Latest, engine.Settings, engine.Fans.Active, engine.Fans.GamePaused, engine.Fans.RestoreFailed, engine.Error);
            if (window != null && !window.IsDisposed) window.Reload();
            string note = engine.Fans.Message;
            if (note != lastNote && engine.Fans.Alert && !string.IsNullOrEmpty(note))
                notify.ShowBalloonTip(5000, L.T("WattTray · 风扇"), note, ToolTipIcon.Warning);
            lastNote = note;
        }
        protected override void ExitThreadCore()
        {
            if (closing) return;
            closing = true;
            SystemEvents.PowerModeChanged -= Power;
            SystemEvents.SessionEnding -= Ending;
            wait.Unregister(null);
            waitStop?.Unregister(null);
            window?.Dispose();
            notify.Visible = false;
            notify.ContextMenuStrip.Dispose(); notify.Dispose(); icon.Dispose(); dispatch.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Startup
    {
        const string TaskName = "WattTray";
        static bool RunSchtasks(string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (p == null) return false;
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }
        public static bool HasElevatedTask() => RunSchtasks($"/Query /TN \"{TaskName}\"");
        public static bool IsEnabled(string exe)
        {
            bool runKey = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", "WattTray", null) is string command &&
                          command.IndexOf(exe, StringComparison.OrdinalIgnoreCase) >= 0;
            return runKey || HasElevatedTask();
        }
        public static void Set(bool enabled, string exe, bool preferElevated)
        {
            if (!enabled)
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    key?.DeleteValue("WattTray", false);
                RunSchtasks($"/Delete /TN \"{TaskName}\" /F");
                return;
            }
            if (preferElevated && Host.Admin)
            {
                if (RunSchtasks($"/Create /F /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --tray\" /SC ONLOGON /RL HIGHEST"))
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                        key?.DeleteValue("WattTray", false);
                    return;
                }
            }
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                key?.SetValue("WattTray", "\"" + exe + "\" --tray");
        }
    }

    static class Program
    {
        [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
        internal static readonly string VersionTag = FormatVersion();
        static string FormatVersion()
        {
            var v = typeof(Program).Assembly.GetName().Version;
            if (v == null) return "v0.0.0";
            return v.Revision > 0 ? $"v{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : $"v{v.Major}.{v.Minor}.{v.Build}";
        }
        internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattTray");
        static EventWaitHandle CreateSharedEvent(string name)
        {
            var security = new System.Security.AccessControl.EventWaitHandleSecurity();
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            if (user != null)
                security.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(
                    user, System.Security.AccessControl.EventWaitHandleRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            return new EventWaitHandle(false, EventResetMode.AutoReset, name, out _, security);
        }
        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool test = args.Contains("--test");
            try
            {
                if (args.Contains("--board-probe")) return BoardProbe.Run();
#if DEBUG
                if (args.Contains("--preview")) return Dashboard.Preview();
#endif
                if (test) return Checks.Run();
                if (args.Contains("--probe")) return Checks.Probe();
                if (args.Contains("--smoke")) return Checks.Smoke();
                Directory.CreateDirectory(Folder);
                using (var mutex = new Mutex(false, @"Local\WattTray.Collector"))
                using (var show = CreateSharedEvent(@"Local\WattTray.Show"))
                using (var stopEvent = CreateSharedEvent(@"Local\WattTray.Exit"))
                {
                    bool owner;
                    try { owner = mutex.WaitOne(args.Contains("--fans") || args.Contains("--no-elevate") ? 8000 : 0); }
                    catch (AbandonedMutexException) { owner = true; }
                    if (!owner) { show.Set(); return 0; }
                    if (!Host.Admin && FanHub.Driver && !args.Contains("--tray") && !args.Contains("--no-elevate"))
                    {
                        bool needAuto = false;
                        try
                        {
                            using (var store = new History(Path.Combine(Folder, "power.db")))
                                needAuto = store.Load().AutoApplyFans && store.HasEnabledFans(Host.Board);
                        }
                        catch { }
                        if (needAuto)
                        {
                            mutex.ReleaseMutex();
                            try
                            {
                                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--no-elevate") { UseShellExecute = true, Verb = "runas" });
                                return 0;
                            }
                            catch (System.ComponentModel.Win32Exception ex)
                            {
                                if (ex.NativeErrorCode != 1223) throw;
                                if (!mutex.WaitOne(2000)) { show.Set(); return 0; }
                            }
                        }
                    }
                    try
                    {
                        EventLog.Enabled = true;
                        EventLog.Note("WattTray " + Application.ProductVersion + " 启动");
                        using (var e = new Engine(Path.Combine(Folder, "power.db")))
                        {
                            e.Settings.Auto = Startup.IsEnabled(Application.ExecutablePath);
                            if (e.Settings.Auto && Host.Admin && e.Settings.AutoApplyFans && !Startup.HasElevatedTask())
                            {
                                try
                                {
                                    using (var store = new History(e.Path))
                                        if (store.HasEnabledFans(Host.Board)) Startup.Set(true, Application.ExecutablePath, true);
                                }
                                catch { }
                            }
                            EventLog.Note($"设备 {e.Settings.DeviceLabel}  电源 {e.Settings.Rated:0} W {e.Settings.SupplyTag} {e.Settings.Volts} V");
                            Application.ThreadException += (s, a) =>
                            {
                                e.Fans.Restore();
                                MessageBox.Show(a.Exception.Message, "WattTray");
                                Application.Exit();
                            };
                            AppDomain.CurrentDomain.UnhandledException += (s, a) => e.Fans.Restore();
                            using (var tray = new Tray(e, show, args.Contains("--tray"), args.Contains("--fans"), stopEvent))
                                Application.Run(tray);
                        }
                    }
                    finally { EventLog.Note("采集结束"); mutex.ReleaseMutex(); }
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (test || args.Contains("--preview") || args.Contains("--smoke") || args.Contains("--probe") || args.Contains("--board-probe")) Console.WriteLine(ex);
                else MessageBox.Show(ex.Message, "WattTray", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}


