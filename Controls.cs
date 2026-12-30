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
                Font = new Font(L.FontFamily, 10)
            })
            {
                var input = new NumericUpDown
                {
                    Minimum = (decimal)min,
                    Maximum = (decimal)max,
                    DecimalPlaces = decimals,
                    Value = Math.Max((decimal)min, Math.Min((decimal)max, (decimal)current)),
                    Increment = decimals == 0 ? 1m : decimals == 1 ? .1m : decimals == 2 ? .01m : .001m,
                    Left = 22,
                    Top = 19,
                    Width = 267
                };
                var ok = new Button { Left = 191, Top = 69, Width = 98, Height = 34, Text = L.T("确定"), DialogResult = DialogResult.OK };
                form.Controls.Add(input); form.Controls.Add(ok); form.AcceptButton = ok;
                form.Shown += (s, a) => input.Select(0, input.Text.Length);
                if (form.ShowDialog(this) == DialogResult.OK) save((double)input.Value);
            }
        }

        void EditPoint(string label, int currentTemp, int minTemp, int maxTemp, int currentDuty, int minDuty, int maxDuty, Action<int, int> save)
        {
            using (var form = new Form
            {
                Text = label,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(340, 152),
                Font = new Font(L.FontFamily, 9.5f)
            })
            {
                var tLabel = new Label { Left = 20, Top = 16, Width = 148, Height = 22, Text = L.F("触发温度 ({0}–{1} °C)", minTemp, maxTemp) };
                var dLabel = new Label { Left = 176, Top = 16, Width = 148, Height = 22, Text = L.F("转速占空比 ({0}–{1}%)", minDuty, maxDuty) };
                var tInput = new NumericUpDown
                {
                    Minimum = minTemp,
                    Maximum = maxTemp,
                    Value = Math.Max(minTemp, Math.Min(maxTemp, currentTemp)),
                    Left = 20,
                    Top = 42,
                    Width = 140
                };
                var dInput = new NumericUpDown
                {
                    Minimum = minDuty,
                    Maximum = maxDuty,
                    Value = Math.Max(minDuty, Math.Min(maxDuty, currentDuty)),
                    Left = 180,
                    Top = 42,
                    Width = 140
                };
                var cancel = new Button { Left = 132, Top = 98, Width = 90, Height = 34, Text = L.T("取消"), DialogResult = DialogResult.Cancel };
                var ok = new Button { Left = 230, Top = 98, Width = 90, Height = 34, Text = L.T("确定"), DialogResult = DialogResult.OK };
                form.Controls.AddRange(new Control[] { tLabel, dLabel, tInput, dInput, cancel, ok });
                form.AcceptButton = ok; form.CancelButton = cancel;
                form.Shown += (s, a) => { tInput.Focus(); tInput.Select(0, tInput.Text.Length); };
                if (form.ShowDialog(this) == DialogResult.OK) save((int)tInput.Value, (int)dInput.Value);
            }
        }

        void EditGameThreshold()
        {
            using (var form = new Form
            {
                Text = L.T("游戏 / 显卡高载触发阈值"),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(370, 176),
                Font = new Font(L.FontFamily, 9.5f)
            })
            {
                var info = new Label
                {
                    Left = 20,
                    Top = 14,
                    Width = 330,
                    Height = 38,
                    Text = L.T("检测到全屏 3D 游戏，或满足以下任一显卡阈值持续 4 秒，即自动将风扇交还主板 BIOS 控制："),
                    ForeColor = Color.FromArgb(95, 112, 130)
                };
                var pLabel = new Label { Left = 20, Top = 58, Width = 155, Height = 22, Text = L.T("显卡占用率 ≥ (%)") };
                var wLabel = new Label { Left = 195, Top = 58, Width = 155, Height = 22, Text = L.T("显卡功耗 ≥ (W)") };
                var pInput = new NumericUpDown { Minimum = 15, Maximum = 95, Value = O.GameGpuPct, Left = 20, Top = 84, Width = 155 };
                var wInput = new NumericUpDown { Minimum = 15, Maximum = 350, Value = Math.Max(15m, Math.Min(350m, (decimal)O.GameGpuWatts)), Left = 195, Top = 84, Width = 155 };
                var cancel = new Button { Left = 162, Top = 128, Width = 90, Height = 32, Text = L.T("取消"), DialogResult = DialogResult.Cancel };
                var ok = new Button { Left = 260, Top = 128, Width = 90, Height = 32, Text = L.T("保存"), DialogResult = DialogResult.OK };
                form.Controls.AddRange(new Control[] { info, pLabel, wLabel, pInput, wInput, cancel, ok });
                form.AcceptButton = ok; form.CancelButton = cancel;
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    var o = O.Copy();
                    o.GameGpuPct = (int)pInput.Value;
                    o.GameGpuWatts = (double)wInput.Value;
                    Save(o);
                }
            }
        }

        internal void ApplyFanNames(Channel[] list)
        {
            if (list == null || list.Length == 0) return;
            var map = db.FanNames();
            foreach (var c in list)
                c.CustomName = map.TryGetValue(c.StorageId, out string name) ? name : "";
        }

        void RenameFanDialog(Channel c)
        {
            if (c == null) return;
            string[] presets = c.IsGpu
                ? new[] { L.T("显卡风扇"), L.T("显卡主扇"), L.T("显卡辅扇") }
                : new[] { L.T("CPU 风扇"), L.T("CPU 辅扇"), L.T("机箱前风"), L.T("机箱后风"), L.T("机箱顶风"), L.T("水冷排扇") };
            int rows = (presets.Length + 2) / 3;
            int dialogH = 176 + rows * 34;
            using (var form = new Form
            {
                Text = L.T("重命名风扇通道"),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(376, dialogH),
                Font = new Font(L.FontFamily, 9.5f)
            })
            {
                var info = new Label
                {
                    Left = 20,
                    Top = 16,
                    Width = 336,
                    Height = 22,
                    Text = L.F("{0}  ·  {1}  ·  原始通道 {2}", c.SourceTag, c.Chip, c.Label),
                    ForeColor = Color.FromArgb(95, 112, 130)
                };
                var input = new TextBox
                {
                    Left = 20,
                    Top = 44,
                    Width = 336,
                    MaxLength = 20,
                    Text = c.DisplayName
                };
                var tip = new Label
                {
                    Left = 20,
                    Top = 80,
                    Width = 336,
                    Height = 20,
                    Text = L.T("快捷命名（点击填入，最多 20 字）："),
                    ForeColor = Color.FromArgb(95, 112, 130)
                };
                form.Controls.Add(info); form.Controls.Add(input); form.Controls.Add(tip);
                for (int i = 0; i < presets.Length; i++)
                {
                    string preset = presets[i];
                    var chip = new Button
                    {
                        Left = 20 + (i % 3) * 114,
                        Top = 104 + (i / 3) * 34,
                        Width = 108,
                        Height = 28,
                        Text = preset
                    };
                    chip.Click += (s, a) => { input.Text = preset; input.Focus(); input.SelectionStart = input.TextLength; };
                    form.Controls.Add(chip);
                }
                int btnY = dialogH - 48;
                bool reset = false;
                var resetBtn = new Button { Left = 20, Top = btnY, Width = 92, Height = 32, Text = L.T("恢复默认") };
                resetBtn.Click += (s, a) => { reset = true; form.DialogResult = DialogResult.OK; form.Close(); };
                var cancel = new Button { Left = 172, Top = btnY, Width = 88, Height = 32, Text = L.T("取消"), DialogResult = DialogResult.Cancel };
                var ok = new Button { Left = 268, Top = btnY, Width = 88, Height = 32, Text = L.T("保存"), DialogResult = DialogResult.OK };
                form.Controls.Add(resetBtn); form.Controls.Add(cancel); form.Controls.Add(ok);
                form.AcceptButton = ok; form.CancelButton = cancel;
                form.Shown += (s, a) => { input.Focus(); input.SelectAll(); };
                if (form.ShowDialog(this) != DialogResult.OK) return;
                string next = reset ? "" : input.Text.Trim();
                if (string.Equals(next, c.Label, StringComparison.Ordinal)) next = "";
                db.SaveFanName(c.StorageId, next);
                Reload();
            }
        }

        void SetRun(bool enabled)
        {
            try
            {
                Startup.Set(enabled, Application.ExecutablePath, O.AutoApplyFans && db.HasEnabledFans(Host.Board));
                var o = O.Copy(); o.Auto = enabled; Save(o);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, L.T("无法设置登录启动")); }
        }
        bool showCalibration;
        void SettingsPage()
        {
            T($"{Program.VersionTag}   ·   " + L.T("本地存储   ·   不检查更新"), RightEdge - 360, 27, 360, 14, muted, false, 2);
            int w = (Content - 16) / 2, x = X + w + 16, h = BottomEdge - BodyY;
            Card(X, BodyY, w, h);
            T(L.T("能耗与电费"), X + 20, BodyY + 17, w - 160, 18, ink, true);
            Button(L.T(showCalibration ? "收起校准" : "高级校准"), X + w - 132, BodyY + 14, 112, () => showCalibration = !showCalibration, h: 32);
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
            Value(0, L.T("电价"), L.T("按墙插用电量计算"), L.T("元 / 度"), O.Rate, 0, 100, 3, (o, v) => o.Rate = v);
            int ySupply = BodyY + 59 + row;
            Line(X + 20, ySupply, X + w - 20, ySupply, line);
            T(L.T(O.IsLaptop ? "电源适配器" : "电源规格"), X + 20, ySupply + row / 2 - 26, w - 186, 15, ink, true);
            T(L.F("{0} · {1} V 参考曲线", O.SupplyTag, O.Volts), X + 20, ySupply + row / 2, w - 160, 13, muted);
            Button($"{O.Rated:0} W", X + w - 151, ySupply + row / 2 - 18, 132, OpenSupply, icon: "down");
            if (showCalibration)
            {
                Value(2, L.T("其他负载"), L.T(O.IsLaptop ? "含屏幕背光、主板、内存、硬盘与网卡" : "含主板、内存、硬盘与风扇"), "W", O.Other, 0, 1000, 1, (o, v) => o.Other = v);
                Value(3, L.T("休眠功耗"), L.T("外接电源时的休眠墙插功耗"), "W", O.Sleep, 0, 200, 1, (o, v) => o.Sleep = v);
                Value(4, L.T("GPU 空闲基线"), L.T(S.IntegratedOnly ? "核显不单独分摊" : "仅分摊超出基线的独立显卡功耗"), "W", O.GpuBase, 0, 300, 1, (o, v) => o.GpuBase = v);
                Value(5, L.T("CPU 空闲基线"), L.T("仅在缺少核心功耗时用于分摊"), "W", O.CpuBase, 0, 300, 1, (o, v) => o.CpuBase = v);
            }
            else
            {
                int y = ySupply + row;
                Line(X + 20, y, X + w - 20, y, line);
                T(L.T("当前估算方式"), X + 20, y + 24, w - 40, 16, ink, true);
                T(L.T(O.IsLaptop ? "电池供电时只记录设备用电，暂停累计电费。" : "按电源效率估算墙插用电，按电价计算电费。"), X + 20, y + 59, w - 40, 14, muted);
                Box(X + 20, y + 110, w - 40, 132, soft, 12);
                T(L.T(O.IsLaptop ? "笔记本负载" : "台式机负载"), X + 37, y + 125, w - 80, 15, ink, true);
                T(L.F("其他硬件 {0} W    ·    休眠 {1} W", O.Other.ToString("0.#"), O.Sleep.ToString("0.#")), X + 37, y + 163, w - 80, 14, muted);
                T(S.IntegratedOnly ? L.T("核显功耗随 CPU 统计") : L.F("空闲基线    CPU {0} W    ·    GPU {1} W", O.CpuBase.ToString("0.#"), O.GpuBase.ToString("0.#")), X + 37, y + 196, w - 80, 14, muted);
                T(L.T("默认值即可使用。有实测数据时，可在高级校准中调整。"), X + 20, y + 268, w - 40, 13, muted);
            }
            IconAt("info", X + 19, BottomEdge - 44, 16, muted);
            T(L.T("电价影响历史电费，其他参数仅影响新记录。"), X + 41, BottomEdge - 49, w - 55, 13, muted);
            int prefs = 245 + (H - BaseHeight) / 3;
            Card(x, BodyY, w, prefs);
            T(L.T("后台与外观"), x + 20, BodyY + 17, w - 40, 18, ink, true);
            int prefRow = (prefs - 65) / 4;
            void Toggle(int i, string label, bool on, Action action)
            {
                int y = BodyY + 53 + i * prefRow;
                if (Over(x + 12, y, w - 24, prefRow)) Box(x + 12, y, w - 24, prefRow, soft, 8);
                T(label, x + 20, y, w - 98, 15, ink, false, 0, prefRow);
                Box(x + w - 65, y + prefRow / 2 - 12, 44, 24, on ? teal : muted, 12);
                Dot(x + w - (on ? 33 : 53), y + prefRow / 2, 9, Color.White);
                Hit(x + 12, y, w - 24, prefRow, action);
            }
            Toggle(0, L.T("登录后静默启动"), O.Auto, () => SetRun(!O.Auto));
            Toggle(1, L.T("按软件记录能耗"), O.Apps, () => { var o = O.Copy(); o.Apps = !o.Apps; Save(o); });
            Toggle(2, L.T("深色模式"), O.Dark, FlipTheme);
            int langY = BodyY + 53 + 3 * prefRow;
            T(L.T("界面语言"), x + 20, langY, 120, 15, ink, false, 0, prefRow);
            Segments(x + w - 322, langY + (prefRow - 30) / 2, 302, 30, new[] { L.T("自动"), "中文", "EN", "日本語", "한국어" }, O.Language, i =>
            {
                var o = O.Copy(); o.Language = i; Save(o);
            });
            int device = BodyY + prefs + 16;
            Card(x, device, w, BottomEdge - device);
            T(L.T("本机设备"), x + 20, device + 17, 115, 18, ink, true);
            Segments(x + w - 246, device + 14, 226, 30, new[] { L.T("自动"), L.T("台式机"), L.T("笔记本") }, O.DeviceMode, i =>
            {
                var o = O.Copy();
                bool switched = o.SetDeviceMode(i);
                Save(o);
                if (switched) EventLog.Note($"切换设备类型 {o.DeviceLabel}，已应用推荐参数");
            });
            string gpuInfo = S.IntegratedOnly
                ? L.F("{0}（核显 · 不另计）", S.GpuName)
                : Host.HasIntegratedGpu && S.HasDiscreteGpu
                    ? L.F("{0}  +  {1}（核显）", S.GpuName, Host.IntegratedGpu)
                    : S.GpuName;
            string boardInfo = L.F("{0}   ·   识别：{1}{2}", Host.DisplayBoard, Host.DetectedDeviceName, Host.HasBattery ? L.T("（有电池）") : "");
            string[] names = { Host.Cpu, gpuInfo, boardInfo, L.F("{0}   ·   能耗统计无需安装 PawnIO", L.T(Host.Admin ? "管理员" : "普通用户")) };
            string[] icons = { "cpu", "gpu", "board", "lock" };
            for (int i = 0; i < 4; i++)
            {
                int y = device + 65 + i * (BottomEdge - device - 142) / 4;
                IconAt(icons[i], x + 20, y + 3, 20, muted); T(names[i], x + 53, y, w - 72, 14, ink);
                if (names[i].Length > 34) Hit(x + 50, y, w - 70, 26, null, names[i]);
            }
            Button(L.T("打开数据目录"), x + 18, BottomEdge - 60, (w - 48) / 2, () => Process.Start("explorer.exe", "\"" + Program.Folder + "\""), icon: "folder");
            Button(L.T("退出并停止记录"), x + 30 + (w - 48) / 2, BottomEdge - 60, (w - 48) / 2, quit, icon: "power");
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
            db.db.Each("SELECT lo,mid,hi,fixed,manual,t1,t2,t3,t4,top,lim FROM profiles WHERE id=?", r =>
            {
                var p = new FanPlan
                {
                    Low = (int)r[0],
                    Mid = (int)r[1],
                    High = (int)r[2],
                    Fixed = (int)r[3],
                    Manual = r[4] != 0,
                    T1 = (int)r[5],
                    T2 = (int)r[6],
                    T3 = (int)r[7],
                    T4 = (int)r[8],
                    Top = (int)r[9],
                    Limit = (int)r[10]
                };
                if (p.Top < p.High || p.Top > 100) p.Top = Math.Max(p.High, 100);
                if (p.Limit < 65 || p.Limit > FanPlan.EmergencyTemp) p.Limit = 90;
                if (!(p.T1 >= FanPlan.MinTemp && p.T1 <= p.T2 - 2 && p.T2 <= p.T3 - 2 && p.T3 <= p.T4 - 2 && p.T4 <= FanPlan.MaxTemp))
                {
                    p.T1 = 50; p.T2 = 66; p.T3 = 80; p.T4 = 90;
                }
                if (p.Valid) draft = p;
            }, Host.Board + "|" + key);
        }
        void ApplyPlan(Channel c)
        {
            if (c == null || c.IsGpu) return;
            var plan = new FanPlan
            {
                T1 = draft.T1, T2 = draft.T2, T3 = draft.T3, T4 = draft.T4, Limit = draft.Limit,
                Low = draft.Low, Mid = draft.Mid, High = draft.High, Top = draft.Top, Fixed = draft.Fixed, Manual = draft.Manual
            };
            bool hasZero = plan.Manual ? plan.Fixed == 0 : plan.Low == 0;
            string mode = plan.Manual
                ? (plan.Fixed == 0 ? L.F("固定 0% 停转（≥{0} °C 拉满保护）", plan.Limit) : L.F("固定 {0}%（≥{1} °C 拉满保护）", plan.Fixed, plan.Limit))
                : (plan.Low == 0 ? L.F("低温停转曲线（≤{0} °C 停转）", plan.T1) : L.F("自定义温控曲线（{0}–{1} °C）", plan.T1, plan.T4));
            string titleName = c.HasCustomName ? $"{c.DisplayName} ({c.Label})" : c.Label;
            string zeroNote = hasZero ? L.F("\n注意：方案含 0% 停转，切勿用于水泵或唯一 CPU 散热扇；温度达 {0} °C 时会自动满速散热。\n", plan.Manual ? plan.Limit : FanPlan.EmergencyTemp) : "\n";
            string msg = L.F("主板通道  ·  {0}  ·  {1}\n{2}\n\n本次使用{3}。请确认该编号对应普通风扇，勿用于水泵，并关闭其他控扇工具。{4}\n确定接管这个通道？", c.Chip, titleName, c.Key, mode, zeroNote);
            if (MessageBox.Show(this, msg, L.T("确认调速"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!engine.Fans.Apply(c.Key, plan, S))
                MessageBox.Show(this, L.T("未能接管。请检查温度、转速、PWM 回读，以及是否有其他调速程序。"), L.T("风扇散热"));
            else
            {
                engine.SampleSoon();
                db.SaveFanProfile(Host.Board, c.Key, plan, true);
                if (O.Auto && O.AutoApplyFans && Host.Admin) Startup.Set(true, Application.ExecutablePath, true);
            }
            Reload();
        }

        int dragPoint = -1;
        readonly Point[] handles = new Point[4];
        Rectangle editor;
        int GrabPoint(Point point)
        {
            if (page != 3 || editor.IsEmpty) return -1;
            int count = draft.Manual ? 2 : 4;
            for (int i = count - 1; i >= 0; i--)
                if (Math.Abs(point.X - handles[i].X) <= 14 && Math.Abs(point.Y - handles[i].Y) <= 14) return i;
            return -1;
        }
        static int Clamp(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));
        void MoveHandle(Point pt)
        {
            if (page != 3 || editor.Height == 0 || editor.Width == 0) return;
            int temp = 30 + (int)Math.Round((pt.X - editor.X) * 70.0 / editor.Width);
            int duty = Clamp((int)Math.Round((editor.Bottom - pt.Y) * 100.0 / editor.Height), 0, 100);
            if (draft.Manual)
            {
                draft.Fixed = duty;
                if (dragPoint == 1) draft.Limit = Clamp(temp, 65, FanPlan.EmergencyTemp);
            }
            else if (dragPoint == 0) { draft.T1 = Clamp(temp, FanPlan.MinTemp, draft.T2 - 2); draft.Low = Clamp(duty, 0, draft.Mid); }
            else if (dragPoint == 1) { draft.T2 = Clamp(temp, draft.T1 + 2, draft.T3 - 2); draft.Mid = Clamp(duty, draft.Low, draft.High); }
            else if (dragPoint == 2) { draft.T3 = Clamp(temp, draft.T2 + 2, draft.T4 - 2); draft.High = Clamp(duty, draft.Mid, draft.Top); }
            else if (dragPoint == 3) { draft.T4 = Clamp(temp, draft.T3 + 2, FanPlan.MaxTemp); draft.Top = Clamp(duty, draft.High, 100); }
            Invalidate();
        }
        void FanGraph(int x, int y, int w, int h)
        {
            editor = new Rectangle(x + 62, y + 14, w - 96, h - 54);
            var r = editor;
            int Px(int temp) => r.X + (temp - 30) * r.Width / 70;
            int Py(int duty) => r.Bottom - duty * r.Height / 100;
            for (int i = 0; i <= 100; i += 20)
            {
                T(i + "%", x + 4, Py(i) - 13, 46, 12, muted, false, 2);
                Line(r.X, Py(i), r.Right, Py(i), line, 1, i != 0);
            }
            for (int t = 30; t <= 100; t += 10)
            {
                int tx = Px(t);
                if (t > 30 && t < 100) Line(tx, r.Y, tx, r.Bottom, Alpha(line, O.Dark ? 110 : 140), 1, true);
                T(t + "°", tx - 22, r.Bottom + 7, 44, 12, muted, false, 1, 24, true);
            }
            var pts = new System.Collections.Generic.List<PointF>();
            if (draft.Manual)
            {
                pts.Add(new PointF(Px(30), Py(draft.Fixed)));
                pts.Add(new PointF(Px(draft.Limit), Py(draft.Fixed)));
                pts.Add(new PointF(Px(draft.Limit), Py(100)));
                pts.Add(new PointF(Px(100), Py(100)));
            }
            else
            {
                if (draft.T1 > 30) pts.Add(new PointF(Px(30), Py(draft.Low)));
                pts.Add(new PointF(Px(draft.T1), Py(draft.Low)));
                pts.Add(new PointF(Px(draft.T2), Py(draft.Mid)));
                pts.Add(new PointF(Px(draft.T3), Py(draft.High)));
                pts.Add(new PointF(Px(draft.T4), Py(draft.Top)));
                if (draft.Top < 100)
                {
                    pts.Add(new PointF(Px(FanPlan.EmergencyTemp), Py(draft.Top)));
                    pts.Add(new PointF(Px(FanPlan.EmergencyTemp), Py(100)));
                }
                pts.Add(new PointF(Px(100), Py(100)));
            }
            Stroke(pts, accent, r.Y, r.Bottom, 2.5f, 65, false, smooth: false);
            int[] hTemps = draft.Manual ? new[] { 48, draft.Limit } : new[] { draft.T1, draft.T2, draft.T3, draft.T4 };
            int[] hDuties = draft.Manual ? new[] { draft.Fixed, draft.Fixed } : new[] { draft.Low, draft.Mid, draft.High, draft.Top };
            for (int i = 0; i < hTemps.Length; i++)
            {
                int cx = Px(hTemps[i]), cy = Py(hDuties[i]);
                handles[i] = new Point(cx, cy);
                bool isLimit = draft.Manual && i == 1;
                Color hc = isLimit ? orange : teal;
                bool hover = Over(cx - 14, cy - 14, 29, 29) || dragPoint == i;
                Dot(cx, cy, hover ? 14 : 11, Alpha(hc, 38)); Dot(cx, cy, 7, hc); Dot(cx, cy, 3.8f, panel);
                Hit(cx - 14, cy - 14, 29, 29);
                if (dragPoint == i)
                {
                    string dragText = isLimit ? L.F("保护 {0} °C · {1}%", hTemps[i], hDuties[i]) : $"{hTemps[i]} °C · {hDuties[i]}%";
                    int bw = isLimit ? 124 : 96;
                    int bx = Clamp(cx - bw / 2, r.X - 10, r.Right - bw + 10);
                    int by = cy < r.Y + 34 ? cy + 16 : cy - 38;
                    Box(bx, by, bw, 24, ink, 6);
                    T(dragText, bx + 4, by, bw - 8, 12, panel, true, 1, 24, true);
                }
            }
            if (S.CpuTemp > 0)
            {
                int rawT = (int)Math.Round(Math.Max(S.CpuTemp, S.GpuTemp));
                int t = Clamp(rawT, 30, 100);
                int xx = Px(t), yy = Py(draft.Target(rawT));
                Line(xx, yy, xx, r.Bottom, orange, 1, true); Dot(xx, yy, 4.2f, orange);
            }
        }

        void GpuFanDetail(Channel c, int x, int w)
        {
            editor = Rectangle.Empty;
            int boxY = BodyY + 68;
            Box(x + 20, boxY, w - 40, 118, soft, 12);
            int third = (w - 46) / 3;
            void Stat(int idx, string title, string val, string sub, Color accentColor)
            {
                int sx = x + 23 + idx * third;
                if (idx > 0) Line(sx, boxY + 20, sx, boxY + 98, line);
                T(title, sx + 8, boxY + 14, third - 16, 13, muted, false, 1);
                T(val, sx + 8, boxY + 44, third - 16, 22, accentColor, true, 1, 34, true);
                T(sub, sx + 8, boxY + 84, third - 16, 12, muted, false, 1);
            }
            string rpmText = c.Rpm >= 0 ? $"{c.Rpm} RPM" : L.T("未提供");
            string rpmSub = L.T(c.Rpm == 0 && c.Percent <= 0 ? "低温智能停转" : c.Rpm > 0 ? "实时转速回读" : "仅提供占空比");
            string pctText = c.Percent >= 0 ? $"{c.Percent} %" : L.T("自动");
            string pctSub = L.T(c.Percent == 0 ? "0% 停转待命" : "显卡 VBIOS 调节");
            Stat(0, L.T("当前转速"), rpmText, rpmSub, orange);
            Stat(1, L.T("风扇占空比"), pctText, pctSub, ink);
            Stat(2, L.T("显卡温度"), Temp(S.GpuTemp), S.Gpu > 0 ? L.F("显卡功耗 {0} W", S.Gpu.ToString("0.0")) : L.T("NVML 传感器"), teal);

            int infoY = boxY + 142;
            T(L.T("硬件识别与控制说明"), x + 22, infoY, w - 44, 15, ink, true);
            string[] rows =
            {
                L.T("通道归属：显卡风扇（通过 NVIDIA NVML 直接识别，无需管理员权限）"),
                L.F("显卡型号：{0}   ·   原始标识：{1} ({2})", S.GpuName, c.Label, c.Key),
                L.T(c.Rpm == 0 && c.Percent <= 0
                    ? "运行状态：当前核心温度较低，显卡固件已自动停转风扇（0 RPM 静音模式）。"
                    : "运行状态：由显卡 VBIOS 按核心与显存热点温度自动平滑调速。"),
                L.T("安全边界：自动区分显卡与主板通道，显卡风扇仅只读监测，不覆盖原生温控。")
            };
            for (int i = 0; i < rows.Length; i++)
            {
                int ry = infoY + 38 + i * 38;
                Dot(x + 28, ry + 13, 3.5f, i == 0 ? orange : teal);
                T(rows[i], x + 41, ry, w - 61, 13, i == 3 ? muted : ink);
            }
            Box(x + 20, BottomEdge - 72, w - 40, 48, soft, 10);
            IconAt("info", x + 34, BottomEdge - 57, 18, teal);
            T(L.T("点击「重命名」可修改名称；调速机箱或 CPU 风扇请在左侧选择主板通道。"), x + 60, BottomEdge - 72, w - 80, 13, muted, false, 0, 48);
        }

        void FanPage()
        {
            bool driver = FanHub.Driver;
            bool blocked = S.Conflict || !driver || engine.Fans.RestoreFailed || engine.Fans.GamePaused;
            string boardTitle = Host.DisplayBoard + (S.GpuName != "GPU" ? "  ·  " + S.GpuName.Replace("NVIDIA GeForce ", "GeForce ") : "");
            T(boardTitle, X + 123, 28, Content - 455, 14, muted);
            Button(L.T(engine.Fans.RestoreFailed ? "重试交还主板" : "全部交还主板"), RightEdge - 310, 22, 137, (engine.Fans.Active || engine.Fans.GamePaused || engine.Fans.RestoreFailed) ? new Action(() => { engine.Fans.Restore(); db.ClearEnabledFans(Host.Board); Reload(); }) : null);
            Action scan = null;
            if (!blocked && !engine.Fans.Active && !engine.Fans.Scanning) scan = Host.Admin ? new Action(engine.Scan) : Elevate;
            Button(L.T(Host.Admin ? "重新检测主板" : "管理员检测主板"), RightEdge - 162, 22, 162, scan, true);

            int left = Content * 42 / 100, x = X + left + 16, w = Content - left - 16, h = BottomEdge - BodyY;
            Card(X, BodyY, left, h); Card(x, BodyY, w, h);
            T(L.T("风扇通道"), X + 18, BodyY + 16, 136, 17, ink, true);
            if (fans.Length > 5)
            {
                Button("", X + 148, BodyY + 15, 28, fanSkip >= 5 ? new Action(() => fanSkip -= 5) : null, h: 28, icon: "left");
                Button("", X + 180, BodyY + 15, 28, fanSkip + 5 < fans.Length ? new Action(() => fanSkip += 5) : null, h: 28, icon: "right");
            }
            int boardSpin = fans.Count(c => !c.IsGpu && c.Rpm > 0), boardAll = fans.Count(c => !c.IsGpu), gpuAll = fans.Count(c => c.IsGpu);
            string summary = boardAll > 0 && gpuAll > 0 ? L.F("主板 {0}/{1} 路  ·  显卡 {2} 路", boardSpin, boardAll, gpuAll)
                : gpuAll > 0 ? L.F("显卡 {0} 路  ·  主板待检测", gpuAll)
                : L.F("{0} 路有效转速", boardSpin);
            T(summary, X + (fans.Length > 5 ? 212 : 154), BodyY + 16, left - (fans.Length > 5 ? 230 : 172), 13, teal, true, 2);
            Line(X + 18, BodyY + 58, X + left - 18, BodyY + 58, line);

            if (fans.Length == 0)
            {
                string reason = L.T(S.Conflict ? "检测到其他控扇程序" : O.IsLaptop && !driver ? "笔记本通常由 EC 控制散热" : !driver ? "未检测到 PawnIO" : !Host.Admin ? "需要管理员权限检测主板" : engine.Fans.Scanning ? "正在探测主板…" : O.IsLaptop ? "未检测到标准主板风扇接口" : "尚未发现风扇通道");
                string action = L.T(S.Conflict ? "请先退出 FanControl 或 SpeedFan。" : O.IsLaptop ? "多数笔记本不开放标准 Super I/O 调速，不影响能耗统计。" : !driver ? "仅检测和调节主板风扇需要 PawnIO（pawnio.eu）。" : !Host.Admin ? "在右上方授权后即可检测主板风扇。" : "请检查 BIOS 风扇设置，程序会自动重试。");
                int center = BodyY + 190;
                Dot(X + left / 2, center, 36, tint); IconAt("fan", X + left / 2 - 20, center - 20, 40, teal);
                T(reason, X + 14, center + 54, left - 28, 17, ink, true, 1);
                T(action, X + 10, center + 88, left - 20, 13, muted, false, 1);
                T(L.T(!driver ? "日常能耗统计无需安装驱动" : "检测不会自动接管风扇"), X + 12, center + 114, left - 24, 13, muted, false, 1);
            }

            int step = (h - 266) / 5;
            int shown = Math.Min(fans.Length, fanSkip + 5) - fanSkip;
            for (int i = fanSkip; i < Math.Min(fans.Length, fanSkip + 5); i++)
            {
                var c = fans[i]; int y = BodyY + 68 + (i - fanSkip) * step;
                bool on = c.Key == fanKey;
                int rowH = step - 7;
                if (on || Over(X + 12, y, left - 24, rowH)) Box(X + 12, y, left - 24, rowH, on ? tint : soft, 10);
                Color tagColor = c.IsGpu ? orange : teal;
                IconAt("fan", X + 23, y + rowH / 2 - 12, 24, c.IsGpu ? orange : (on ? teal : muted));
                Badge(c.SourceTag, X + 55, y + rowH / 2 - 23, 38, 20, tagColor, Alpha(tagColor, O.Dark ? 42 : 26));
                T(c.DisplayName, X + 99, y + rowH / 2 - 27, left - 224, 15, ink, true, 0, 28);
                string reading = c.IsGpu
                    ? (c.Rpm >= 0 ? $"{c.Rpm} RPM" : c.Percent >= 0 ? $"{c.Percent}%" : L.T("只读"))
                    : (c.Rpm >= 0 ? $"{c.Rpm} RPM" : L.T("无信号"));
                bool hasNum = c.Rpm >= 0 || (c.IsGpu && c.Percent >= 0);
                T(reading, X + left - 126, y + rowH / 2 - 27, 104, 15, on ? tagColor : ink, true, 2, 28, hasNum);

                string state = c.IsGpu
                    ? (c.Rpm == 0 && c.Percent <= 0 ? L.T("显卡自动 · 低温停转") : c.Percent >= 0 ? L.F("显卡自动 · {0}%", c.Percent) : L.T("显卡固件自动"))
                    : (c.Controlled ? (c.Target == 0 ? L.T("已停转 (目标 0%)") : L.F("接管中 · 目标 {0}%", c.Target)) : c.Rpm <= 0 && c.LastRpm > 0 ? L.F("上次 {0} RPM · {1}", c.LastRpm, c.Seen.ToString("HH:mm:ss")) :
                       c.Ready ? (c.FirmwareAuto ? L.T("主板自动") : $"PWM {c.Percent}%") : L.T("只读或未接入"));
                string prefix = c.HasCustomName ? c.Label + " · " : "";
                T(prefix + c.Chip + "  ·  " + state, X + 55, y + rowH / 2 + 2, left - 76, 12, c.Controlled ? teal : muted);
                string tip = (c.HasCustomName ? $"{c.DisplayName} ({c.Label})  ·  " : "") + $"{c.SourceTag}  ·  {c.Chip}  ·  {c.Key}";
                Hit(X + 12, y, left - 24, rowH, () => PickFan(c.Key), tip);
            }

            if (fans.Length > 0 && boardAll == 0 && shown < 4)
            {
                int ny = BodyY + 74 + shown * step;
                Box(X + 14, ny, left - 28, 72, soft, 10);
                string boardHintTitle = L.T(S.Conflict ? "主板风扇：检测到 FanControl / SpeedFan 冲突"
                    : !driver ? "主板风扇检测需另装 PawnIO（可选）"
                    : !Host.Admin ? "主板风扇：授权管理员权限后可检测与调速"
                    : "主板风扇：正在检测 Super I/O 通道…");
                T(boardHintTitle, X + 28, ny + 10, left - 56, 13, ink, true);
                T(L.T(!driver ? "能耗统计和显卡风扇监测无需安装驱动。" : "已自动识别显卡风扇，右上角可检测主板风扇。"), X + 28, ny + 36, left - 56, 12, muted);
            }

            int gameY = BottomEdge - 172;
            Box(X + 14, gameY, left - 28, 86, soft, 10);
            T(L.T("游戏 / 显卡高载策略"), X + 24, gameY + 9, 175, 13, ink, true, 0, 26);
            Button($"GPU ≥{O.GameGpuPct}% / {O.GameGpuWatts:0}W", X + left - 180, gameY + 9, 156, EditGameThreshold, h: 26);
            Segments(X + 24, gameY + 43, left - 48, 33, new[] { L.T("不自动交还"), L.T("交还主板"), L.T("退出后恢复") }, O.GameMode, i =>
            {
                var o = O.Copy(); o.GameMode = i; Save(o);
                if (i != 2 && engine.Fans.GamePaused) engine.Fans.Restore(L.T("已取消自动恢复，保持主板控制。"));
            });

            string note = !string.IsNullOrEmpty(fanMessage) ? fanMessage : L.T("自动区分主板与显卡风扇 · 仅主板确认通道可调速");
            Line(X + 18, BottomEdge - 76, X + left - 18, BottomEdge - 76, line);
            T(note, X + 18, BottomEdge - 68, left - 36, 13, engine.Fans.GamePaused ? blue : teal, true); Hit(X + 18, BottomEdge - 68, left - 36, 26, null, note);
            T(L.T("检测到全屏 3D 游戏或显卡高载时按上方策略自动交还主板。"), X + 18, BottomEdge - 42, left - 36, 13, muted);

            var channel = fans.FirstOrDefault(c => c.Key == fanKey);
            if (channel != null)
            {
                Color badgeColor = channel.IsGpu ? orange : teal;
                Badge(channel.SourceTag, x + 20, BodyY + 19, 40, 22, badgeColor, Alpha(badgeColor, O.Dark ? 42 : 26));
                string headerTitle = channel.HasCustomName ? $"{channel.DisplayName}  ({channel.Label})" : channel.DisplayName;
                T(headerTitle, x + 68, BodyY + 15, w - 384, 16, ink, true, 0, 30);
                Button(L.T("重命名"), x + w - 308, BodyY + 15, 92, () => RenameFanDialog(channel), h: 30, icon: "edit");
                T($"CPU {Temp(S.CpuTemp)}   GPU {Temp(S.GpuTemp)}", x + w - 208, BodyY + 17, 188, 13, muted, false, 2);
            }
            else
            {
                T(L.T("调速方案预览"), x + 19, BodyY + 16, w - 242, 17, ink, true);
                T($"CPU {Temp(S.CpuTemp)}    GPU {Temp(S.GpuTemp)}", x + w - 241, BodyY + 16, 220, 14, muted, false, 2);
            }

            if (channel != null && channel.IsGpu)
            {
                GpuFanDetail(channel, x, w);
                return;
            }

            Segments(x + 20, BodyY + 66, 180, 36, new[] { L.T("温控曲线"), L.T("固定比例") }, draft.Manual ? 1 : 0, i => draft.Manual = i == 1);
            int pw = (w - 230 - 18) / 4, px0 = x + 210;
            if (draft.Manual)
            {
                Button(L.T("停转 0%"), px0, BodyY + 66, pw, () => { draft.Manual = true; draft.Fixed = 0; });
                Button(L.T("静音 25%"), px0 + pw + 6, BodyY + 66, pw, () => { draft.Manual = true; draft.Fixed = 25; });
                Button(L.T("均衡 45%"), px0 + (pw + 6) * 2, BodyY + 66, pw, () => { draft.Manual = true; draft.Fixed = 45; });
                Button(L.T("全速"), px0 + (pw + 6) * 3, BodyY + 66, pw, () => { draft.Manual = true; draft.Fixed = 100; });
            }
            else
            {
                Button(L.T("低温停转"), px0, BodyY + 66, pw, () => draft = new FanPlan { T1 = 55, Low = 0, T2 = 68, Mid = 35, T3 = 82, High = 68, T4 = 92, Top = 100 });
                Button(L.T("静音"), px0 + pw + 6, BodyY + 66, pw, () => draft = new FanPlan { T1 = 52, Low = 22, T2 = 68, Mid = 42, T3 = 82, High = 68, T4 = 92, Top = 100 });
                Button(L.T("均衡"), px0 + (pw + 6) * 2, BodyY + 66, pw, () => draft = new FanPlan());
                Button(L.T("强冷"), px0 + (pw + 6) * 3, BodyY + 66, pw, () => draft = new FanPlan { T1 = 45, Low = 50, T2 = 62, Mid = 72, T3 = 76, High = 90, T4 = 86, Top = 100 });
            }
            int bottom = BottomEdge - 228;
            T(L.T(draft.Manual ? "上下调转速，左右拖橙色圆点调高温保护阈值" : "自由拖动圆点：左右调触发温度，上下调占空比"), x + 21, BodyY + 124, w - 252, 13, muted);
            double temp = Math.Max(S.CpuTemp, S.GpuTemp);
            string previewDuty = draft.Target(temp) == 0 ? L.T("0% (停转)") : $"{draft.Target(temp)}%";
            T(S.CpuTemp > 0 ? L.F("当前 {0} °C   ·   预览 {1}", temp.ToString("0"), previewDuty) : L.T("未读取 CPU 温度"), x + w - 246, BodyY + 124, 226, 13, teal, true, 2);
            FanGraph(x, BodyY + 164, w, bottom - BodyY - 164);
            int dx = (w - 35) / 4;
            if (draft.Manual)
            {
                int half = (w - 48) / 2;
                string fixedLabel = draft.Fixed == 0 ? L.T("占空比  0%（停转）") : L.F("目标占空比  {0}%", draft.Fixed);
                Button(fixedLabel, x + 20, bottom, half, () => Edit(L.T("目标占空比 %（0 为停转）"), draft.Fixed, 0, 100, 0, v => draft.Fixed = (int)v));
                Button(L.F("高温保护阈值  {0} °C", draft.Limit), x + 28 + half, bottom, half, () => Edit(L.T("高温保护温度 °C（达到后满速）"), draft.Limit, 65, FanPlan.EmergencyTemp, 0, v => draft.Limit = (int)v));
            }
            else
            {
                Button($"{draft.T1}°   {draft.Low}%", x + 20, bottom, dx - 6, () =>
                    EditPoint(L.T("节点 1（低温起点）"), draft.T1, FanPlan.MinTemp, draft.T2 - 2, draft.Low, 0, draft.Mid, (t, d) => { draft.T1 = t; draft.Low = d; }));
                Button($"{draft.T2}°   {draft.Mid}%", x + 20 + dx, bottom, dx - 6, () =>
                    EditPoint(L.T("节点 2（中载节点）"), draft.T2, draft.T1 + 2, draft.T3 - 2, draft.Mid, draft.Low, draft.High, (t, d) => { draft.T2 = t; draft.Mid = d; }));
                Button($"{draft.T3}°   {draft.High}%", x + 20 + 2 * dx, bottom, dx - 6, () =>
                    EditPoint(L.T("节点 3（高载节点）"), draft.T3, draft.T2 + 2, draft.T4 - 2, draft.High, draft.Mid, draft.Top, (t, d) => { draft.T3 = t; draft.High = d; }));
                Button($"{draft.T4}°   {draft.Top}%", x + 20 + 3 * dx, bottom, dx - 6, () =>
                    EditPoint(L.T("节点 4（高温上限）"), draft.T4, draft.T3 + 2, FanPlan.MaxTemp, draft.Top, draft.High, 100, (t, d) => { draft.T4 = t; draft.Top = d; }));
            }
            T(L.T("跟随 CPU 与 GPU 的较高温度，降速延迟 15 秒；点击上方节点可精确输入数值。"), x + 20, bottom + 53, w - 37, 13, muted);
            T(L.F("支持 30–{0} °C 与 0%–100% 设定（{1} °C 极限满速保护），请勿将水泵设为停转。", FanPlan.MaxTemp, FanPlan.EmergencyTemp), x + 20, bottom + 78, w - 37, 13, muted);
            string hint = L.T(channel == null ? "预览不会写入硬件。" : !channel.Ready ? "需要有效转速和可调主板通道。" : S.CpuTemp <= 0 ? "未读到 CPU 温度，暂不可调速。" : channel.FirmwareAuto ? "自动模式下 PWM 不可见，接管后核对。" : "确认应用后生效。");
            if (channel != null && !S.GpuFeedbackOk) hint = L.T("缺少独显功耗或温度读数，保持主板控制。");
            int toggleW = 166, toggleX = x + w - 20 - toggleW, toggleY = bottom + 106;
            T(hint, x + 20, bottom + 110, toggleX - x - 28, 14, teal, true);
            if (Over(toggleX, toggleY, toggleW, 30)) Box(toggleX, toggleY, toggleW, 30, soft, 8);
            T(L.T("启动自动应用"), toggleX + 6, toggleY, toggleW - 56, 13, ink, false, 2, 30);
            Box(toggleX + toggleW - 44, toggleY + 4, 38, 22, O.AutoApplyFans ? teal : muted, 11);
            Dot(toggleX + toggleW - (O.AutoApplyFans ? 16 : 33), toggleY + 15, 8, Color.White);
            Hit(toggleX, toggleY, toggleW, 30, () =>
            {
                var o = O.Copy(); o.AutoApplyFans = !o.AutoApplyFans; Save(o);
                if (o.Auto && Host.Admin) Startup.Set(true, Application.ExecutablePath, o.AutoApplyFans && db.HasEnabledFans(Host.Board));
            }, L.T("开机或打开软件时自动应用上次接管的风扇方案（开启登录后静默启动可免 UAC 弹窗）"));
            bool ready = channel?.Ready == true && S.CpuTemp > 0 && !blocked && Host.Admin && S.GpuFeedbackOk;
            Button(L.T("应用到所选主板通道"), x + 20, BottomEdge - 69, w - 40, ready ? new Action(() => ApplyPlan(channel)) : null, true, 46);
        }
    }
}
