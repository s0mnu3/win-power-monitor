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
            var random = new Random(7);
            var now = DateTimeOffset.Now;
            var time = now.AddSeconds(-900);
            var names = new[] { "Game.exe", "Editor.exe", "Browser.exe", "Explorer.exe", "Notes.exe", "Player.exe", "Chat.exe", "Terminal.exe", "Photos.exe", "System" };
            for (int i = 0; i < 180; i++)
            {
                double Pulse(int center, int spread) => Math.Exp(-Math.Pow((i - center) / (double)spread, 2));
                double busy = Pulse(22, 8) + Pulse(73, 17) + 1.15 * Pulse(138, 11) + .4 * Pulse(155, 8);
                double cpu = 39 + busy * 22 + random.NextDouble() * 8 + Pulse(48, 2) * 26 + Pulse(112, 4) * 23;
                double gpu = 28 + busy * (69 + random.NextDouble() * 18) + random.NextDouble() * 6 + Pulse(101, 3) * 22;
                db.db.Exec("INSERT INTO samples VALUES(?,?,?,?,?,?,?)", time.AddSeconds(5 * i + 5).ToUnixTimeSeconds(), cpu, gpu, 25, 51, 39, O.Input(cpu + gpu + 25));
                S.Cpu = cpu; S.Gpu = gpu;
            }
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
            Navigate(0); Render("docs/overview"); showCurve = true; Render("docs/efficiency");
            showCurve = false; OpenSupply(); Render("docs/supply"); CloseSupply(false);
            O.Dark = true; Theme(); period = 1; Reload(); Render("docs/dark"); O.Dark = false; Theme();
            Navigate(1); Render("docs/history");
            Navigate(2); Render("docs/apps");
            Navigate(3);
            fans = new Channel[4];
            for (int i = 0; i < 4; i++) fans[i] = new Channel { Key = i.ToString(), Label = "Fan #" + (i + 1), Chip = "ITE IT8613E", Writable = true, Rpm = i == 1 ? 1500 : i == 2 ? 1005 : 0 };
            fanKey = "1"; S.Conflict = false; Render("docs/fans");
            Navigate(4); Render("obj/settings");
            scale = .86f; Navigate(0); Render("obj/small"); scale = 1.25f; W = 1240; H = 810; Render("obj/large");
        }
    }
}
#endif

