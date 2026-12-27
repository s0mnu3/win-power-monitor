using System;
using System.IO;
using System.Text;

namespace WattTray
{
    // Event-only, bounded diagnostics. Exclude process names, command lines and exception text.
    static class EventLog
    {
        static readonly object Gate = new object();
        public static bool Enabled;
        public static void Note(string message)
        {
            if (!Enabled) return;
            lock (Gate)
            {
                try
                {
                    var path = Path.Combine(Program.Folder, "WattTray.log");
                    var log = new FileInfo(path);
                    if (log.Exists && log.Length >= 256 * 1024)
                    {
                        File.Copy(path, path + ".1", true);
                        File.WriteAllText(path, "", Encoding.UTF8);
                    }
                    File.AppendAllText(path, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}   {message}{Environment.NewLine}", Encoding.UTF8);
                }
                catch (Exception) { /* Logging must not interrupt cooling or collection. */ }
            }
        }
    }
}
