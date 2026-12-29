using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace WattTray
{
    sealed partial class Dashboard
    {
        int timeIndex = 2;
        readonly bool[] series = { true, true, true };
        static readonly int[] Windows = { 60, 300, 900, 3600 };
        static string CpuModel => Host.Cpu.Replace("AMD Ryzen ", "Ryzen ").Replace("Intel(R) ", "").Replace("(TM)", "").Split(new[] { " 8-Core", " 12-Core", " 16-Core", " 6-Core" }, StringSplitOptions.None)[0];

        void Overview()
        {
            var s = S; var today = Total.Sum(hours);
            T(L.FormatFullDate(DateTime.Today), X + 132, 29, 208, 14, muted);
            Basis(RightEdge - 178);
            const int topH = 146, gap = 14;
            int w1 = Content * 28 / 100, w4 = Content * 24 / 100;
            int w2 = (Content - w1 - w4 - gap * 3) / 2, w3 = Content - w1 - w2 - w4 - gap * 3;
            PowerCard(s, today, w1, topH);
            Component(X + w1 + gap, w2, topH, true, s, today);
            Component(X + w1 + w2 + gap * 2, w3, topH, false, s, today);
            EfficiencyCard(X + w1 + w2 + w3 + gap * 3, w4, topH, s);
            int extra = H - BaseHeight;
            int chartY = BodyY + topH + gap;
            int chartHeight = 304 + extra * 2 / 3;
            TrendPanel(chartY, chartHeight);
            UsagePanel(chartY + chartHeight + gap);
        }

        void PowerCard(Sample s, Total today, int w, int h)
        {
            bool full = s.Complete && s.PluggedIn;
            double input = s.WallWatts(O);
            bool battery = s.Line == System.Windows.Forms.PowerLineStatus.Offline;
            int x = X, y = BodyY;
            var pale = C(0xC2E4E0); var mint = C(0x67F4D1);
            using (var shape = Rounded(x, y, w, h, 16))
            using (var brush = new LinearGradientBrush(new Rectangle(x, y, w, h), C(0x103443), C(0x076856), 15f))
                g.FillPath(brush, shape);
            IconAt("plug", x + 18, y + 16, 19, mint);
            T(L.T(O.Wall ? "墙插功耗估算" : "整机功耗估算"), x + 43, y + 12, w - 144, 15, Color.White, true, 0, 27);
            double value = O.Wall ? input : s.Watts;
            string reading = O.Wall && !s.PluggedIn ? (battery ? "0.0" : "—") : s.Complete ? value.ToString("0.0") : "—";
            Figure(reading, "W", x + 18, y + 41, w - 122, value >= 1000 ? 33 : 38, Color.White, pale);
            string detail = !s.PluggedIn ? L.T(battery ? "电池供电 · 暂停计费" : "供电未知 · 暂停计费")
                : full ? L.F("今日峰值   {0}", Power(O.Wall ? today.AcPeak : today.Peak)) :
                s.Cpu <= 0 ? L.T(s.CpuSource == L.T("等待采样") || s.CpuSource == "等待采样" ? "等待硬件读数" : "缺少 CPU 功耗") :
                L.T(s.MultiDiscrete ? "多独显 · 仅采集一块" : "缺少显卡功耗");
            T(detail, x + 18, y + 106, w - 126, 12, pale);
            int cx = x + w - 58, cy = y + 68;
            double ratio = battery && s.BatteryPercent >= 0 ? s.BatteryPercent / 100.0 : full ? s.Watts / O.Rated : 0;
            using (var arc = new Pen(Alpha(mint, 48), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(arc, cx - 38, cy - 38, 76, 76, 133, 274);
                double sweep = Math.Min(1, ratio) * 274;
                if (sweep > 0)
                {
                    arc.Color = mint;
                    g.DrawArc(arc, cx - 38, cy - 38, 76, 76, 133, (float)sweep);
                    double a = (133 + sweep) * Math.PI / 180;
                    Dot(cx + (float)Math.Cos(a) * 38, cy + (float)Math.Sin(a) * 38, 2.8f, Color.White);
                }
            }
            T(battery && s.BatteryPercent >= 0 ? $"{s.BatteryPercent}%" : full ? $"{ratio * 100:0.0}%" : "—", cx - 40, cy - 18, 80, 17, Color.White, true, 1, 24, true);
            T(L.T(battery ? "剩余电量" : O.IsLaptop ? "适配器负载" : "电源负载"), cx - 38, cy + 4, 76, 11, pale, false, 1);
            T($"{O.Rated:0} W {O.ShortLevel}", cx - 54, y + 108, 108, 12, pale, false, 1);
            Hit(x + w - 114, y + 8, 108, h - 16, OpenSupply, L.T("点击切换设备类型与电源规格"));
        }

        void Component(int x, int w, int h, bool cpu, Sample s, Total t)
        {
            int y = BodyY;
            var color = cpu ? blue : orange;
            bool igpuCard = !cpu && s.IntegratedOnly;
            double watts = cpu ? s.Cpu : s.Gpu, temp = cpu ? s.CpuTemp : s.GpuTemp, energy = cpu ? t.Cpu : t.Gpu;
            string model = cpu ? CpuModel : s.GpuName.Replace("NVIDIA GeForce ", "GeForce ");
            string source = cpu ? (s.Hybrid || s.IntegratedOnly ? L.F("{0} · 核显不另计", s.CpuSource) : s.CpuSource)
                : igpuCard ? L.T("集成显卡 · 不单独分摊功耗") : s.GpuSource;
            Card(x, y, w, h);
            Box(x + 15, y + 14, 34, 34, Alpha(color, 30), 10);
            IconAt(cpu ? "cpu" : "gpu", x + 21, y + 20, 22, color);
            T(cpu ? (s.IntegratedOnly || s.Hybrid ? L.T("CPU · 核显") : "CPU") : (igpuCard ? L.T("核显 (iGPU)") : s.Hybrid ? L.T("独立显卡") : "GPU"), x + 58, y + 9, w - 72, 15, ink, true, 0, 23, true);
            T(model, x + 58, y + 29, w - 70, 12, muted, false, 0, 21, true);
            Hit(x + 13, y + 9, w - 26, 44, null, model + "  ·  " + source);
            if (igpuCard)
            {
                T(L.T("不单独计量"), x + 15, y + 58, w - 30, 21, teal, true, 0, 34);
                Line(x + 16, y + 104, x + w - 16, y + 104, line);
                T(L.T("以 CPU 封装读数为准"), x + 15, y + 111, w - 30, 12, muted);
                return;
            }
            if (!cpu && s.GpuSleeping) T(L.T("休眠中"), x + 15, y + 58, w - 30, 20, muted, true);
            else Figure(watts > 0 ? watts.ToString("0.0") : "—", "W", x + 15, y + 54, 120, watts >= 100 ? 27 : 30, ink, muted);
            Spark(x + 126, y + 61, w - 141, 31, color, cpu);
            Line(x + 16, y + 104, x + w - 16, y + 104, line);
            T(L.F("今日 {0}", (cpu ? t.CpuSec : t.GpuSec) > 0 ? Energy(energy) : "—"), x + 15, y + 111, w - 88, 12, muted);
            string status = temp > 0 ? Temp(temp) : cpu && watts > 0 ? L.F("负载 {0}%", (s.Load * 100).ToString("0")) : "—";
            T(status, x + w - 82, y + 111, 67, 12, muted, false, 2);
        }

        void EfficiencyCard(int x, int w, int h, Sample s)
        {
            int y = BodyY;
            Card(x, y, w, h);
            if (!s.PluggedIn || s.Charging || s.BatteryRate != 0)
            {
                string state = !s.PluggedIn ? L.T(s.Line == System.Windows.Forms.PowerLineStatus.Offline ? "电池供电" : "供电未知")
                    : L.T(s.BatteryRate < 0 ? "辅助放电" : "充电中");
                T(state, x + 15, y + 11, w - 104, 15, ink, true, 0, 28);
                if (s.BatteryPercent >= 0) T($"{s.BatteryPercent}%", x + w - 90, y + 11, 75, 15, teal, true, 2, 28);
                T(s.BatteryRate == 0 ? L.T("暂无充放电功率") : L.F(s.BatteryRate > 0 ? "充电 {0}" : "放电 {0}", Power(Math.Abs(s.BatteryRate))), x + 15, y + 50, w - 30, 18, ink, true);
                Line(x + 15, y + 96, x + w - 15, y + 96, line);
                T(L.T(s.PluggedIn ? "墙插估算不含电池充电" : "整机用电继续按硬件读数统计"), x + 15, y + 106, w - 30, 12, muted);
                Hit(x, y, w, h, OpenSupply, L.T("电池读数来自 Windows，点击查看适配器规格"));
                return;
            }
            T(L.T(O.IsLaptop ? "适配器效率" : "电源效率"), x + 15, y + 11, 90, 15, ink, true, 0, 28);
            Button($"{O.Rated:0}W {O.ShortLevel}", x + 102, y + 11, w - 116, OpenSupply, h: 28, icon: "down");
            bool full = s.Complete;
            double input = O.Input(s.Watts);
            if (full && input > 0)
            {
                Figure($"{s.Watts / input * 100:0.0}", "%", x + 15, y + 40, 114, 24, teal, muted);
                T(L.F("损耗 {0} W", (input - s.Watts).ToString("0.0")), x + 118, y + 48, w - 132, 12, muted, false, 2);
            }
            else
            {
                T($"{O.SupplyTag} · {O.Volts} V", x + 15, y + 46, w - 30, 12, muted);
            }
            EfficiencyMini(s, new Rectangle(x + 15, y + 85, w - 30, 47));
        }

        void Spark(int x, int y, int w, int h, Color color, bool cpu)
        {
            if (w < 16) return;
            double Get(Sample s) => cpu ? s.Cpu : s.Gpu;
            int last = wave.Count - 1, first = last;
            if (last < 1 || Get(wave[last]) <= 0) return;
            double min = Get(wave[last]), max = min;
            while (first > 0 && last - first < 23 && (wave[first].At - wave[first - 1].At).TotalSeconds <= History.MaxInterval && Get(wave[first - 1]) > 0)
            {
                first--; min = Math.Min(min, Get(wave[first])); max = Math.Max(max, Get(wave[first]));
            }
            if (first == last) return;
            var pts = new List<PointF>();
            double span = Math.Max(max - min, 5);
            for (int i = first; i <= last; i++)
                pts.Add(new PointF(x + w * (i - first) / (float)(last - first), (float)(y + h * .46 - (Get(wave[i]) - (min + max) / 2) * h * .74 / span)));
            Stroke(pts, color, y, y + h, 1.7f, 44, false);
        }

        void TrendPanel(int y, int h)
        {
            Card(X, y, Content, h);
            T(L.T("功耗趋势"), X + 18, y + 13, 148, 17, ink, true);
            var area = new Rectangle(X + 62, y + 58, Content - 86, h - 92);
            Wave(area, out double meanW, out double peakW);
            if (peakW > 0)
                T(L.F("窗口均值 {0} W   ·   峰值 {1} W", meanW.ToString("0.0"), peakW.ToString("0.0")), X + 160, y + 14, 280, 13, muted);
            string[] names = { L.T(O.Wall ? "墙插" : "整机"), "CPU", "GPU" };
            Color[] colors = { accent, blue, orange };
            for (int i = 0; i < 3; i++)
            {
                int id = i, x = RightEdge - 530 + 80 * i;
                bool hover = Over(x, y + 10, 78, 35);
                if (hover) Box(x, y + 10, 78, 35, soft, 7);
                Line(x + 7, y + 28, x + 23, y + 28, series[i] ? colors[i] : muted, 2.1f);
                Dot(x + 15, y + 28, 3.2f, series[i] ? colors[i] : muted);
                T(names[i], x + 28, y + 15, 50, 13, series[i] ? ink : muted);
                if (!series[i]) Line(x + 28, y + 28, x + 66, y + 28, muted);
                Hit(x, y + 10, 78, 35, () => { if (!series[id] || series.Count(on => on) > 1) series[id] = !series[id]; });
            }
            Segments(RightEdge - 280, y + 11, 262, 34, new[] { L.T("1 分钟"), L.T("5 分钟"), L.T("15 分钟"), L.T("1 小时") }, timeIndex, i => timeIndex = i);
        }

        void UsagePanel(int y)
        {
            int height = BottomEdge - y, w = (int)(Content * .595), x = X + w + 16, side = Content - w - 16;
            Card(X, y, w, height); Card(x, y, side, height);
            var data = period == 0 ? hours : days;
            var total = Total.Sum(data);
            int n = data.Count(v => v.Has);
            T(L.T("用电统计"), X + 18, y + 14, 140, 16, ink, true);
            Segments(X + w - 220, y + 11, 202, 33, new[] { L.T("今日"), L.T("近 7 天"), L.T("本周") }, period, i => { period = i; Reload(); });
            T(n > 0 ? Energy(Wh(total)) : "—", X + 17, y + 44, 212, 23, ink, true, 0, 35, true);
            Key(L.T("运行"), X + w - 164, y + 50, accent, 80); Key(L.T("休眠"), X + w - 86, y + 50, purple, 80);
            Bars(data, new Rectangle(X + 21, y + 91, w - 42, height - 127), period == 0 ? DateTime.Today : WeekStart, period == 0);
            T(L.T(new[] { "今日明细", "近 7 天明细", "本周明细" }[period]), x + 17, y + 14, 165, 16, ink, true);
            T(L.T(total.Partial ? "部分电费  " : "电费  ") + (n > 0 ? Cost(total.Ac) : "—"), x + side - 178, y + 14, 162, 14, teal, true, 2);
            int row = (height - 60) / 5;
            void Row(int i, string label, string value, Color c = default)
            {
                int yy = y + 48 + i * row;
                if (!c.IsEmpty) Dot(x + 24, yy + row / 2, 4, c);
                T(label, x + (c.IsEmpty ? 18 : 34), yy, 110, 13, muted, false, 0, row);
                T(value, x + 112, yy, side - 129, 14, ink, false, 2, row);
            }
            Line(x + 19, y + 47, x + side - 19, y + 47, line);
            Row(0, "CPU", total.CpuSec > 0 ? Energy(total.Cpu) : "—", blue);
            Row(1, "GPU", total.GpuSec > 0 ? Energy(total.Gpu) : S.IntegratedOnly ? L.T("核显不另计") : "—", orange);
            Row(2, L.T("运行均值"), total.Active > 0 ? Power(Avg(total)) + "   /   " + Duration(total.Active) : "—");
            Row(3, L.T("休眠均值"), total.Sleep > 0 ? Power(SleepAvg(total)) + "   /   " + Duration(total.Sleep) : "—");
            Row(4, L.T(period == 0 ? "休眠用电" : "日均用电"), n == 0 ? "—" : period == 0 ? Energy(SleepWh(total)) : Energy(Wh(total) / n));
        }
    }
}
