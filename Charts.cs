using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Drawing.Drawing2D;

namespace WattTray
{
    sealed partial class Dashboard
    {
        double Wh(Total v) => O.Wall ? v.Ac : v.All;
        double SleepWh(Total v) => O.Wall ? v.AcSleep : v.SleepWh;
        double ActiveWh(Total v) => O.Wall ? v.AcRun : v.Running;
        double Avg(Total v) => v.Active > 0 ? ActiveWh(v) * 3600 / v.Active : 0;
        double SleepAvg(Total v) => v.Sleep > 0 ? SleepWh(v) * 3600 / v.Sleep : 0;
        double Watts(Sample v) => v == null ? 0 : O.Wall ? v.Input : v.Watts;

        void Stroke(List<PointF> points, Color c, int top, int bottom, float width, int opacity, bool endDot)
        {
            if (points.Count == 0) return;
            var first = points[0]; var last = points[points.Count - 1];
            if (points.Count > 1)
            {
                using (var path = new GraphicsPath())
                using (var stroke = new Pen(c, width) { LineJoin = LineJoin.Round })
                {
                    path.AddLines(points.ToArray());
                    g.DrawPath(stroke, path);
                    if (opacity > 0)
                    {
                        path.AddLine(last.X, bottom, first.X, bottom);
                        path.CloseFigure();
                        using (var fill = new LinearGradientBrush(new Point(0, top), new Point(0, bottom), Alpha(c, opacity), Alpha(c, 1))) g.FillPath(fill, path);
                    }
                }
            }
            if (endDot || points.Count == 1)
            {
                Dot(last.X, last.Y, 4.5f, panel); Dot(last.X, last.Y, 3.1f, c);
            }
        }
        void Grid(Rectangle r, Func<int, string> label)
        {
            for (int i = 0; i <= 4; i++)
            {
                int yy = r.Bottom - r.Height * i / 4;
                T(label(i), r.X - 60, yy - 13, 49, 12, muted, false, 2, 26, true);
                Line(r.X, yy, r.Right, yy, line, 1, i != 0);
            }
        }
        void Wave(Rectangle r)
        {
            int limit = Windows[timeIndex];
            var end = DateTimeOffset.Now;
            var data = wave.Where(s => (end - s.At).TotalSeconds <= limit && s.At <= end).ToArray();
            double Value(Sample s, int i) => i == 0 ? Watts(s) : i == 1 ? s.Cpu : s.Gpu;
            double high = 0;
            for (int i = 0; i < 3; i++) if (series[i]) foreach (var s in data) high = Math.Max(high, Value(s, i));
            double step = high <= 40 ? 2.5 : high <= 100 ? 5 : high <= 280 ? 10 : 25;
            double max = Math.Max(4 * step, Math.Ceiling(high * 1.08 / (4 * step)) * 4 * step);
            Grid(r, i => (max * i / 4).ToString("0.#") + " W");
            if (data.Length == 0) { Empty("等待功耗读数…", r.X, r.Y + r.Height / 2 - 13, r.Width); return; }
            // Expand the time range as samples arrive. Never interpolate across gaps.
            double seconds = Math.Min(limit, Math.Max(20, Math.Ceiling((end - data[0].At).TotalSeconds / 10) * 10));
            float AtX(Sample s) => r.Right - (float)((end - s.At).TotalSeconds * r.Width / seconds);
            float AtY(double watts) => r.Bottom - (float)(r.Height * watts / max);
            for (int i = 0; i <= 5; i++)
            {
                var label = end.AddSeconds(-seconds * (5 - i) / 5);
                T(label.LocalDateTime.ToString("HH:mm:ss"), r.X + i * r.Width / 5 - 34, r.Bottom + 6, 68, 12, muted, false, 1, 24, true);
            }
            Color[] colors = { accent, blue, orange };
            for (int i = 0; i < 3; i++)
            {
                if (!series[i]) continue;
                var points = new List<PointF>();
                Sample prev = null;
                foreach (var s in data)
                {
                    double value = Value(s, i);
                    if (value <= 0 || (prev != null && (s.At - prev.At).TotalSeconds > 15))
                    {
                        Stroke(points, colors[i], r.Y, r.Bottom, 2, i == 0 ? 52 : 0, false); points.Clear();
                    }
                    if (value > 0) points.Add(new PointF(AtX(s), AtY(value)));
                    prev = s;
                }
                Stroke(points, colors[i], r.Y, r.Bottom, i == 0 ? 2.4f : 2, i == 0 ? 52 : 0, true);
            }
            Sample hover = null;
            double radius = Math.Max(3, r.Width * 3 / seconds);
            for (int i = 0; i < data.Length; i++)
            {
                var v = data[i];
                float x = AtX(v);
                int left = (int)Math.Max(x - radius, i == 0 ? r.X : (x + AtX(data[i - 1])) / 2);
                int right = (int)Math.Min(x + radius, i + 1 == data.Length ? r.Right + 1 : (x + AtX(data[i + 1])) / 2);
                Hit(left, r.Y, Math.Max(1, right - left), r.Height);
                if (Over(left, r.Y, right - left, r.Height)) hover = v;
            }
            if (hover == null) return;
            int px = (int)AtX(hover);
            Line(px, r.Y, px, r.Bottom, muted, 1, true);
            for (int i = 0; i < 3; i++)
            {
                if (!series[i] || Value(hover, i) <= 0) continue;
                float py = AtY(Value(hover, i));
                Dot(px, py, 5, panel); Dot(px, py, 3.5f, colors[i]);
            }
            int tx = px + 186 > r.Right ? px - 179 : px + 13;
            Box(tx, r.Y - 4, 166, 116, O.Dark ? C(0x304150) : C(0x172E3D), 10);
            T(hover.At.LocalDateTime.ToString("HH:mm:ss"), tx + 12, r.Y + 3, 140, 14, Color.White, true, 0, 24, true);
            string[] names = { O.Wall ? "墙插" : "整机", "CPU", "GPU" };
            for (int i = 0; i < 3; i++)
            {
                int y = r.Y + 27 + i * 26;
                Dot(tx + 17, y + 13, 4, i == 0 ? C(0x4BE6BD) : i == 1 ? C(0x85ACFF) : orange);
                T(names[i], tx + 27, y, 48, 13, Color.White);
                T(Power(Value(hover, i)), tx + 67, y, 86, 14, Color.White, true, 2, 26, true);
            }
        }

