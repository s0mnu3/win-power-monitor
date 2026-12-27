using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WattTray
{
    static class Checks
    {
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
                var o = new Options { Other = 30, Rate = .72, Wall = true, Dark = true };
                var midnight = new DateTimeOffset(DateTime.Today);
                using (var store = new History(path))
                {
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
                    var other = o.Copy(); other.Rated = 1000; other.Grade = 3; other.Use115 = true;
                    store.Save(other);
                    var restored = store.Load();
                    Assert(restored.Grade == 3 && restored.Use115 && restored.Rated == 1000 && restored.Input(100) > o.Input(100), "supply profile persisted");
                    Assert(Math.Abs(store.Range(DateTime.Today, 1)[0].Ac - t.Ac) < 1e-8, "historical AC unchanged by supply edits");
                    store.Save(o);
                    var curve = new FanPlan();
                    Assert(curve.Valid && curve.Target(0) == 50 && curve.Target(60) == 68 && curve.Target(80) == 100, "fan curve endpoints");
                    curve.Manual = true; curve.Fixed = 50;
                    Assert(curve.Target(79) >= 90 && curve.Target(80) == 100, "thermal override");
                    var channel = new Channel { Chip = "ITE IT8613E", Rpm = 1500, Writable = true };
                    Assert(channel.FirmwareAuto && channel.Ready, "IT8613E automatic PWM unavailable, RPM valid");
                    channel.Target = 65;
                    Assert(!channel.Verified && !channel.Ready, "null PWM rejected after takeover");
                    channel.Percent = 66;
                    Assert(channel.Verified, "PWM feedback within tolerance");
                    channel.Rpm = 0;
                    Assert(!channel.Verified && !channel.Ready, "lost tachometer blocks control");
                    Assert(new SafeDefaults().GetValue("/lpc/control/1/control/value", "0") == "100", "control initialization duty");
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
                            show.Set();
                        }
                        if (step >= 25)
                        {
                            var win = Application.OpenForms.OfType<Dashboard>().FirstOrDefault();
                            if (win != null)
                            {
                                Console.WriteLine("Tray window opened");
                                win.Close();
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
                        return stats.Has && engine.Error == "" ? 0 : 1;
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
                            Console.WriteLine($"{s.At:HH:mm:ss}  CPU {s.Cpu:F2} W ({s.CpuSource})  {s.GpuName} {s.Gpu:F2} W {s.GpuTemp} C   apps {s.Apps.Count} GPU engines {s.Engines}  conflict {s.Conflict} {engine.Error}");
                            if (++count == 2) { start = process.TotalProcessorTime; clock.Restart(); }
                            if (count >= 6 || engine.Error != "") done.Set();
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
