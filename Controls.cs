using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using Microsoft.Win32;

namespace WattTray
{
    sealed partial class Dashboard
    {
        void Edit(string label, double current, double min, double max, int decimals, Action<double> save)
        {
            using (var form = new Form
            {
                Text = label,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(310, 125),
                Font = new Font("Microsoft YaHei UI", 10)
            })
            {
                var input = new NumericUpDown
                {
                    Minimum = (decimal)min,
                    Maximum = (decimal)max,
                    DecimalPlaces = decimals,
                    Value = (decimal)current,
                    Increment = decimals == 0 ? 1 : .01m,
                    Left = 22,
                    Top = 19,
                    Width = 267
                };
                var ok = new Button { Left = 191, Top = 69, Width = 98, Height = 34, Text = "确定", DialogResult = DialogResult.OK };
                form.Controls.Add(input); form.Controls.Add(ok); form.AcceptButton = ok;
                form.Shown += (s, a) => input.Select(0, input.Text.Length);
                if (form.ShowDialog(this) == DialogResult.OK) save((double)input.Value);
            }
        }
        void SetRun(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (enabled) key.SetValue("WattTray", "\"" + Application.ExecutablePath + "\" --tray");
                    else key.DeleteValue("WattTray", false);
                }
                var o = O.Copy(); o.Auto = enabled; Save(o);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法设置登录启动"); }
        }
        void SettingsPage()
        {
            T("本地存储   ·   不检查更新", RightEdge - 264, 27, 264, 14, muted, false, 2);
            int w = (Content - 16) / 2, x = X + w + 16, h = BottomEdge - BodyY;
            Card(X, BodyY, w, h);
            T("能耗与电费", X + 20, BodyY + 17, w - 40, 18, ink, true);
            int row = (h - 129) / 6;
            void Value(int i, string label, string detail, string unit, double current, double min, double max, int dec, Action<Options, double> write)
            {
                int y = BodyY + 59 + i * row;
                if (i != 0) Line(X + 20, y, X + w - 20, y, line);
                T(label, X + 20, y + row / 2 - 26, w - 186, 15, ink, true);
                T(detail, X + 20, y + row / 2, w - 180, 13, muted);
                Button(current.ToString("F" + dec) + " " + unit, X + w - 151, y + row / 2 - 18, 132, () => Edit(label, current, min, max, dec, v =>
                {
                    var o = O.Copy(); write(o, v); Save(o);
                }));
            }
            Value(0, "电价", "按墙插用电量计算", "元 / 度", O.Rate, 0, 100, 3, (o, v) => o.Rate = v);
            int ySupply = BodyY + 59 + row;
            Line(X + 20, ySupply, X + w - 20, ySupply, line);
            T("电源规格", X + 20, ySupply + row / 2 - 26, w - 186, 15, ink, true);
            T($"80 PLUS {O.Level} · {O.Volts} V 参考曲线", X + 20, ySupply + row / 2, w - 160, 13, muted);
            Button($"{O.Rated:0} W", X + w - 151, ySupply + row / 2 - 18, 132, OpenSupply, icon: "down");
            Value(2, "其他负载", "含主板、内存、硬盘与风扇", "W", O.Other, 0, 1000, 1, (o, v) => o.Other = v);
            Value(3, "休眠功耗", "独立估算休眠时的墙插功耗", "W", O.Sleep, 0, 200, 1, (o, v) => o.Sleep = v);
            Value(4, "GPU 空闲基线", "仅分摊超出基线的显卡功耗", "W", O.GpuBase, 0, 300, 1, (o, v) => o.GpuBase = v);
            Value(5, "CPU 空闲基线", "仅在缺少核心功耗时用于分摊", "W", O.CpuBase, 0, 300, 1, (o, v) => o.CpuBase = v);
            IconAt("info", X + 19, BottomEdge - 44, 16, muted);
            T("电价影响历史电费，其他参数仅影响新记录。", X + 41, BottomEdge - 49, w - 55, 13, muted);
            int prefs = 245 + (H - BaseHeight) / 3;
            Card(x, BodyY, w, prefs);
            T("后台与外观", x + 20, BodyY + 17, w - 40, 18, ink, true);
            void Toggle(int i, string label, bool on, Action action)
            {
                int height = (prefs - 71) / 3;
                int y = BodyY + 53 + i * height;
                if (Over(x + 12, y, w - 24, height)) Box(x + 12, y, w - 24, height, soft, 8);
                T(label, x + 20, y, w - 98, 15, ink, false, 0, height);
                Box(x + w - 65, y + height / 2 - 12, 44, 24, on ? teal : muted, 12);
                Dot(x + w - (on ? 33 : 53), y + height / 2, 9, Color.White);
                Hit(x + 12, y, w - 24, height, action);
            }
            Toggle(0, "登录后静默启动", O.Auto, () => SetRun(!O.Auto));
            Toggle(1, "按软件记录能耗", O.Apps, () => { var o = O.Copy(); o.Apps = !o.Apps; Save(o); });
            Toggle(2, "深色模式", O.Dark, FlipTheme);
            int device = BodyY + prefs + 16;
            Card(x, device, w, BottomEdge - device);
            T("本机设备", x + 20, device + 17, w - 40, 18, ink, true);
            string[] names = { Host.Cpu, S.GpuName, Host.Board, (Host.Admin ? "管理员" : "普通用户") + "   ·   PawnIO " + (FanHub.Driver ? "已安装" : "未检测到") };
            string[] icons = { "cpu", "gpu", "board", "lock" };
            for (int i = 0; i < 4; i++)
            {
                int y = device + 65 + i * (BottomEdge - device - 142) / 4;
                IconAt(icons[i], x + 20, y + 3, 20, muted); T(names[i], x + 53, y, w - 72, 14, ink);
                if (names[i].Length > 34) Hit(x + 50, y, w - 70, 26, null, names[i]);
            }
            Button("打开数据目录", x + 18, BottomEdge - 60, (w - 48) / 2, () => Process.Start("explorer.exe", "\"" + Program.Folder + "\""), icon: "folder");
            Button("退出并停止记录", x + 30 + (w - 48) / 2, BottomEdge - 60, (w - 48) / 2, quit, icon: "power");
        }
        void Elevate()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--fans") { UseShellExecute = true, Verb = "runas" });
                quit();
            }
            catch (System.ComponentModel.Win32Exception ex) { if (ex.NativeErrorCode != 1223) MessageBox.Show(this, ex.Message); }
        }
        void PickFan(string key)
        {
            fanKey = key; draft = new FanPlan();
            db.db.Each("SELECT lo,mid,hi,fixed,manual FROM profiles WHERE id=?", r =>
            {
                draft = new FanPlan { Low = (int)r[0], Mid = (int)r[1], High = (int)r[2], Fixed = (int)r[3], Manual = r[4] != 0 };
            }, Host.Board + "|" + key);
        }
        void ApplyPlan(Channel c)
        {
            var plan = new FanPlan { Low = draft.Low, Mid = draft.Mid, High = draft.High, Fixed = draft.Fixed, Manual = draft.Manual };
            string mode = plan.Manual ? $"固定 {plan.Fixed}%" : "温控曲线";
            string msg = $"{c.Chip}  ·  {c.Label}\n{c.Key}\n\n本次使用{mode}。请确认该编号对应普通风扇，勿用于水泵，并关闭其他控扇工具。应用后请核对实际转速。\n\n确定接管这个通道？";
            if (MessageBox.Show(this, msg, "确认调速", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!engine.Fans.Apply(c.Key, plan, S))
                MessageBox.Show(this, "未能接管。请检查温度、转速、PWM 回读，以及是否有其他调速程序。", "主板风扇");
            else
            {
                engine.SampleSoon();
                db.db.Exec("INSERT OR REPLACE INTO profiles VALUES(?,?,?,?,?,?)", Host.Board + "|" + c.Key, plan.Low, plan.Mid, plan.High, plan.Fixed, plan.Manual);
            }
            Reload();
        }

        int dragPoint = -1;
        readonly Point[] handles = new Point[3];
        Rectangle editor;
        int GrabPoint(Point point)
        {
            if (page != 3 || editor.IsEmpty) return -1;
            for (int i = 0; i < (draft.Manual ? 1 : 3); i++)
                if (Math.Abs(point.X - handles[i].X) <= 14 && Math.Abs(point.Y - handles[i].Y) <= 14) return i;
            return -1;
        }
        void MoveHandle(int y)
        {
            if (page != 3 || editor.Height == 0) return;
            int duty = 50 + (int)Math.Round((editor.Bottom - y) * 50.0 / editor.Height);
            if (draft.Manual) draft.Fixed = Math.Max(50, Math.Min(100, duty));
            else if (dragPoint == 0) draft.Low = Math.Max(50, Math.Min(draft.Mid, duty));
            else if (dragPoint == 1) draft.Mid = Math.Max(draft.Low, Math.Min(draft.High, duty));
            else if (dragPoint == 2) draft.High = Math.Max(draft.Mid, Math.Min(100, duty));
            Invalidate();
        }
        void FanGraph(int x, int y, int w, int h)
        {
            editor = new Rectangle(x + 65, y + 13, w - 104, h - 53);
            var r = editor;
            int Px(int temp) => r.X + (temp - 40) * r.Width / 40;
            int Py(int duty) => r.Bottom - (duty - 50) * r.Height / 50;
            for (int i = 50; i <= 100; i += 10)
            {
                T(i + "%", x + 4, Py(i) - 13, 48, 12, muted, false, 2);
                Line(r.X, Py(i), r.Right, Py(i), line, 1, true);
            }
            int[] temps = { 40, 60, 72, 80 };
            foreach (int t in temps) T(t + " °C", Px(t) - 32, r.Bottom + 7, 64, 12, muted, false, 1);
            var pts = new System.Collections.Generic.List<PointF>();
            foreach (int t in draft.Manual ? new[] { 40, 75, 80 } : temps)
            {
                if (draft.Manual && t != 40) pts.Add(new PointF(Px(t), Py(draft.Target(t - 1))));
                pts.Add(new PointF(Px(t), Py(draft.Target(t))));
            }
            Stroke(pts, accent, r.Y, r.Bottom, 2.5f, 65, false);
            for (int i = 0; i < (draft.Manual ? 1 : 3); i++)
            {
                int t = draft.Manual ? 60 : temps[i];
                int cx = Px(t), cy = Py(draft.Target(t));
                handles[i] = new Point(cx, cy);
                bool hover = Over(cx - 14, cy - 14, 29, 29) || dragPoint == i;
                Dot(cx, cy, hover ? 14 : 11, Alpha(accent, 38)); Dot(cx, cy, 7, teal); Dot(cx, cy, 4, panel);
                Hit(cx - 14, cy - 14, 29, 29);
            }
            Dot(r.Right, r.Y, 5, orange);
            if (S.CpuTemp > 0)
            {
                int t = Math.Max(40, Math.Min(80, (int)Math.Round(Math.Max(S.CpuTemp, S.GpuTemp))));
                int xx = Px(t), yy = Py(draft.Target(t));
                Line(xx, yy, xx, r.Bottom, orange, 1, true); Dot(xx, yy, 4, orange);
            }
        }
        void FanPage()
        {
            bool driver = FanHub.Driver;
            bool blocked = S.Conflict || !driver;
            T(Host.Board, X + 123, 28, Content - 469, 14, muted);
            Button("全部交还主板", RightEdge - 310, 22, 137, engine.Fans.Active ? new Action(() => { engine.Fans.Restore(); Reload(); }) : null);
            Action scan = null;
            if (!blocked && !engine.Fans.Active && !engine.Fans.Scanning) scan = Host.Admin ? new Action(engine.Scan) : Elevate;
            Button(Host.Admin ? "重新检测" : "以管理员身份重启", RightEdge - 162, 22, 162, scan, true);
            int left = Content * 40 / 100, x = X + left + 16, w = Content - left - 16, h = BottomEdge - BodyY;
            Card(X, BodyY, left, h); Card(x, BodyY, w, h);
            T("风扇通道", X + 18, BodyY + 16, 145, 17, ink, true);
            T($"{fans.Count(c => c.Rpm > 0)} 路有效转速", X + left - 170, BodyY + 16, 150, 13, teal, true, 2);
            Line(X + 18, BodyY + 58, X + left - 18, BodyY + 58, line);
            if (fans.Length == 0)
            {
                string reason = S.Conflict ? "检测到其他控扇程序" : !driver ? "未检测到 PawnIO" : !Host.Admin ? "需要管理员权限" : engine.Fans.Scanning ? "正在探测主板…" : "尚未发现风扇通道";
                string action = S.Conflict ? "请先退出 FanControl 或 SpeedFan。" : !driver ? "请从 pawnio.eu 获取官方驱动。" : !Host.Admin ? "在右上方授权后即可检测风扇。" : "请检查 BIOS 风扇设置，程序会自动重试。";
                int center = BodyY + h / 2 - 60;
                Dot(X + left / 2, center, 39, tint); IconAt("fan", X + left / 2 - 22, center - 22, 44, teal);
                T(reason, X + 14, center + 63, left - 28, 18, ink, true, 1);
                T(action, X + 10, center + 102, left - 20, 14, muted, false, 1);
                T("检测不会自动接管风扇", X + 12, center + 132, left - 24, 14, muted, false, 1);
            }
            int step = (h - 192) / 5;
            for (int i = fanSkip; i < Math.Min(fans.Length, fanSkip + 5); i++)
            {
                var c = fans[i]; int y = BodyY + 72 + (i - fanSkip) * step;
                bool on = c.Key == fanKey;
                if (on || Over(X + 12, y, left - 24, step - 7)) Box(X + 12, y, left - 24, step - 7, on ? tint : soft, 10);
                IconAt("fan", X + 24, y + step / 2 - 17, 25, on ? teal : muted);
                T(c.Label, X + 58, y + step / 2 - 33, left - 180, 16, ink, true);
                T(c.Rpm >= 0 ? $"{c.Rpm} RPM" : "无信号", X + left - 141, y + step / 2 - 33, 116, 16, on ? teal : ink, true, 2, 26, c.Rpm >= 0);
                string state = c.Target > 0 ? $"目标 {c.Target}%" : c.Rpm <= 0 && c.LastRpm > 0 ? $"上次 {c.LastRpm} RPM · {c.Seen:HH:mm:ss}" :
                    c.Ready ? c.FirmwareAuto ? "主板自动" : $"PWM {c.Percent}%" : "只读或未接入";
                T(c.Chip + "   ·   " + state, X + 58, y + step / 2 - 5, left - 77, 12, c.Target > 0 ? teal : muted);
                Hit(X + 12, y, left - 24, step - 7, () => PickFan(c.Key), c.Key);
            }
            if (fans.Length > 5)
            {
                Button("上一页", X + 18, BottomEdge - 119, 75, fanSkip >= 5 ? new Action(() => fanSkip -= 5) : null, h: 31);
                Button("下一页", X + 101, BottomEdge - 119, 75, fanSkip + 5 < fans.Length ? new Action(() => fanSkip += 5) : null, h: 31);
            }
            string note = !string.IsNullOrEmpty(fanMessage) ? fanMessage : "仅对确认后的通道调速";
            Line(X + 18, BottomEdge - 78, X + left - 18, BottomEdge - 78, line);
            T(note, X + 18, BottomEdge - 68, left - 36, 13, teal, true); Hit(X + 18, BottomEdge - 68, left - 36, 26, null, note);
            T("关闭面板后继续运行，退出时尝试恢复。", X + 18, BottomEdge - 42, left - 36, 13, muted);
            var channel = fans.FirstOrDefault(c => c.Key == fanKey);
            T(channel?.Label ?? "调速方案预览", x + 19, BodyY + 16, w - 242, 17, ink, true);
            T($"CPU {Temp(S.CpuTemp)}    GPU {Temp(S.GpuTemp)}", x + w - 241, BodyY + 16, 220, 14, muted, false, 2);
            Segments(x + 20, BodyY + 66, 195, 36, new[] { "温控曲线", "固定比例" }, draft.Manual ? 1 : 0, i => draft.Manual = i == 1);
            Button("均衡", x + w - 178, BodyY + 66, 75, () => draft = new FanPlan());
            Button("强冷", x + w - 95, BodyY + 66, 75, () => draft = new FanPlan { Low = 65, Mid = 80, High = 100 });
            int bottom = BottomEdge - 228;
            T("上下拖动圆点调整占空比", x + 21, BodyY + 124, w - 236, 13, muted);
            double temp = Math.Max(S.CpuTemp, S.GpuTemp);
            T(S.CpuTemp > 0 ? $"当前 {temp:0} °C   ·   预览 {draft.Target(temp)}%" : "未读取 CPU 温度", x + w - 236, BodyY + 124, 216, 13, teal, true, 2);
            FanGraph(x, BodyY + 164, w, bottom - BodyY - 164);
            int dx = (w - 35) / 4;
            if (draft.Manual)
                Button($"目标占空比    {draft.Fixed} %", x + 20, bottom, w - 40, () => Edit("占空比 %", draft.Fixed, 50, 100, 0, v => draft.Fixed = (int)v));
            else
            {
                Button($"40°   {draft.Low}%", x + 20, bottom, dx - 6, () => Edit("40 °C 占空比", draft.Low, 50, draft.Mid, 0, v => draft.Low = (int)v));
                Button($"60°   {draft.Mid}%", x + 20 + dx, bottom, dx - 6, () => Edit("60 °C 占空比", draft.Mid, draft.Low, draft.High, 0, v => draft.Mid = (int)v));
                Button($"72°   {draft.High}%", x + 20 + 2 * dx, bottom, dx - 6, () => Edit("72 °C 占空比", draft.High, draft.Mid, 100, 0, v => draft.High = (int)v));
                Button("80°   100%", x + 20 + 3 * dx, bottom, dx - 6, null, icon: "lock");
            }
            T("跟随 CPU 与 GPU 的较高温度，降速延迟 15 秒。", x + 20, bottom + 53, w - 37, 13, muted);
            T("下限 50%，达到 80 °C 时全速运转。请勿用于水泵。", x + 20, bottom + 78, w - 37, 13, muted);
            string hint = channel == null ? "预览不会写入硬件。" : !channel.Ready ? "需要有效转速和可调通道。" : S.CpuTemp <= 0 ? "未读到 CPU 温度，暂不可调速。" : channel.FirmwareAuto ? "自动模式下 PWM 不可见，接管后核对。" : "确认应用后生效。";
            T(hint, x + 20, bottom + 110, w - 40, 14, teal, true);
            bool ready = channel?.Ready == true && S.CpuTemp > 0 && !blocked && Host.Admin && (S.GpuName == "GPU" || S.GpuTemp > 0);
            Button("应用到所选通道", x + 20, BottomEdge - 69, w - 40, ready ? new Action(() => ApplyPlan(channel)) : null, true, 46);
        }
    }
}


