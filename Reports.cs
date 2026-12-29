using System;
using System.Drawing;
using System.Linq;

namespace WattTray
{
    sealed partial class Dashboard
    {
        void ExportMonth(DateTime start)
        {
            using (var dialog = new System.Windows.Forms.SaveFileDialog { Filter = L.T("CSV 文件|*.csv"), FileName = $"WattTray-{start:yyyy-MM}.csv" })
            {
                if (dialog.ShowDialog(this) != System.Windows.Forms.DialogResult.OK) return;
                try
                {
                    var rows = db.Range(start, DateTime.DaysInMonth(start.Year, start.Month), true);
                    using (var file = new System.IO.StreamWriter(dialog.FileName, false, new System.Text.UTF8Encoding(true)))
                    {
                        file.WriteLine(L.T("本地小时,CPU Wh,GPU Wh,其他估算 Wh,运行秒,休眠秒,休眠直流估算 Wh,整机估算 Wh,墙插估算 Wh,CPU 有效秒,GPU 有效秒,读数缺失"));
                        for (int i = 0; i < rows.Length; i++)
                        {
                            var v = rows[i];
                            if (!v.Has) continue;
                            string N(double n) => n.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
                            file.WriteLine(string.Join(",", start.AddHours(i).ToString("yyyy-MM-dd HH:00"),
                                v.CpuSec > 0 ? N(v.Cpu) : "", v.GpuSec > 0 ? N(v.Gpu) : "", N(v.Other), N(v.Active), N(v.Sleep), N(v.SleepWh),
                                N(v.All), N(v.Ac), N(v.CpuSec), N(v.GpuSec), v.Partial ? L.T("部分读数") : ""));
                        }
                    }
                }
                catch (Exception ex) { System.Windows.Forms.MessageBox.Show(this, ex.Message, L.T("导出失败")); }
            }
        }

        void Calendar()
        {
            var first = new DateTime(day.Year, day.Month, 1);
            var total = Total.Sum(month);
            int count = month.Count(t => t.Has);
            Button(L.T("导出当月 CSV"), RightEdge - 525, 22, 130, () => ExportMonth(first), icon: "export");
            Basis(RightEdge - 384);
            int w = (Content - 16) * 55 / 100, x = X + w + 16, side = Content - w - 16;
            Card(X, BodyY, w, BottomEdge - BodyY);
            Card(x, BodyY, side, BottomEdge - BodyY);
            T(L.FormatYearMonth(day), X + 17, 99, 205, 21, ink, true, 0, 34);
            Button("", X + w - 172, 99, 36, first > picker.MinDate ? new Action(() => picker.Value = first.AddDays(-1)) : null, h: 33, icon: "left");
            Button(L.T("今天"), X + w - 130, 99, 66, () => picker.Value = DateTime.Today, h: 33);
            Button("", X + w - 58, 99, 36, first.AddMonths(1) <= DateTime.Today ? new Action(() => picker.Value = first.AddMonths(1)) : null, h: 33, icon: "right");
            int quarter = (w - 40) / 4;
            Box(X + 17, 151, w - 34, 82, soft, 10);
            void Metric(int i, string name, string value, bool highlight = false)
            {
                int px = X + 20 + quarter * i;
                if (i > 0) Line(px, 169, px, 215, line);
                T(name, px + 3, 161, quarter - 6, 12, muted, false, 1);
                T(count > 0 ? value : "—", px + 3, 188, quarter - 6, 15, highlight ? teal : ink, true, 1);
            }
            Metric(0, L.T("月累计"), Energy(Wh(total)), true);
            Metric(1, L.T("日均用电"), Energy(Wh(total) / Math.Max(count, 1)));
            Metric(2, L.T(total.Partial ? "月电费（部分）" : "月度电费"), Cost(total.Ac), true);
            Metric(3, L.T("日均电费"), Cost(total.Ac / Math.Max(count, 1)));
            int cell = (w - 32) / 7, startX = X + (w - cell * 7) / 2;
            int row = (BottomEdge - 281 - 45) / 6;
            var weekdays = L.Weekdays;
            for (int i = 0; i < 7; i++) T(weekdays[i], startX + i * cell, 246, cell, 14, muted, false, 1);
            int offset = ((int)first.DayOfWeek + 6) % 7;
            double peak = Math.Max(.0001, month.Max(Wh));
            for (int i = 0; i < month.Length; i++)
            {
                var date = first.AddDays(i);
                int cx = startX + (i + offset) % 7 * cell, cy = 279 + (i + offset) / 7 * row;
                var v = month[i]; bool sel = date == day, future = date > DateTime.Today;
                bool hover = !future && Over(cx, cy, cell, row);
                if (sel || hover || v.Has)
                    Box(cx + 2, cy + 2, cell - 4, row - 4, sel ? teal : hover ? tint : soft, 8);
                Color label = sel ? O.Dark ? bg : Color.White : future ? Alpha(muted, 125) : ink;
                T((i + 1).ToString(), cx, cy + row / 2 - 24, cell, 15, label, sel || date == DateTime.Today, 1);
                T(future ? "" : v.Has ? Wh(v).ToString("0.#") : "—", cx, cy + row / 2 - 3, cell, 12, sel ? label : muted, false, 1);
                if (v.Has) Box(cx + 10, cy + row - 8, Math.Max(2, (int)((cell - 20) * Wh(v) / peak)), 3, sel ? label : accent, 1);
                string md = L.FormatMonthDay(date);
                if (!future) Hit(cx, cy, cell, row, () => picker.Value = date, v.Has ? L.F("{0}   ·   {1}   ·   当日电费 {2}", md, Energy(Wh(v)), Cost(v.Ac)) : L.F("{0}   ·   无记录", md));
            }
            T(L.F("共记录 {0} 天    ·    每日用电量以 Wh 计", count), X + 18, BottomEdge - 40, w - 36, 13, muted, false, 1);
            var t = Total.Sum(hours);
            T(L.F("{0}  ·  用电明细", L.FormatMonthDay(day)), x + 19, 100, side - 40, 17, ink, true);
            T(t.Has ? $"{Wh(t):0.00} Wh" : L.T("暂无记录"), x + 16, 140, side - 37, 30, teal, true, 0, 46, t.Has);
            T(t.Has ? L.F("{0} 度   ·   当日电费 {1}{2}", (Wh(t) / 1000).ToString("0.0000"), Cost(t.Ac), t.Partial ? L.T("（部分读数）") : "") : L.T("选择日历中有用电数据的日期"), x + 19, 191, side - 38, 14, muted);
            Line(x + 20, 236, x + side - 20, 236, line);
            void Item(int i, string label, string data, Color c)
            {
                int y = 253 + i * 40;
                Key(label, x + 21, y, c);
                T(data, x + 102, y, side - 122, 14, ink, true, 2);
            }
            Item(0, "CPU", t.CpuSec > 0 ? Energy(t.Cpu) : "—", blue);
            Item(1, "GPU", t.GpuSec > 0 ? Energy(t.Gpu) : S.IntegratedOnly ? L.T("核显不另计") : "—", orange);
            Item(2, L.T("运行"), t.Active > 0 ? Energy(ActiveWh(t)) + "   /   " + Power(Avg(t)) : "—", accent);
            Item(3, L.T("休眠"), t.Sleep > 0 ? Energy(SleepWh(t)) + "   /   " + Power(SleepAvg(t)) : "—", purple);
            T(t.Has ? L.F("运行 {0}    ·    休眠 {1}", Duration(t.Active), Duration(t.Sleep)) : "", x + 19, 416, side - 38, 13, muted);
            Line(x + 20, 462, x + side - 20, 462, line);
            T(L.T("分时用电"), x + 19, 479, 160, 16, ink, true);
            Key(L.T("运行"), x + side - 164, 479, accent, 80); Key(L.T("休眠"), x + side - 86, 479, purple, 80);
            Bars(hours, new Rectangle(x + 22, 531, side - 44, BottomEdge - 578), day, true);
        }

