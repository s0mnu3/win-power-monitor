using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WattTray
{
    sealed partial class Dashboard : Form
    {
        const int BaseWidth = 1220, BaseHeight = 790, Nav = 180, X = 206, BodyY = 80;
        int W = BaseWidth, H = BaseHeight;
        int RightEdge => W - 26;
        int Content => RightEdge - X;
        int BottomEdge => H - 24;
        float scale = 1;
        bool sized;
        readonly Engine engine;
        readonly History db;
        readonly Action quit;
        readonly TextBox search = new TextBox();
        readonly DateTimePicker picker = new DateTimePicker();
        Font inputFont;
        readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
        readonly List<(Rectangle bounds, Action action, string tip)> hits = new List<(Rectangle, Action, string)>();
        Graphics g;
        Point mouse = new Point(-1, -1);
        int page, period, rankMode, skip, fanSkip;
        string selected = "", fanKey = "";
        FanPlan draft = new FanPlan();
        DateTime day = DateTime.Today;
        DateTime Monday => DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
        DateTime WeekStart => period == 2 ? Monday : DateTime.Today.AddDays(-6);
        Total[] hours, days, month, trend;
        List<Sample> wave = new List<Sample>();
        KeyValuePair<string, Share>[] ranking;
        Channel[] fans = Array.Empty<Channel>();
        string fanMessage;
        Options O => engine.Settings;
        Sample S => engine.Latest;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attr, ref int value, int size);
        static readonly string[] Pages = { "能耗概览", "历史日历", "软件排行", "风扇散热", "设置" };
        public Dashboard(Engine engine, Icon icon, Action quit)
        {
            this.engine = engine; this.quit = quit;
            db = new History(engine.Path);
            L.Apply(O.Language);
            Text = L.T("WattTray  ·  能耗与散热"); Icon = icon;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true; KeyPreview = true; ResizeRedraw = true;
            search.Visible = false; search.BorderStyle = BorderStyle.None;
            search.AccessibleName = L.T("按进程名搜索");
            search.TextChanged += (s, a) => { skip = 0; selected = ""; Reload(); };
            search.GotFocus += (s, a) => Invalidate(); search.LostFocus += (s, a) => Invalidate();
            picker.Format = DateTimePickerFormat.Custom; picker.CustomFormat = L.DatePickerFormat;
            picker.AccessibleName = L.T("选择日期");
            picker.MaxDate = DateTime.Today; picker.Visible = false;
            picker.ValueChanged += (s, a) => { day = picker.Value.Date; if (page == 1) Reload(); };
            Controls.Add(search); Controls.Add(picker);
            SetSize(true); CenterToScreen();
            DpiChanged += (s, e) => BeginInvoke(new Action(() => SetSize(false)));
            Theme();
            Navigate(0);
        }
        void SetSize(bool initial)
        {
            var area = Screen.FromControl(this).WorkingArea;
            var dpi = DeviceDpi / 96f;
            float fit = Math.Min(dpi, Math.Min((area.Height - 65 * dpi) / BaseHeight, (area.Width - 30 * dpi) / BaseWidth));
            MinimumSize = SizeFromClientSize(new Size((int)(960 * fit), (int)(640 * fit)));
            if (initial) ClientSize = new Size((int)(BaseWidth * fit), (int)(BaseHeight * fit));
            sized = true;
            SizeContent();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (sized && WindowState != FormWindowState.Minimized) SizeContent();
        }
        void SizeContent()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            scale = Math.Min(DeviceDpi / 96f, Math.Min(ClientSize.Width / (float)BaseWidth, ClientSize.Height / (float)BaseHeight));
            W = (int)Math.Round(ClientSize.Width / scale); H = (int)Math.Round(ClientSize.Height / scale);
            if (inputFont == null || Math.Abs(inputFont.Size - 14 * scale) > .01)
            {
                var old = inputFont;
                inputFont = new Font(L.FontFamily, 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                search.Font = picker.Font = inputFont;
                old?.Dispose();
            }
            int Px(int i) => (int)Math.Round(i * scale);
            search.SetBounds(Px(RightEdge - 200), Px(40) - search.PreferredHeight / 2, Px(164), search.PreferredHeight);
            picker.SetBounds(Px(RightEdge - 172), Px(40) - picker.PreferredHeight / 2, Px(172), picker.PreferredHeight);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                db.Dispose();
                foreach (var f in fonts.Values) f.Dispose();
                fonts.Clear(); inputFont?.Dispose();
            }
            base.Dispose(disposing);
        }
        public void Navigate(int i)
        {
            page = i; supplyDraft = null;
            search.Visible = i == 2; picker.Visible = i == 1;
            if (i == 1) { picker.MaxDate = DateTime.Today; picker.Value = day; }
            if (i == 3 && Host.Admin && !S.Conflict && FanHub.Driver && !fans.Any(c => !c.IsGpu) && !engine.Fans.Active) engine.Scan();
            Reload();
        }
        public void Reload()
        {
            if (IsDisposed) return;
            var today = DateTime.Today;
            switch (page)
            {
                case 0:
                    hours = db.Range(today, 1, true);
                    days = db.Range(WeekStart, 7);
                    wave = db.Recent();
                    break;
                case 1:
                    picker.MaxDate = today;
                    hours = db.Range(day, 1, true);
                    month = db.Range(new DateTime(day.Year, day.Month, 1), DateTime.DaysInMonth(day.Year, day.Month));
                    break;
                case 2:
                    ReadApps(today);
                    break;
                case 3:
                    fans = engine.Fans.Snapshot(out fanMessage);
                    ApplyFanNames(fans);
                    if (!fans.Any(c => c.Key == fanKey))
                        PickFan(fans.FirstOrDefault(c => !c.IsGpu && c.Rpm > 0)?.Key ?? fans.FirstOrDefault(c => !c.IsGpu)?.Key ?? fans.FirstOrDefault()?.Key ?? "");
                    fanSkip = Math.Min(fanSkip, Math.Max(0, fans.Length - 1) / 5 * 5);
                    break;
            }
            Invalidate();
        }
        void ApplyLanguage()
        {
            foreach (var f in fonts.Values) f.Dispose();
            fonts.Clear();
            inputFont?.Dispose(); inputFont = null;
            Text = L.T("WattTray  ·  能耗与散热");
            search.AccessibleName = L.T("按进程名搜索");
            picker.AccessibleName = L.T("选择日期");
            picker.CustomFormat = L.DatePickerFormat;
            SizeContent();
        }
        void Save(Options o)
        {
            bool recolor = o.Dark != O.Dark;
            var prevLocale = L.Current;
            L.Apply(o.Language);
            bool relang = prevLocale != L.Current;
            bool resample = relang || o.IsLaptop != O.IsLaptop || o.Other != O.Other || o.Apps != O.Apps || Math.Abs(o.Rate - O.Rate) > 1e-9;
            db.Save(o); engine.Settings = o;
            if (relang) ApplyLanguage();
            if (resample) engine.SampleSoon();
            if (recolor) Theme();
            Reload();
        }
        void FlipTheme() { var o = O.Copy(); o.Dark = !o.Dark; Save(o); }
        void Basis(int x)
        {
            Segments(x, 22, 178, 36, new[] { L.T("整机"), L.T("墙插估算") }, O.Wall ? 1 : 0, i =>
            {
                var o = O.Copy(); o.Wall = i == 1; Save(o);
            });
        }
        void Sidebar()
        {
            Box(0, 0, Nav, H, panel); Line(Nav, 0, Nav, H, line);
            Box(22, 24, 34, 34, C(0x008A73), 11);
            IconAt("bolt", 28, 29, 23, Color.White);
            T("WattTray", 63, 16, 112, 22, ink, true, 0, 28, true);
            T(Program.VersionTag, 63, 42, 100, 12, muted, false, 0, 18, true);
            void Link(int index, int y, string icon)
            {
                bool on = index == page;
                if (on || Over(14, y, 152, 44)) Box(14, y, 152, 44, on ? tint : soft, 10);
                IconAt(icon, 30, y + 12, 20, on ? teal : muted);
                T(L.T(Pages[index]), 61, y, 100, 15, on ? teal : ink, on, 0, 44);
                if (index == 3 && engine.Fans.Active) Dot(149, y + 22, 4, teal);
                Hit(14, y, 152, 44, () => Navigate(index));
            }
            Link(0, 92, "pulse"); Link(1, 144, "calendar"); Link(2, 196, "apps"); Link(3, 248, "fan");
            Link(4, H - 205, "settings");
            if (Over(14, H - 155, 152, 44)) Box(14, H - 155, 152, 44, soft, 10);
            IconAt(O.Dark ? "sun" : "moon", 30, H - 143, 20, muted);
            T(L.T(O.Dark ? "浅色模式" : "深色模式"), 61, H - 155, 100, 15, ink, false, 0, 44);
            Hit(14, H - 155, 152, 44, FlipTheme);
            Line(23, H - 95, 157, H - 95, line);
            bool error = engine.Error != "", active = engine.Fans.Active, paused = engine.Fans.GamePaused;
            bool failed = engine.Fans.RestoreFailed;
            var status = error || failed ? orange : paused ? blue : teal;
            Dot(31, H - 63, 8, Alpha(status, 28)); Dot(31, H - 63, 4, status);
            T(failed ? L.T("交还主板失败") : error ? L.T("采集重试中") : active ? L.T("调速中 · 2 秒") : paused ? L.T("游戏交还主板") : L.F("采集中 · {0} 秒", engine.Interval), 46, H - 76, 125, 14, status, true);
            T(L.F("更新于 {0}", S.At.LocalDateTime.ToString("HH:mm:ss")), 23, H - 50, 148, 13, muted);
            if (failed) Hit(14, H - 92, 150, 87, () => Navigate(3), engine.Fans.Message);
            else if (error) Hit(14, H - 92, 150, 87, null, engine.Error);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!sized || hours == null) return;
            g = e.Graphics; g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            hits.Clear(); g.Clear(bg); Sidebar();
            T(L.T(Pages[page]), X - 2, 17, 200, 25, ink, true, 0, 46);
            switch (page)
            {
                case 0: Overview(); break;
                case 1: Calendar(); break;
                case 2: Apps(); break;
                case 3: FanPage(); break;
                case 4: SettingsPage(); break;
            }
            if (supplyDraft != null) SupplyPanel();
            var hit = At(mouse);
            if (!string.IsNullOrEmpty(hit.tip)) Tip(hit.tip);
            if (engine.Error != "")
            {
                Box(X, H - 60, Content, 36, ink, 8);
                T(L.F("采集异常，正在重试。{0}", engine.Error), X + 14, H - 60, Content - 28, 14, panel, false, 0, 36);
            }
            int grab = dragPoint >= 0 ? dragPoint : GrabPoint(mouse);
            Cursor = grab >= 0 ? (draft.Manual && grab == 0 ? Cursors.SizeNS : Cursors.SizeAll) : hit.action == null ? Cursors.Default : Cursors.Hand;
        }
        (Rectangle bounds, Action action, string tip) At(Point at)
        {
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].bounds.Contains(at)) return hits[i];
            return default;
        }
        Point Logical(MouseEventArgs e) => new Point((int)(e.X / scale), (int)(e.Y / scale));
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var old = At(mouse);
            mouse = Logical(e);
            if (dragPoint >= 0) { MoveHandle(mouse); return; }
            if (old.bounds != At(mouse).bounds) Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (dragPoint < 0) { mouse = new Point(-1, -1); Invalidate(); }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            mouse = Logical(e);
            if (search.Focused || picker.Focused) ActiveControl = null;
            dragPoint = GrabPoint(mouse);
            if (dragPoint >= 0) Capture = true;
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) dragPoint = -1;
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || dragPoint >= 0) return;
            At(Logical(e)).action?.Invoke(); Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (page == 2) PageApps(e.Delta < 0 ? 1 : -1);
            else if (page == 3 && fans.Length > 5) { fanSkip = Math.Max(0, Math.Min((fans.Length - 1) / 5 * 5, fanSkip + (e.Delta < 0 ? 5 : -5))); Invalidate(); }
            else base.OnMouseWheel(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (supplyDraft != null)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) CloseSupply(e.KeyCode == Keys.Enter);
                e.SuppressKeyPress = true; return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                if (search.Focused && search.TextLength > 0) search.Clear(); else Close();
                e.SuppressKeyPress = true; return;
            }
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D5)
            {
                Navigate(e.KeyCode - Keys.D1); e.SuppressKeyPress = true;
            }
            if (e.Control && e.KeyCode == Keys.F) { Navigate(2); search.Focus(); search.SelectAll(); e.SuppressKeyPress = true; }
            if (page == 2 && (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.PageUp)) PageApps(e.KeyCode == Keys.PageDown ? 1 : -1);
            base.OnKeyDown(e);
        }
    }
}


