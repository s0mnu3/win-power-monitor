using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Forms;

namespace WattTray
{
    // Use the SQLite implementation shipped with Windows.
    sealed class Db : IDisposable
    {
        const string Lib = "winsqlite3.dll";
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_open16(string path, out IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int n, out IntPtr st, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_bind_double(IntPtr st, int i, double v);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr st, int i, string v, int n, IntPtr copy);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr st);
        [DllImport(Lib)] static extern int sqlite3_reset(IntPtr st);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr st);
        [DllImport(Lib)] static extern double sqlite3_column_double(IntPtr st, int i);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
        IntPtr db;
        readonly Dictionary<string, IntPtr> statements = new Dictionary<string, IntPtr>();
        public Db(string path)
        {
            Check(sqlite3_open16(path, out db));
            sqlite3_busy_timeout(db, 2000);
        }
        void Check(int rc)
        {
            if (rc != 0) throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)) + " (" + rc + ")");
        }
        public readonly struct Row
        {
            readonly IntPtr st;
            public Row(IntPtr s) { st = s; }
            public double this[int i] => sqlite3_column_double(st, i);
            public string Text(int i) => Marshal.PtrToStringUni(sqlite3_column_text16(st, i));
        }
        public void Exec(string sql, params object[] args) => Each(sql, null, args);
        public void Each(string sql, Action<Row> read, params object[] args)
        {
            if (!statements.TryGetValue(sql, out IntPtr s))
            {
                Check(sqlite3_prepare16_v2(db, sql, -1, out s, IntPtr.Zero));
                statements.Add(sql, s);
            }
            try
            {
                for (int i = 0; i < args.Length; i++)
                    Check(args[i] is string str ? sqlite3_bind_text16(s, i + 1, str, -1, new IntPtr(-1)) :
                          sqlite3_bind_double(s, i + 1, Convert.ToDouble(args[i])));
                int rc;
                while ((rc = sqlite3_step(s)) == 100) read?.Invoke(new Row(s));
                if (rc != 101) Check(rc);
            }
            finally { sqlite3_reset(s); }
        }
        public void Dispose() { foreach (var s in statements.Values) sqlite3_finalize(s); sqlite3_close(db); }
    }

    sealed class Options
    {
        public double Rate = .60, Rated = 850, Other = 25, Sleep = 2.5, GpuBase = 15, CpuBase = 25;
        public bool Wall = true, Auto, Dark;
        public bool Apps = true, Use115 = false, AutoApplyFans = true;
        public int Grade = 4, GameMode = 2, GameGpuPct = 35, DeviceMode = 0, Language = 0;
        public double GameGpuWatts = 75;
        readonly bool autoLaptop;
        public Options(bool? detectedLaptop = null) { autoLaptop = detectedLaptop ?? Host.DetectedLaptop; }
        public bool IsLaptop => DeviceMode == 2 || (DeviceMode == 0 && autoLaptop);
        public string DeviceLabel => DeviceMode == 0 ? L.F("自动 ({0})", L.T(IsLaptop ? "笔记本" : "台式机")) : L.T(DeviceMode == 2 ? "笔记本" : "台式机");
        public string Level => Supply.GradeName(Grade, IsLaptop);
        public string ShortLevel => Supply.ShortGradeName(Grade, IsLaptop);
        public string SupplyTag => IsLaptop ? Level : "80 PLUS " + Level;
        public int Volts => Use115 ? 115 : 230;
        public double Input(double dc) => Supply.Input(dc, Rated, Grade, Use115, IsLaptop);
        public void ApplyDeviceDefaults(bool laptop)
        {
            Rated = Supply.DefaultRated(laptop);
            Grade = Supply.DefaultGrade(laptop);
            if (laptop)
            {
                Other = 8; Sleep = .8; GpuBase = 3; CpuBase = 5; GameGpuWatts = 55;
            }
            else
            {
                Other = 25; Sleep = 2.5; GpuBase = 15; CpuBase = 25; GameGpuWatts = 75;
            }
        }
        public bool SetDeviceMode(int mode)
        {
            bool wasLaptop = IsLaptop;
            DeviceMode = mode >= 0 && mode <= 2 ? mode : 0;
            if (IsLaptop != wasLaptop) { ApplyDeviceDefaults(IsLaptop); return true; }
            return false;
        }
        // v1.2 used desktop-only presets. Keep individual user calibrations.
        public void MigrateLaptop()
        {
            var desktop = new Options(false);
            var laptop = new Options(true);
            laptop.ApplyDeviceDefaults(true);
            Rated = laptop.Rated;
            Grade = laptop.Grade;
            if (Other == desktop.Other) Other = laptop.Other;
            if (Sleep == desktop.Sleep) Sleep = laptop.Sleep;
            if (CpuBase == desktop.CpuBase) CpuBase = laptop.CpuBase;
            if (GpuBase == desktop.GpuBase) GpuBase = laptop.GpuBase;
            if (GameGpuWatts == desktop.GameGpuWatts) GameGpuWatts = laptop.GameGpuWatts;
        }
        public Options Copy() => (Options)MemberwiseClone();
    }
    sealed class Sample
    {
        public DateTimeOffset At = DateTimeOffset.Now;
        public double Time = Host.Ticks, Awake = Host.Awake;
        public double Cpu, Gpu, CpuTemp, GpuTemp, Load, Other;
        public string CpuSource = L.T("等待采样"), GpuName = "GPU", GpuSource = L.T("暂无显卡功耗读数");
        public bool Engines, Conflict, GameFull, HasDiscreteGpu, IntegratedOnly, Hybrid, MultiDiscrete, GpuSleeping;
        public int GpuUtil = -1;
        public double Watts => Cpu + Gpu + Other;
        public bool Complete => Cpu > 0 && !MultiDiscrete && (Gpu > 0 || IntegratedOnly || GpuSleeping);
        public bool GpuFeedbackOk => !MultiDiscrete && (IntegratedOnly || (GpuTemp > 0 && Gpu > 0));
        public void IdentifyGpu(GraphicsInventory inventory)
        {
            HasDiscreteGpu = inventory.Selected != null;
            MultiDiscrete = inventory.DiscreteCount > 1;
            Hybrid = HasDiscreteGpu && inventory.Integrated.Length > 0;
            IntegratedOnly = !HasDiscreteGpu && inventory.Integrated.Length > 0;
            GpuName = inventory.Selected?.Name ?? (IntegratedOnly ? inventory.Integrated : "GPU");
        }
        internal static bool ValidPower(double value) => value > 0 && value < 2000;
        public void SetGpu(double watts, double temp, double util, string source)
        {
            Gpu = ValidPower(watts) ? watts : 0;
            GpuTemp = temp > 0 && temp < 150 ? temp : 0;
            GpuUtil = util >= 0 && util <= 100 ? (int)Math.Round(util) : -1;
            GpuSource = Gpu > 0 ? source : L.F("{0} · 功耗不可用", source);
        }
        public PowerLineStatus Line = PowerLineStatus.Online;
        public bool PluggedIn => Line == PowerLineStatus.Online;
        public int BatteryPercent = -1;
        public double BatteryRate;
        public bool Charging;
        public double WallWatts(Options o) => PluggedIn ? o.Input(Watts) : 0;
        public double Input;
        public double TodayAcWh;
        public bool TodayHasData;
        public GpuFan[] GpuFans = Array.Empty<GpuFan>();
        public Dictionary<string, Share> Apps = new Dictionary<string, Share>();
    }
    sealed class Total
    {
        public double Cpu, Gpu, Other, Active, Sleep, SleepWh, Peak, CpuSec, GpuSec;
        public double AcRun, AcSleep, AcPeak;
        public double Ac => AcRun + AcSleep;
        public bool Partial => CpuSec + .01 < Active || MissingGpu;
        public bool MissingGpu;
        public double Running => Cpu + Gpu + Other;
        public double All => Running + SleepWh;
        public double Average => Active > 0 ? Running * 3600 / Active : 0;
        public double SleepAvg => Sleep > 0 ? SleepWh * 3600 / Sleep : 0;
        public bool Has => Active + Sleep > 0;
        public void Add(Total v)
        {
            AcRun += v.AcRun; AcSleep += v.AcSleep; AcPeak = Math.Max(AcPeak, v.AcPeak);
            MissingGpu |= v.MissingGpu;
            Cpu += v.Cpu; Gpu += v.Gpu; Other += v.Other; Active += v.Active; Sleep += v.Sleep;
            SleepWh += v.SleepWh; Peak = Math.Max(Peak, v.Peak); CpuSec += v.CpuSec; GpuSec += v.GpuSec;
        }
        public static Total Sum(IEnumerable<Total> groups)
        {
            var total = new Total(); foreach (var g in groups) total.Add(g); return total;
        }
    }

    sealed class History : IDisposable
    {
        public const int MaxInterval = 20;
        internal readonly Db db;
        public History(string path)
        {
            db = new Db(path);
            db.Exec("PRAGMA journal_mode=WAL");
            db.Exec("PRAGMA synchronous=NORMAL");
            db.Exec("PRAGMA cache_size=-512");
            db.Exec("CREATE TABLE IF NOT EXISTS profiles(id TEXT PRIMARY KEY,lo INTEGER,mid INTEGER,hi INTEGER,fixed INTEGER,manual INTEGER,t1 INTEGER DEFAULT 50,t2 INTEGER DEFAULT 66,t3 INTEGER DEFAULT 80,t4 INTEGER DEFAULT 90,top INTEGER DEFAULT 100,lim INTEGER DEFAULT 90,enabled INTEGER DEFAULT 0)");
            var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            db.Each("PRAGMA table_info(profiles)", r => cols.Add(r.Text(1)));
            void Ensure(string col, int def) { if (!cols.Contains(col)) db.Exec($"ALTER TABLE profiles ADD COLUMN {col} INTEGER DEFAULT {def}"); }
            Ensure("t1", 50); Ensure("t2", 66); Ensure("t3", 80); Ensure("t4", 90); Ensure("top", 100); Ensure("lim", 90); Ensure("enabled", 0);
            db.Exec("CREATE TABLE IF NOT EXISTS names(id TEXT PRIMARY KEY,name TEXT)");
            db.Exec("CREATE TABLE IF NOT EXISTS prefs(key TEXT PRIMARY KEY, value REAL)");
            db.Exec("CREATE TABLE IF NOT EXISTS samples(ts INTEGER PRIMARY KEY,cpu REAL,gpu REAL,other REAL,ct REAL,gt REAL,input REAL)");
            db.Exec("CREATE TABLE IF NOT EXISTS hours(h INTEGER PRIMARY KEY,cpu REAL,gpu REAL,other REAL,active REAL,sleep REAL,sleepwh REAL,peak REAL,cs REAL,gs REAL,acRun REAL,acSleep REAL,acPeak REAL)");
            db.Exec("CREATE TABLE IF NOT EXISTS apps(h INTEGER,name TEXT COLLATE NOCASE,cpu REAL,gpu REAL,PRIMARY KEY(h,name)) WITHOUT ROWID");
            db.Exec("CREATE TABLE IF NOT EXISTS sleeps(ts INTEGER PRIMARY KEY,seconds REAL,wh REAL)");
            db.Exec("CREATE TABLE IF NOT EXISTS incomplete_gpu(h INTEGER PRIMARY KEY)");
        }
        public Options Load(bool? detectedLaptop = null)
        {
            var o = new Options(detectedLaptop);
            int count = 0;
            bool hasDeviceMode = false;
            db.Each("SELECT key,value FROM prefs", r =>
            {
                count++;
                var f = typeof(Options).GetField(r.Text(0));
                if (r.Text(0) == nameof(Options.DeviceMode)) hasDeviceMode = true;
                if (f != null) f.SetValue(o, Convert.ChangeType(r[1], f.FieldType));
            });
            if (count == 0) o.ApplyDeviceDefaults(o.IsLaptop);
            else if (!hasDeviceMode && o.IsLaptop) o.MigrateLaptop();
            if (o.DeviceMode < 0 || o.DeviceMode > 2) o.DeviceMode = 0;
            if (o.Language < 0 || o.Language > 4) o.Language = 0;
            L.Apply(o.Language);
            bool laptop = o.IsLaptop;
            if (o.Grade < 0 || o.Grade >= Supply.GradesFor(laptop).Length) o.Grade = Supply.DefaultGrade(laptop);
            if (o.Rated < Supply.MinWatts(laptop) || o.Rated > Supply.MaxWatts(laptop)) o.Rated = Supply.DefaultRated(laptop);
            if (o.GameMode < 0 || o.GameMode > 2) o.GameMode = 2;
            if (o.GameGpuPct < 15 || o.GameGpuPct > 95) o.GameGpuPct = 35;
            if (o.GameGpuWatts < 15 || o.GameGpuWatts > 350) o.GameGpuWatts = laptop ? 55 : 75;
            return o;
        }
        public void Save(Options o)
        {
            Transaction(() =>
            {
                foreach (var f in typeof(Options).GetFields())
                    db.Exec("INSERT OR REPLACE INTO prefs VALUES(?,?)", f.Name, f.GetValue(o));
            });
        }
        void Transaction(Action action)
        {
            db.Exec("BEGIN IMMEDIATE");
            try { action(); db.Exec("COMMIT"); }
            catch { db.Exec("ROLLBACK"); throw; }
        }
        long cleaned;
        internal static long Key(DateTime d) => d.Year * 1000000L + d.Month * 10000 + d.Day * 100 + d.Hour;
        internal static double SleepBetween(Sample a, Sample b)
        {
            double diff = b.Time - a.Time - (b.Awake - a.Awake);
            return diff > 1 ? Math.Min(diff, b.Time - a.Time) : 0;
        }
        public void Record(Sample a, Sample b, Options o)
        {
            double seconds = b.Time - a.Time, sleep = SleepBetween(a, b);
            double active = seconds - sleep;
            if (seconds <= 0 || Math.Abs((b.At - a.At).TotalSeconds - seconds) > 3) return;
            long stamp = b.At.ToUnixTimeSeconds();
            Transaction(() =>
            {
                if (stamp >= cleaned)
                {
                    db.Exec("DELETE FROM samples WHERE ts<?", stamp - 14 * 86400);
                    cleaned = stamp + 3600;
                }
                if (sleep > 0)
                {
                    // The precise time of an unplug during sleep is unknown.
                    double sleepInput = a.PluggedIn && b.PluggedIn ? o.Sleep : 0;
                    db.Exec("INSERT OR REPLACE INTO sleeps VALUES(?,?,?)", stamp, sleep, sleep * sleepInput / 3600);
                    Split(b.At.AddSeconds(-seconds), sleep, (h, s) => WriteHour(h, 0, s, b, o, sleepInput));
                }
                if (active <= 0 || active > MaxInterval || (b.Cpu == 0 && b.Gpu == 0)) return;
                double input = b.WallWatts(o);
                // Preserve a real zero on battery and a gap for unknown supply.
                db.Exec("INSERT OR REPLACE INTO samples VALUES(?,?,?,?,?,?,NULLIF(?,-1))", stamp, b.Cpu, b.Gpu, b.Other, b.CpuTemp, b.GpuTemp,
                    b.Line == PowerLineStatus.Unknown ? -1 : input);
                Split(b.At.AddSeconds(-active), active, (h, s) => WriteHour(h, s, 0, b, o, input));
            });
        }
        // Advance on the UTC timeline, then bucket by local clock. Repeated hours are combined.
        internal static void Split(DateTimeOffset start, double seconds, Action<long, double> put)
        {
            while (seconds > .000001)
            {
                var d = start.LocalDateTime;
                double duration = Math.Min(seconds, (TimeSpan.TicksPerHour - d.Ticks % TimeSpan.TicksPerHour) / (double)TimeSpan.TicksPerSecond);
                put(Key(d), duration);
                seconds -= duration;
                start = start.AddTicks((long)Math.Round(duration * TimeSpan.TicksPerSecond));
            }
        }
        void WriteHour(long h, double active, double sleep, Sample b, Options o, double wallWatts)
        {
            double k = active / 3600;
            if (active > 0 && (b.MultiDiscrete || (b.HasDiscreteGpu && !b.GpuSleeping && b.Gpu <= 0)))
                db.Exec("INSERT OR IGNORE INTO incomplete_gpu VALUES(?)", h);
            db.Exec(@"INSERT INTO hours VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?) ON CONFLICT(h) DO UPDATE SET
                cpu=cpu+excluded.cpu,gpu=gpu+excluded.gpu,other=other+excluded.other,active=active+excluded.active,
                sleep=sleep+excluded.sleep,sleepwh=sleepwh+excluded.sleepwh,peak=max(peak,excluded.peak),
                cs=cs+excluded.cs,gs=gs+excluded.gs,acRun=acRun+excluded.acRun,acSleep=acSleep+excluded.acSleep,
                acPeak=max(acPeak,excluded.acPeak)", h, b.Cpu * k, b.Gpu * k, b.Other * k, active, sleep, sleep * o.Sleep * Supply.StandbyEfficiency / 3600,
                active > 0 ? b.Watts : 0, b.Cpu > 0 ? active : 0, b.Gpu > 0 ? active : 0,
                wallWatts * k, sleep * wallWatts / 3600, active > 0 ? wallWatts : 0);
            if (active > 0 && o.Apps)
                foreach (var pair in b.Apps)
                    if (pair.Value.Sum > 0) db.Exec(@"INSERT INTO apps VALUES(?,?,?,?) ON CONFLICT(h,name)
                        DO UPDATE SET cpu=cpu+excluded.cpu,gpu=gpu+excluded.gpu", h, pair.Key, pair.Value.Cpu * k, pair.Value.Gpu * k);
        }
        static Total[] Empty(int count) => Enumerable.Range(0, count).Select(_ => new Total()).ToArray();
        public Total[] Range(DateTime start, int days, bool hourly = false)
        {
            start = start.Date;
            var result = Empty(days * (hourly ? 24 : 1));
            db.Each("SELECT *,EXISTS(SELECT 1 FROM incomplete_gpu i WHERE i.h=hours.h) FROM hours WHERE h>=? AND h<?", r =>
            {
                long h = (long)r[0];
                var d = new DateTime((int)(h / 1000000), (int)(h / 10000 % 100), (int)(h / 100 % 100));
                int day = (d - start).Days;
                result[hourly ? day * 24 + (int)(h % 100) : day].Add(new Total
                {
                    Cpu = r[1],
                    Gpu = r[2],
                    Other = r[3],
                    Active = r[4],
                    Sleep = r[5],
                    SleepWh = r[6],
                    Peak = r[7],
                    CpuSec = r[8],
                    GpuSec = r[9],
                    AcRun = r[10],
                    AcSleep = r[11],
                    AcPeak = r[12],
                    MissingGpu = r[13] != 0
                });
            }, Key(start), Key(start.AddDays(days)));
            return result;
        }
        public double TodayAcWh(out bool hasData)
        {
            var today = DateTime.Today;
            double ac = 0;
            bool has = false;
            db.Each("SELECT IFNULL(SUM(acRun+acSleep),0), COUNT(*) FROM hours WHERE h>=? AND h<?", r =>
            {
                ac = r[0];
                has = r[1] > 0;
            }, Key(today), Key(today.AddDays(1)));
            hasData = has;
            return ac;
        }
        public List<Sample> Recent()
        {
            var data = new List<Sample>();
            db.Each("SELECT ts,cpu,gpu,other,IFNULL(input,-1) FROM samples WHERE ts>=? ORDER BY ts", r =>
                data.Add(new Sample { At = DateTimeOffset.FromUnixTimeSeconds((long)r[0]), Cpu = r[1], Gpu = r[2], Other = r[3], Input = r[4] }),
                DateTimeOffset.Now.ToUnixTimeSeconds() - 3600);
            return data;
        }
        public Dictionary<string, string> FanNames()
        {
            var data = new Dictionary<string, string>();
            db.Each("SELECT id,name FROM names", r =>
            {
                string id = r.Text(0), name = r.Text(1);
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name)) data[id] = name;
            });
            return data;
        }
        public void SaveFanName(string id, string name)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            string clean = (name ?? "").Trim();
            if (clean.Length > 20) clean = clean.Substring(0, 20).Trim();
            if (clean.Length == 0) db.Exec("DELETE FROM names WHERE id=?", id);
            else db.Exec("INSERT OR REPLACE INTO names VALUES(?,?)", id, clean);
        }
        public void SaveFanProfile(string board, string key, FanPlan plan, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(key) || plan == null || !plan.Valid) return;
            db.Exec("INSERT OR REPLACE INTO profiles(id,lo,mid,hi,fixed,manual,t1,t2,t3,t4,top,lim,enabled) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                board + "|" + key, plan.Low, plan.Mid, plan.High, plan.Fixed, plan.Manual ? 1 : 0,
                plan.T1, plan.T2, plan.T3, plan.T4, plan.Top, plan.Limit, enabled ? 1 : 0);
        }
        public Dictionary<string, FanPlan> EnabledFanPlans(string board)
        {
            var result = new Dictionary<string, FanPlan>();
            string prefix = board + "|";
            db.Each("SELECT id,lo,mid,hi,fixed,manual,t1,t2,t3,t4,top,lim FROM profiles WHERE enabled=1", r =>
            {
                string id = r.Text(0);
                if (string.IsNullOrEmpty(id) || !id.StartsWith(prefix, StringComparison.Ordinal)) return;
                string key = id.Substring(prefix.Length);
                var p = new FanPlan
                {
                    Low = (int)r[1], Mid = (int)r[2], High = (int)r[3], Fixed = (int)r[4], Manual = r[5] != 0,
                    T1 = (int)r[6], T2 = (int)r[7], T3 = (int)r[8], T4 = (int)r[9], Top = (int)r[10], Limit = (int)r[11]
                };
                if (p.Top < p.High || p.Top > 100) p.Top = Math.Max(p.High, 100);
                if (p.Limit < 65 || p.Limit > FanPlan.EmergencyTemp) p.Limit = 90;
                if (!(p.T1 >= FanPlan.MinTemp && p.T1 <= p.T2 - 2 && p.T2 <= p.T3 - 2 && p.T3 <= p.T4 - 2 && p.T4 <= FanPlan.MaxTemp))
                {
                    p.T1 = 50; p.T2 = 66; p.T3 = 80; p.T4 = 90;
                }
                if (p.Valid) result[key] = p;
            });
            return result;
        }
        public bool HasEnabledFans(string board) => EnabledFanPlans(board).Count > 0;
        public void ClearEnabledFans(string board)
        {
            string prefix = board + "|";
            var ids = new List<string>();
            db.Each("SELECT id FROM profiles WHERE enabled=1", r =>
            {
                string id = r.Text(0);
                if (!string.IsNullOrEmpty(id) && id.StartsWith(prefix, StringComparison.Ordinal)) ids.Add(id);
            });
            if (ids.Count == 0) return;
            Transaction(() => { foreach (var id in ids) db.Exec("UPDATE profiles SET enabled=0 WHERE id=?", id); });
        }
        public Dictionary<string, Share> Ranking(DateTime from, DateTime until)
        {
            var data = new Dictionary<string, Share>();
            db.Each("SELECT name,sum(cpu),sum(gpu) FROM apps WHERE h>=? AND h<? GROUP BY name", r =>
                data[r.Text(0)] = new Share { Cpu = r[1], Gpu = r[2] }, Key(from), Key(until));
            return data;
        }
        public Total[] Trend(string name, DateTime start)
        {
            var result = Empty(168);
            db.Each("SELECT h,cpu,gpu FROM apps WHERE name=? AND h>=? AND h<?", r =>
            {
                long h = (long)r[0];
                var d = new DateTime((int)(h / 1000000), (int)(h / 10000 % 100), (int)(h / 100 % 100));
                result[(d - start).Days * 24 + (int)(h % 100)] = new Total { Cpu = r[1], Gpu = r[2], Active = 1 };
            }, name, Key(start), Key(start.AddDays(7)));
            return result;
        }
        public void Dispose() => db.Dispose();
    }
}