        int sort = 2;
        bool ascending;
        const int PageLength = 8;
        void ReadApps(DateTime today)
        {
            var apps = rankMode == 0 ? S.Apps : db.Ranking(rankMode == 1 ? today : Monday, today.AddDays(1));
            string query = search.Text.Trim();
            double SortBy(Share s) => sort == 0 ? s.Cpu : sort == 1 ? s.Gpu : s.Sum;
            ranking = apps.Where(x => x.Value.Sum > 0 && x.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(x => (ascending ? 1 : -1) * SortBy(x.Value)).ThenBy(x => x.Key).ToArray();
            skip = Math.Min(skip, Math.Max(0, ranking.Length - 1) / PageLength * PageLength);
            if (!ranking.Skip(skip).Take(PageLength).Any(p => p.Key == selected))
                selected = ranking.Length == 0 ? "" : ranking[skip].Key;
            trend = db.Trend(selected, today.AddDays(-6));
        }
        void PageApps(int move)
        {
            int next = skip + move * PageLength;
            if (next < 0 || next >= ranking.Length) return;
            skip = next; selected = ""; Reload();
        }
        void Apps()
        {
            Segments(X + 135, 22, 212, 36, new[] { L.T("实时"), L.T("今日"), L.T("本周") }, rankMode, i => { rankMode = i; skip = 0; selected = ""; Reload(); });
            Box(RightEdge - 238, 21, 238, 38, search.Focused ? teal : line, 10);
            Box(RightEdge - 237, 22, 236, 36, panel, 9);
            IconAt("search", RightEdge - 226, 31, 18, muted);
            Hit(RightEdge - 238, 21, 238, 38, () => search.Focus());
            if (search.TextLength > 0) { IconAt("close", RightEdge - 27, 32, 16, muted); Hit(RightEdge - 33, 22, 32, 36, search.Clear); }
            else if (!search.Focused) T(L.T("搜索进程"), RightEdge - 317, 27, 76, 13, muted, false, 2);
            int rowHeight = 43 + (H - BaseHeight) / 14;
            int w = Content, footer = BodyY + 52 + PageLength * rowHeight;
            Card(X, BodyY, w, footer - BodyY + 54);
            int nameX = X + 67, barX = X + w * 34 / 100, barW = w * 21 / 100;
            T(L.T("排名"), X + 17, BodyY + 13, 46, 13, muted);
            T(L.T("进程名"), nameX, BodyY + 13, 180, 13, muted);
            T(L.T("相对用量"), barX, BodyY + 13, 170, 13, muted);
            string unit = rankMode == 0 ? " W" : " Wh";
            int col = (w - 34 - (barX - X) - barW) / 3;
            int Col(int i) => RightEdge - 18 - (3 - i) * col;
            for (int i = 0; i < 3; i++)
            {
                int id = i, left = Col(i);
                var c = i == 0 ? blue : i == 1 ? orange : teal;
                T((i == 0 ? "CPU" : i == 1 ? "GPU" : L.T("合计")) + unit, left, BodyY + 13, col - 19, 13, sort == i || Over(left, BodyY, col, 50) ? c : muted, true, 2);
                if (sort == i) IconAt(ascending ? "up" : "down", left + col - 18, BodyY + 18, 16, c);
                Hit(left, BodyY, col, 50, () => { ascending = id == sort && !ascending; sort = id; skip = 0; selected = ""; Reload(); });
            }
            Line(X + 18, BodyY + 49, RightEdge - 18, BodyY + 49, line);
            double max = ranking.Length > 0 ? ranking.Max(e => e.Value.Sum) : 1;
            for (int i = skip; i < Math.Min(ranking.Length, skip + PageLength); i++)
            {
                var entry = ranking[i]; var s = entry.Value; int y = BodyY + 52 + (i - skip) * rowHeight;
                bool chosen = entry.Key == selected;
                if (chosen || Over(X + 9, y, w - 18, rowHeight)) Box(X + 9, y + 1, w - 18, rowHeight - 2, chosen ? tint : soft, 7);
                T((i + 1).ToString("00"), X + 21, y, 40, 13, chosen ? teal : muted, true, 0, rowHeight, true);
                T(entry.Key, nameX, y, barX - nameX - 12, 14, ink, chosen, 0, rowHeight);
                int a = (int)Math.Round(s.Cpu * barW / max), b = (int)Math.Round(s.Gpu * barW / max);
                int barY = y + rowHeight / 2 - 4;
                Box(barX, barY, barW, 8, line, 4); Box(barX, barY, a, 8, blue, 4);
                Box(barX + a, barY, b, 8, orange, 4);
                T(s.Cpu.ToString("0.000"), Col(0), y, col - 17, 15, ink, false, 2, rowHeight, true);
                T(rankMode == 0 && (!S.Engines || S.IntegratedOnly) ? "—" : s.Gpu.ToString("0.000"), Col(1), y, col - 17, 15, ink, false, 2, rowHeight, true);
                T(s.Sum.ToString("0.000"), Col(2), y, col - 17, 15, teal, true, 2, rowHeight, true);
                Hit(X + 9, y, w - 18, rowHeight, () => { selected = entry.Key; Reload(); });
            }
            if (ranking.Length == 0) Empty(L.T(!O.Apps ? "软件统计已关闭，可在设置中开启" : search.TextLength > 0 ? "没有匹配的进程" : "等待软件能耗数据…"), X, BodyY + 190, w);
            Line(X + 18, footer + 1, RightEdge - 18, footer + 1, line);
            string appNote = S.IntegratedOnly
                ? L.F("共 {0} 项   ·   核显以 CPU 封装读数为准，不单独分摊", ranking.Length)
                : S.Hybrid ? L.F("共 {0} 项   ·   GPU 列仅分摊独立显卡功耗，核显不另计", ranking.Length)
                : L.F("共 {0} 项   ·   按同名进程合并，依据 CPU 时间与 GPU 引擎活动估算", ranking.Length);
            T(appNote, X + 17, footer + 13, w - 200, 13, muted);
            T($"{skip / PageLength + 1} / {Math.Max(1, (ranking.Length + PageLength - 1) / PageLength)}", RightEdge - 188, footer + 13, 80, 13, muted, false, 2);
            Button("", RightEdge - 93, footer + 10, 33, skip > 0 ? new Action(() => PageApps(-1)) : null, h: 32, icon: "left");
            Button("", RightEdge - 52, footer + 10, 33, skip + PageLength < ranking.Length ? new Action(() => PageApps(1)) : null, h: 32, icon: "right");
            int ty = footer + 70;
            Card(X, ty, w, BottomEdge - ty);
            T(selected == "" ? L.T("近 7 天分时用电") : L.F("{0}   ·   近 7 天分时用电", selected), X + 18, ty + 14, w - 351, 16, ink, true);
            T(Energy(Total.Sum(trend).All), RightEdge - 315, ty + 14, 130, 15, teal, true, 2);
            Key("CPU", RightEdge - 152, ty + 14, blue); Key("GPU", RightEdge - 83, ty + 14, orange);
            Bars(trend, new Rectangle(X + 20, ty + 56, w - 40, BottomEdge - ty - 94), DateTime.Today.AddDays(-6), true, true);
        }
    }
}
