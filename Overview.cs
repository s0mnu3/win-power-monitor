using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace WattTray
{
    sealed partial class Dashboard
    {
        bool showCurve;
        int timeIndex = 2;
        readonly bool[] series = { true, true, true };
        static readonly int[] Windows = { 60, 300, 900 };
        static string CpuModel => Host.Cpu.Replace("AMD Ryzen ", "Ryzen ").Replace("Intel(R) ", "").Replace("(TM)", "").Split(new[] { " 8-Core", " 12-Core", " 16-Core", " 6-Core" }, StringSplitOptions.None)[0];

        void Overview()
        {
            var s = S; var today = Total.Sum(hours);
            T(DateTime.Today.ToString("yyyy 年 M 月 d 日"), X + 122, 29, 208, 14, muted);
            Basis(RightEdge - 178);
            int first = Content * 40 / 100, second = (Content - first - 32) / 2;
            PowerCard(s, today, first);
            Component(X + first + 16, second, true, s, today);
            Component(X + first + second + 32, Content - first - second - 32, false, s, today);
            int height = H - BaseHeight;
            int chartHeight = 237 + height * 3 / 5;
            TrendPanel(s, BodyY + 178, chartHeight);
            UsagePanel(BodyY + 194 + chartHeight);
        }

        void PowerCard(Sample s, Total today, int w)
        {
            bool full = s.Cpu > 0 && s.Gpu > 0;
            double input = O.Input(s.Watts);
            int x = X, y = BodyY;
            var pale = C(0xC2E4E0); var mint = C(0x67F4D1);
            using (var shape = Rounded(x, y, w, 162, 16))
            using (var brush = new LinearGradientBrush(new Rectangle(x, y, w, 162), C(0x103443), C(0x076856), 15f))
                g.FillPath(brush, shape);
            IconAt("plug", x + 20, y + 19, 20, mint);
            T(O.Wall ? "墙插功耗估算" : "整机功耗估算", x + 46, y + 15, w - 184, 15, Color.White, true, 0, 28);
            double value = O.Wall ? input : s.Watts;
            Figure(s.Cpu + s.Gpu > 0 ? value.ToString("0.0") : "—", "W", x + 20, y + 45, w - 164, value >= 1000 ? 37 : 43, Color.White, pale);
            T(full ? $"今日峰值   {Power(O.Wall ? today.AcPeak : today.Peak)}" : s.Cpu + s.Gpu > 0 ? "部分设备缺少读数" : "等待硬件读数", x + 19, y + 115, w - 160, 13, pale);
            int cx = x + w - 80, cy = y + 78;
            double ratio = full ? s.Watts / O.Rated : 0;
            using (var arc = new Pen(Alpha(mint, 48), 8) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(arc, cx - 47, cy - 47, 94, 94, 133, 274);
                double sweep = Math.Min(1, ratio) * 274;
                if (sweep > 0)
                {
                    arc.Color = mint;
                    g.DrawArc(arc, cx - 47, cy - 47, 94, 94, 133, (float)sweep);
                    double a = (133 + sweep) * Math.PI / 180;
                    Dot(cx + (float)Math.Cos(a) * 47, cy + (float)Math.Sin(a) * 47, 3, Color.White);
                }
            }
            for (int i = 0; i <= 32; i++)
            {
                double a = (133 + i * 274 / 32.0) * Math.PI / 180;
                float u = (float)Math.Cos(a), v = (float)Math.Sin(a);
                int r = i % 4 == 0 ? 59 : 56;
                Line(cx + u * 53, cy + v * 53, cx + u * r, cy + v * r, Alpha(pale, i % 4 == 0 ? 180 : 90));
            }
            T(full ? $"{ratio * 100:0.0}%" : "—", cx - 48, cy - 22, 96, 21, Color.White, true, 1, 30, true);
            T("电源负载", cx - 43, cy + 5, 86, 12, pale, false, 1);
            T($"{O.Rated:0} W {O.Level}", cx - 65, y + 120, 130, 13, pale, false, 1);
            Hit(x + w - 149, y + 6, 143, 150, () => showCurve = true, "查看电源效率曲线");
        }
        void Component(int x, int w, bool cpu, Sample s, Total t)
        {
            int y = BodyY;
            var color = cpu ? blue : orange;
            double watts = cpu ? s.Cpu : s.Gpu, temp = cpu ? s.CpuTemp : s.GpuTemp, energy = cpu ? t.Cpu : t.Gpu;
            string model = cpu ? CpuModel : s.GpuName.Replace("NVIDIA GeForce ", "GeForce ");
            string source = cpu ? s.CpuSource : s.Gpu > 0 ? "NVML" : "等待采样";
            Card(x, y, w, 162);
            Box(x + 18, y + 17, 37, 37, Alpha(color, 30), 11);
            IconAt(cpu ? "cpu" : "gpu", x + 25, y + 24, 23, color);
            T(cpu ? "CPU" : "GPU", x + 65, y + 11, w - 82, 16, ink, true, 0, 25, true);
            T(model, x + 65, y + 34, w - 79, 13, muted, false, 0, 23, true);
            Hit(x + 15, y + 10, w - 30, 48, null, model + "  ·  " + source);
            Figure(watts > 0 ? watts.ToString("0.0") : "—", "W", x + 17, y + 62, 145, 32, ink, muted);
            Spark(x + 148, y + 70, w - 165, 35, color, cpu);
            Line(x + 18, y + 117, x + w - 18, y + 117, line);
            T("今日 " + ((cpu ? t.CpuSec : t.GpuSec) > 0 ? Energy(energy) : "—"), x + 17, y + 125, w - 98, 13, muted);
            string status = temp > 0 ? Temp(temp) : cpu && watts > 0 ? $"负载 {s.Load * 100:0}%" : "—";
            T(status, x + w - 96, y + 125, 80, 13, muted, false, 2);
        }
        void Spark(int x, int y, int w, int h, Color color, bool cpu)
        {
            double Get(Sample s) => cpu ? s.Cpu : s.Gpu;
            int last = wave.Count - 1, first = last;
            if (last < 1 || Get(wave[last]) <= 0) return;
            double min = Get(wave[last]), max = min;
            while (first > 0 && last - first < 23 && (wave[first].At - wave[first - 1].At).TotalSeconds <= 15 && Get(wave[first - 1]) > 0)
            {
                first--; min = Math.Min(min, Get(wave[first])); max = Math.Max(max, Get(wave[first]));
            }
            if (first == last) return;
            var pts = new List<PointF>();
            double span = Math.Max(max - min, 5);
            for (int i = first; i <= last; i++)
                pts.Add(new PointF(x + w * (i - first) / (float)(last - first), (float)(y + h * .45 - (Get(wave[i]) - (min + max) / 2) * h * .74 / span)));
            Stroke(pts, color, y, y + h, 1.7f, 50, false);
        }

        void TrendPanel(Sample s, int y, int h)
        {
            Card(X, y, Content, h);
            void Tab(int dx, int w, string label, bool curve)
            {
                bool active = showCurve == curve;
                T(label, X + dx, y + 14, w, 16, active ? ink : Over(X + dx, y + 10, w, 38) ? teal : muted, active, 1);
                if (active) Box(X + dx + 10, y + 47, w - 20, 3, accent, 2);
                Hit(X + dx, y + 10, w, 40, () => showCurve = curve);
            }
            Tab(14, 81, "功耗趋势", false); Tab(103, 81, "电源效率", true);
            var area = new Rectangle(X + 66, y + 68, Content - 99, h - 108);
            if (showCurve)
            {
                double input = O.Input(s.Watts);
                Button($"{O.Rated:0} W {O.Level} · {O.Volts} V", X + 205, y + 11, 195, OpenSupply, h: 33, icon: "down");
                string caption = s.Cpu > 0 && s.Gpu > 0 ? $"效率  {s.Watts / input * 100:0.0}%     转换损耗  {input - s.Watts:0.0} W" : "等待完整功率读数";
                T(caption, RightEdge - 358, y + 14, 334, 14, teal, true, 2);
                EfficiencyCurve(s, area);
            }
            else
            {
                string[] names = { O.Wall ? "墙插" : "整机", "CPU", "GPU" };
                Color[] colors = { accent, blue, orange };
                for (int i = 0; i < 3; i++)
                {
                    int id = i, x = RightEdge - 458 + 74 * i;
                    bool hover = Over(x, y + 10, 68, 35);
                    if (hover) Box(x, y + 10, 68, 35, soft, 7);
                    Line(x + 7, y + 28, x + 23, y + 28, series[i] ? colors[i] : muted, 2.1f);
                    Dot(x + 15, y + 28, 3.2f, series[i] ? colors[i] : muted);
                    T(names[i], x + 28, y + 15, 40, 13, series[i] ? ink : muted);
                    if (!series[i]) Line(x + 28, y + 28, x + 59, y + 28, muted);
                    Hit(x, y + 10, 68, 35, () => { if (!series[id] || series.Count(on => on) > 1) series[id] = !series[id]; });
                }
                Segments(RightEdge - 225, y + 11, 206, 34, new[] { "1 分钟", "5 分钟", "15 分钟" }, timeIndex, i => timeIndex = i);
                Wave(area);
            }
        }
        void UsagePanel(int y)
        {
            int height = BottomEdge - y, w = (int)(Content * .595), x = X + w + 16, side = Content - w - 16;
            Card(X, y, w, height); Card(x, y, side, height);
            var data = period == 0 ? hours : days;
            var total = Total.Sum(data);
            int n = data.Count(v => v.Has);
            T("用电统计", X + 18, y + 14, 105, 16, ink, true);
            Segments(X + w - 220, y + 11, 202, 33, new[] { "今日", "近 7 天", "本周" }, period, i => { period = i; Reload(); });
            T(n > 0 ? Energy(Wh(total)) : "—", X + 17, y + 44, 212, 23, ink, true, 0, 35, true);
            Key("运行", X + w - 154, y + 50, accent); Key("休眠", X + w - 86, y + 50, purple);
            Bars(data, new Rectangle(X + 21, y + 91, w - 42, height - 127), period == 0 ? DateTime.Today : WeekStart, period == 0);
            T(new[] { "今日明细", "近 7 天明细", "本周明细" }[period], x + 17, y + 14, 150, 16, ink, true);
            T("电费  " + (n > 0 ? Cost(total.Ac) : "—"), x + side - 162, y + 14, 146, 14, teal, true, 2);
            int row = (height - 60) / 5;
            void Row(int i, string label, string value, Color c = default)
            {
                int yy = y + 48 + i * row;
                if (!c.IsEmpty) Dot(x + 24, yy + row / 2, 4, c);
                T(label, x + (c.IsEmpty ? 18 : 34), yy, 96, 13, muted, false, 0, row);
                T(value, x + 102, yy, side - 119, 14, ink, false, 2, row);
            }
            Line(x + 19, y + 47, x + side - 19, y + 47, line);
            Row(0, "CPU", total.CpuSec > 0 ? Energy(total.Cpu) : "—", blue);
            Row(1, "GPU", total.GpuSec > 0 ? Energy(total.Gpu) : "—", orange);
            Row(2, "运行均值", total.Active > 0 ? Power(Avg(total)) + "   /   " + Duration(total.Active) : "—");
            Row(3, "休眠均值", total.Sleep > 0 ? Power(SleepAvg(total)) + "   /   " + Duration(total.Sleep) : "—");
            Row(4, period == 0 ? "休眠用电" : "日均用电", n == 0 ? "—" : period == 0 ? Energy(SleepWh(total)) : Energy(Wh(total) / n));
        }
    }
}


