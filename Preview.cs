#if DEBUG
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace WattTray
{
    // Only available in Debug builds. Never starts the collector or accesses fan hardware.
    sealed partial class Dashboard
    {
        internal static int Preview()
        {
            string file = Path.GetTempFileName();
            try
            {
                using (var engine = new Engine(file))
                using (var form = new Dashboard(engine, SystemIcons.Application, () => { }))
                {
                    engine.Latest.Conflict = true;
                    form.RenderPreviews();
                }
                return 0;
            }
            finally { File.Delete(file); }
        }
        void RenderPreviews()
        {
            Directory.CreateDirectory("docs");
            if (File.Exists("docs/efficiency.png")) File.Delete("docs/efficiency.png");
            var random = new Random(7);
            var now = DateTimeOffset.Now;
            var start = now.AddSeconds(-3600);
            var names = new[] { "Game.exe", "Editor.exe", "Browser.exe", "Explorer.exe", "Notes.exe", "Player.exe", "Chat.exe", "Terminal.exe", "Photos.exe", "System" };
            for (int i = 0; i < 720; i++)
            {
                double k = (i % 180);
                double Pulse(double center, double spread) => Math.Exp(-Math.Pow((k - center) / spread, 2));
                double busy = Pulse(24, 9) + Pulse(75, 16) + 1.15 * Pulse(136, 12) + .35 * Pulse(156, 8);
                double waveSlow = 0.12 * Math.Sin(i / 11.0);
                double cpu = 38 + (busy + waveSlow) * 23 + random.NextDouble() * 4.5 + Pulse(50, 3) * 21 + Pulse(112, 4.5) * 19;
                double gpu = 27 + Math.Max(0, busy + waveSlow) * (70 + random.NextDouble() * 10) + random.NextDouble() * 3.5 + Pulse(102, 3.5) * 18;
                db.db.Exec("INSERT INTO samples VALUES(?,?,?,?,?,?,?)", start.AddSeconds(5 * i + 5).ToUnixTimeSeconds(), cpu, gpu, 25, 51, 39, O.Input(cpu + gpu + 25));
                S.Cpu = cpu; S.Gpu = gpu;
            }
            S.At = now;
            S.Other = O.Other; S.GpuName = "NVIDIA GeForce RTX 5070"; S.CpuSource = "RAPL"; S.CpuTemp = 51; S.GpuTemp = 39; S.Engines = true;
            for (int i = 0; i < names.Length; i++) S.Apps[names[i]] = new Share { Cpu = 6.2 / (i + 1), Gpu = 12 / Math.Pow(i + 1, 1.6) };
            for (int i = 0; i < 28; i++) for (int j = 0; j < 24; j++)
            {
                var date = DateTime.Today.AddDays(-i).AddHours(j);
                if (date > DateTime.Now) continue;
                long key = History.Key(date);
                bool asleep = j < 7;
                double wh = asleep ? 0 : 40 + random.Next(106) + (j == 19 || j == 20 ? 70 : 0);
                double cpu = wh * .4, gpu = wh * .36;
                db.db.Exec("INSERT INTO hours VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)", key, cpu, gpu, wh * .24, asleep ? 0 : 3600, asleep ? 3600 : 0, asleep ? 1.875 : 0, 248, asleep ? 0 : 3600, asleep ? 0 : 3600, O.Input(wh), asleep ? 2.5 : 0, 266);
                if (!asleep) for (int k = 0; k < names.Length; k++)
                    db.db.Exec("INSERT INTO apps VALUES(?,?,?,?)", key, names[k], cpu * random.NextDouble() / (k + 3), gpu * random.NextDouble() / (k + 3));
            }
            // Construct client-area images without capturing the user's desktop.
            void Render(string name)
            {
                using (var bmp = new Bitmap((int)(W * scale), (int)(H * scale)))
                using (var canvas = Graphics.FromImage(bmp))
                {
                    OnPaint(new PaintEventArgs(canvas, new Rectangle(0, 0, bmp.Width, bmp.Height)));
                    if (page == 1) T(day.ToString("yyyy 年 MM 月 dd 日"), RightEdge - 172, 27, 172, 14, ink, false, 2);
                    bmp.Save(name + ".png", System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            scale = 1; W = BaseWidth; H = BaseHeight;
            Navigate(0); Render("docs/overview");
            OpenSupply(); Render("docs/supply"); CloseSupply(false);
            O.Dark = true; Theme(); period = 1; timeIndex = 3; Reload(); Render("docs/dark");
            O.Dark = false; timeIndex = 2; period = 0; Theme();
            Navigate(1); Render("docs/history");
            Navigate(2); Render("docs/apps");
            Navigate(3);
            fans = new[]
            {
                new Channel { Key = "/lpc/it8613e/0/1", Label = "Fan #2", CustomName = "CPU 风扇", Chip = "ITE IT8613E", Writable = true, Rpm = 1500 },
                new Channel { Key = "/lpc/it8613e/0/2", Label = "Fan #3", CustomName = "机箱后风", Chip = "ITE IT8613E", Writable = true, Rpm = 1005 },
                new Channel { Key = "gpu/0", Label = "显卡风扇", Chip = "GeForce RTX 5070", IsGpu = true, Writable = false, Rpm = 0, Percent = 0 },
                new Channel { Key = "/lpc/it8613e/0/0", Label = "Fan #1", Chip = "ITE IT8613E", Writable = true, Rpm = 0 },
                new Channel { Key = "/lpc/it8613e/0/3", Label = "Fan #4", Chip = "ITE IT8613E", Writable = true, Rpm = 0 }
            };
            fanKey = "/lpc/it8613e/0/1"; S.Conflict = false; Render("docs/fans");
            fanKey = "gpu/0"; Render("docs/gpu-fan");
            Navigate(4); Render("obj/settings");
            showCalibration = true; Render("obj/calibration"); showCalibration = false;
            S.Line = PowerLineStatus.Offline; S.BatteryPercent = 72; S.BatteryRate = -24.5;
            Navigate(0); Render("obj/battery");
            S.Line = PowerLineStatus.Online; S.BatteryPercent = -1; S.BatteryRate = 0;
            engine.SetPanelVisible(true);
            O.SetDeviceMode(1);
            S.Other = O.Other;
            S.Hybrid = S.HasDiscreteGpu = true;
            S.GpuSource = "NVML";
            Navigate(0); Render("obj/hybrid");
            scale = .86f; Navigate(0); Render("obj/small"); scale = 1.25f; W = 1320; H = 850; Render("obj/large");
        }
    }
}
#endif
