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

        // Fritsch-Carlson monotone cubic Hermite interpolation converted to cubic Beziers (zero overshoot).
        static void AddMonotoneSpline(GraphicsPath path, List<PointF> pts)
        {
            int n = pts.Count;
            if (n < 2) return;
            if (n == 2) { path.AddLine(pts[0], pts[1]); return; }
            var dx = new float[n - 1];
            var sec = new float[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                dx[i] = pts[i + 1].X - pts[i].X;
                sec[i] = dx[i] > 1e-4f ? (pts[i + 1].Y - pts[i].Y) / dx[i] : 0f;
            }
            var m = new float[n];
            m[0] = sec[0];
            m[n - 1] = sec[n - 2];
            for (int i = 1; i < n - 1; i++)
                m[i] = sec[i - 1] * sec[i] <= 0f ? 0f : (sec[i - 1] + sec[i]) * 0.5f;
            for (int i = 0; i < n - 1; i++)
            {
                if (Math.Abs(sec[i]) < 1e-6f) { m[i] = m[i + 1] = 0f; continue; }
                float a = m[i] / sec[i], b = m[i + 1] / sec[i], s = a * a + b * b;
                if (s > 9f)
                {
                    float tau = 3f / (float)Math.Sqrt(s);
                    m[i] = tau * a * sec[i];
                    m[i + 1] = tau * b * sec[i];
                }
            }
            var bez = new PointF[3 * (n - 1) + 1];
            bez[0] = pts[0];
            for (int i = 0; i < n - 1; i++)
            {
                float h = dx[i] / 3f;
                bez[3 * i + 1] = new PointF(pts[i].X + h, pts[i].Y + m[i] * h);
                bez[3 * i + 2] = new PointF(pts[i + 1].X - h, pts[i + 1].Y - m[i + 1] * h);
                bez[3 * i + 3] = pts[i + 1];
            }
            path.AddBeziers(bez);
        }

        void Stroke(List<PointF> points, Color c, int top, int bottom, float width, int opacity, bool endDot, bool smooth = true)
        {
            if (points.Count == 0) return;
            var first = points[0]; var last = points[points.Count - 1];
            if (points.Count > 1)
            {
                using (var path = new GraphicsPath())
                using (var stroke = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    bool monotoneX = smooth && points.Count >= 3;
                    for (int i = 1; monotoneX && i < points.Count; i++)
                        if (points[i].X <= points[i - 1].X + 0.25f) monotoneX = false;
                    if (monotoneX) AddMonotoneSpline(path, points);
                    else path.AddLines(points.ToArray());
                    g.DrawPath(stroke, path);
                    if (opacity > 0 && bottom > top)
                    {
                        path.AddLine(last.X, bottom, first.X, bottom);
                        path.CloseFigure();
                        using (var fill = new LinearGradientBrush(new Point(0, top), new Point(0, bottom), Alpha(c, opacity), Alpha(c, 2)))
                            g.FillPath(fill, path);
                    }
                }
            }
            if (endDot || points.Count == 1)
            {
                Dot(last.X, last.Y, 4.6f, panel); Dot(last.X, last.Y, 3.2f, c);
            }
        }
        void Grid(Rectangle r, Func<int, string> label)
        {
            for (int i = 0; i <= 4; i++)
            {
                int yy = r.Bottom - r.Height * i / 4;
                T(label(i), r.X - 60, yy - 13, 50, 12, muted, false, 2, 26, true);
                Line(r.X, yy, r.Right, yy, line, 1, i != 0);
            }
        }
        static Sample[] CompactWave(Sample[] raw, int maxPoints)
        {
            if (raw.Length <= maxPoints) return raw;
            var list = new List<Sample>(maxPoints + 2);
            int step = (int)Math.Ceiling(raw.Length / (double)maxPoints);
            int idx = 0;
            while (idx < raw.Length)
            {
                int end = Math.Min(raw.Length, idx + step);
                int j = idx + 1;
                while (j < end && (raw[j].At - raw[j - 1].At).TotalSeconds <= History.MaxInterval &&
                    Math.Sign(raw[j].Input) == Math.Sign(raw[idx].Input)) j++;
                if (j - idx == 1) list.Add(raw[idx]);
                else
                {
                    int n = j - idx;
                    double cpu = 0, gpu = 0, other = 0, input = 0;
                    for (int k = idx; k < j; k++) { cpu += raw[k].Cpu; gpu += raw[k].Gpu; other += raw[k].Other; input += raw[k].Input; }
                    var anchor = raw[j - 1];
                    list.Add(new Sample { At = anchor.At, Cpu = cpu / n, Gpu = gpu / n, Other = other / n, Input = input / n });
                }
                idx = j;
            }
            return list.ToArray();
        }
        static List<PointF> FilterPoints(List<PointF> pts)
        {
            if (pts.Count <= 36) return pts;
            var res = new List<PointF>(pts.Count) { pts[0] };
            for (int i = 1; i < pts.Count - 1; i++)
                res.Add(new PointF(pts[i].X, pts[i - 1].Y * 0.22f + pts[i].Y * 0.56f + pts[i + 1].Y * 0.22f));
            res.Add(pts[pts.Count - 1]);
            return res;
        }
        internal static double SampleWeight(double delta) => delta > 0 && delta <= History.MaxInterval ? delta : 0;
        void Wave(Rectangle r, out double meanWatts, out double peakWatts)
        {
            meanWatts = peakWatts = 0;
            int limit = Windows[timeIndex];
            var now = DateTimeOffset.Now;
            var latest = wave.Count > 0 ? wave[wave.Count - 1].At : now;
            var end = (now - latest).TotalSeconds >= 0 && (now - latest).TotalSeconds <= History.MaxInterval ? latest : now;
            var raw = wave.Where(s => (end - s.At).TotalSeconds <= limit && s.At <= end).ToArray();
            double Value(Sample s, int i) => i == 0 ? Watts(s) : i == 1 ? s.Cpu : s.Gpu;
            bool Valid(double watts, int i) => watts > 0 || (i == 0 && O.Wall && watts == 0);
            double sum = 0, duration = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                double w = Watts(raw[i]);
                if (!Valid(w, 0)) continue;
                double secondsHere = i == 0 ? 0 : SampleWeight((raw[i].At - raw[i - 1].At).TotalSeconds);
                sum += w * secondsHere;
                duration += secondsHere;
                peakWatts = Math.Max(peakWatts, w);
            }
            meanWatts = duration > 0 ? sum / duration : peakWatts;
            var data = CompactWave(raw, Math.Max(180, r.Width / 4));
            double high = 0;
            for (int i = 0; i < 3; i++) if (series[i]) foreach (var s in data) high = Math.Max(high, Value(s, i));
            double step = high <= 40 ? 2.5 : high <= 100 ? 5 : high <= 280 ? 10 : 25;
            double max = Math.Max(4 * step, Math.Ceiling(high * 1.08 / (4 * step)) * 4 * step);
            Grid(r, i => (max * i / 4).ToString("0.#") + " W");
            if (data.Length == 0) { Empty(L.T("等待功耗读数…"), r.X, r.Y + r.Height / 2 - 13, r.Width); return; }
            // Expand the time range as samples arrive. Never interpolate across gaps.
            double seconds = Math.Min(limit, Math.Max(20, Math.Ceiling((end - data[0].At).TotalSeconds / 10) * 10));
            float AtX(Sample s) => r.Right - (float)((end - s.At).TotalSeconds * r.Width / seconds);
            float AtY(double watts) => r.Bottom - (float)(r.Height * Math.Min(max, Math.Max(0, watts)) / max);
            int ticks = 6;
            for (int i = 0; i <= ticks; i++)
            {
                var label = end.AddSeconds(-seconds * (ticks - i) / ticks);
                string fmt = seconds >= 1800 ? "HH:mm" : "HH:mm:ss";
                T(label.LocalDateTime.ToString(fmt), r.X + i * r.Width / ticks - 36, r.Bottom + 6, 72, 12, muted, false, 1, 24, true);
            }
            Color[] colors = { accent, blue, orange };
            for (int i = 0; i < 3; i++)
            {
                if (!series[i]) continue;
                var points = new List<PointF>();
                Sample prev = null;
                double gapLimit = raw.Length > data.Length ? Math.Max(History.MaxInterval, seconds / data.Length * 3.2) : History.MaxInterval;
                foreach (var s in data)
                {
                    double value = Value(s, i);
                    if (!Valid(value, i) || (prev != null && (s.At - prev.At).TotalSeconds > gapLimit))
                    {
                        Stroke(FilterPoints(points), colors[i], r.Y, r.Bottom, i == 0 ? 2.4f : 2f, i == 0 ? 48 : 0, false);
                        points.Clear();
                    }
                    if (Valid(value, i)) points.Add(new PointF(AtX(s), AtY(value)));
                    prev = s;
                }
                Stroke(FilterPoints(points), colors[i], r.Y, r.Bottom, i == 0 ? 2.5f : 2f, i == 0 ? 48 : 0, true);
            }
            Sample hover = null;
            double radius = Math.Max(4, r.Width * 3 / seconds);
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
                if (!series[i] || !Valid(Value(hover, i), i)) continue;
                float py = AtY(Value(hover, i));
                Dot(px, py, 5.5f, panel); Dot(px, py, 3.8f, colors[i]);
            }
            int tx = px + 190 > r.Right ? px - 182 : px + 14;
            int ty = Math.Max(r.Y, Math.Min(mouse.Y - 58, r.Bottom - 116));
            Box(tx, ty, 168, 116, O.Dark ? C(0x283745) : C(0x172E3D), 10);
            T(hover.At.LocalDateTime.ToString("HH:mm:ss"), tx + 12, ty + 6, 142, 13, Alpha(Color.White, 210), true, 0, 22, true);
            string[] names = { L.T(O.Wall ? "墙插" : "整机"), "CPU", "GPU" };
            for (int i = 0; i < 3; i++)
            {
                int y = ty + 29 + i * 26;
                Dot(tx + 17, y + 13, 4, i == 0 ? C(0x4BE6BD) : i == 1 ? C(0x85ACFF) : orange);
                T(names[i], tx + 27, y, 48, 13, Color.White);
                T(i == 0 && O.Wall && hover.Input == 0 ? "0.0 W" : Power(Value(hover, i)), tx + 68, y, 88, 14, Color.White, true, 2, 26, true);
            }
        }

        void EfficiencyMini(Sample sample, Rectangle r)
        {
            double rated = O.Rated;
            const double minEff = 0.68, spanEff = 0.29;
            float Y(double dc)
            {
                double eff = Math.Max(minEff, Math.Min(minEff + spanEff, dc / O.Input(dc)));
                return r.Bottom - (float)((eff - minEff) * r.Height / spanEff);
            }
            Line(r.X, r.Bottom, r.Right, r.Bottom, line);
            int y90 = r.Bottom - (int)((0.90 - minEff) * r.Height / spanEff);
            Line(r.X, y90, r.Right, y90, Alpha(line, 150), 1, true);
            var pts = new List<PointF>(65);
            for (int i = 0; i <= 64; i++)
            {
                double watts = Math.Max(.01, i * rated / 64);
                pts.Add(new PointF(r.X + i * r.Width / 64f, Y(watts)));
            }
            Stroke(pts, accent, r.Y, r.Bottom, 2f, 44, false);
            if (sample.Complete)
            {
                float ratio = (float)Math.Min(1, Math.Max(0, sample.Watts / rated));
                int cx = r.X + (int)Math.Round(ratio * r.Width);
                int cy = (int)Math.Round(Y(sample.Watts));
                Line(cx, cy, cx, r.Bottom, orange, 1, true);
                Dot(cx, cy, 5.2f, panel); Dot(cx, cy, 3.6f, orange);
            }
            for (int i = 1; i <= 50; i++)
            {
                int pct = i * 2;
                double dc = pct * rated / 100, ac = O.Input(dc);
                int left = r.X + (i - 1) * r.Width / 50;
                int right = r.X + i * r.Width / 50;
                Hit(left, r.Y - 4, Math.Max(1, right - left), r.Height + 10, OpenSupply,
                    L.F("负载 {0}%   ·   输出 {1} W   ·   效率 {2}%   ·   墙插 {3} W", pct, dc.ToString("0"), (dc / ac * 100).ToString("0.0"), ac.ToString("0.0")));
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
                else tip += "    " + L.T(date > DateTime.Now ? "未来时段" : "无记录");
                Hit(left, r.Y, right - left, r.Height + 25, !hourly && date <= DateTime.Today ? new Action(() => { day = date; Navigate(1); }) : null, tip);
            }
            if (!hourly && count > 0)
            {
                float height = r.Bottom - (float)(data.Sum(Value) * r.Height / count / max);
                Line(r.X, height, r.Right, height, purple, 1, true);
            }
            if (count == 0) Empty(L.T("该时段暂无记录"), r.X, r.Y + r.Height / 2 - 13, r.Width);
        }
    }
}