        void EfficiencyCurve(Sample sample, Rectangle r)
        {
            double rated = O.Rated;
            float Y(double dc) => r.Bottom - (float)((dc / O.Input(dc) - .55) * r.Height / .44);
            Grid(r, i => (55 + i * 11) + "%");
            var pts = new List<PointF>();
            for (int i = 0; i <= 250; i++)
            {
                double watts = Math.Max(.01, i * rated / 250);
                float x = r.X + i * r.Width / 250f;
                pts.Add(new PointF(x, Y(watts)));
                if (i % 25 == 0) T((i * 100 / 250) + "%", (int)x - 26, r.Bottom + 4, 52, 12, muted, false, 1);
            }
            Stroke(pts, accent, r.Y, r.Bottom, 2.5f, 54, false);
            if (sample.Cpu > 0 && sample.Gpu > 0)
            {
                int x = r.X + (int)(Math.Min(1, sample.Watts / rated) * r.Width);
                int y = (int)Y(sample.Watts);
                Line(x, y, x, r.Bottom, orange, 1.5f, true); Dot(x, y, 7, panel); Dot(x, y, 5, orange);
                int block = Math.Max(r.X, Math.Min(x - 42, r.Right - 86));
                T("当前负载", block, r.Bottom - 32, 86, 13, ink, true, 1);
            }
            for (int i = 1; i <= 100; i++)
            {
                double dc = i * rated / 100, ac = O.Input(dc);
                int left = r.X + (i - 1) * r.Width / 100;
                Hit(left, r.Y, r.X + i * r.Width / 100 - left, r.Height, null, $"负载 {i}%    输出 {dc:0} W    效率 {dc / ac * 100:0.0}%    墙插 {ac:0.0} W");
            }
        }

        void Bars(Total[] data, Rectangle r, DateTime start, bool hourly, bool app = false)
        {
            double Value(Total t) => app ? t.All : Wh(t);
            double max = Math.Max(.00001, data.Max(Value));
            int count = data.Count(t => t.Has);
            Line(r.X, r.Bottom, r.Right, r.Bottom, line);
            for (int i = 0; i < data.Length; i++)
            {
                var v = data[i];
                int left = r.X + i * r.Width / data.Length, right = r.X + (i + 1) * r.Width / data.Length, center = (left + right) / 2;
                int width = app ? Math.Max(1, right - left - 1) : Math.Min(42, (right - left) * 2 / 3);
                int bar = (int)Math.Round(Value(v) * r.Height / max);
                if (Value(v) > 0) bar = Math.Max(3, bar);
                int active = Math.Min(bar, (int)Math.Round((app ? v.Cpu : ActiveWh(v)) * r.Height / max));
                if (active == 0 && v.Running > 0 && !app) active = bar;
                if (Over(left, r.Y, right - left, r.Height + 25)) Box(left, r.Y, right - left, r.Height, soft, 4);
                if (!app && !v.Has) Box(center - width / 2, r.Bottom - 3, width, 3, line, 1);
                Box(center - width / 2, r.Bottom - active, width, active, app ? blue : accent, app ? 0 : 4);
                Box(center - width / 2, r.Bottom - bar, width, bar - active, app ? orange : purple, app ? 0 : 3);
                var date = hourly ? start.AddHours(i) : start.AddDays(i);
                string name = hourly ? date.ToString("HH") : date.ToString("M/d");
                if (app && i % 24 == 0) T(date.ToString("M/d"), left, r.Bottom + 3, r.Width / 7, 12, muted, false, 1);
                if (!app && (!hourly || i % 3 == 0)) T(name, center - 23, r.Bottom + 3, 46, 12, muted, false, 1);
                string tip = hourly ? date.ToString("M/d  HH:00") : name;
                if (v.Has) tip += "    " + Energy(Value(v)) + "    CPU " + v.Cpu.ToString("0.00") + "   GPU " + v.Gpu.ToString("0.00") + " Wh";
                else tip += date > DateTime.Now ? "    未来时段" : "    无记录";
                Hit(left, r.Y, right - left, r.Height + 25, !hourly && date <= DateTime.Today ? new Action(() => { day = date; Navigate(1); }) : null, tip);
            }
            if (!hourly && count > 0)
            {
                float height = r.Bottom - (float)(data.Sum(Value) * r.Height / count / max);
                Line(r.X, height, r.Right, height, purple, 1, true);
            }
            if (count == 0) Empty("该时段暂无记录", r.X, r.Y + r.Height / 2 - 13, r.Width);
        }
    }
}

