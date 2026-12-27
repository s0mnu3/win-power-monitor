using System;
using System.IO;
using System.Threading;
using System.Diagnostics;

namespace WattTray
{
    static class BoardProbe
    {
        // No control requests. Run in a short-lived process, with fresh, non-persistent settings.
        public static int Run()
        {
            Directory.CreateDirectory(Program.Folder);
            string log = Path.Combine(Program.Folder, "board-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
            using (var writer = new StreamWriter(new FileStream(log, FileMode.CreateNew, FileAccess.Write, FileShare.Read)))
            {
                writer.AutoFlush = true;
                try
                {
                    writer.WriteLine($"{Host.Board}  Admin={Host.Admin}  PawnIO={FanHub.Driver}");
                    if (!Host.Admin || !FanHub.Driver) return 2;
                    var hub = new FanHub();
                    hub.Scan();
                    for (int i = 0; i < 5; i++)
                    {
                        if (Process.GetProcessesByName("FanControl").Length > 0 || Process.GetProcessesByName("SpeedFan").Length > 0)
                        { writer.WriteLine("Another controller is running."); return 3; }
                        hub.Tick(false, 0, false);
                        var list = hub.Snapshot(out string note);
                        writer.WriteLine($"{DateTime.Now:T}  CPU={hub.CpuTemp:F1} °C  {note}");
                        foreach (var c in list)
                            writer.WriteLine($"{c.Chip}   {c.Key}   {c.Label}   {c.Rpm} RPM   PWM {c.Percent}%   Control={c.Writable}   Ready={c.Ready}");
                        if (i != 4) Thread.Sleep(1800);
                    }
                    writer.WriteLine("Done.");
                    return 0;
                }
                catch (Exception ex) { writer.WriteLine(ex); return 1; }
            }
        }
    }
}
