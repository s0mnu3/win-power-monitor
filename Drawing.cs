using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WattTray
{
    sealed partial class Dashboard
    {
        Color bg, panel, soft, ink, muted, line, tint, teal, blue, orange, purple, accent;
        static Color C(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        static Color Alpha(Color c, int a) => Color.FromArgb(a, c);
        void Theme()
        {
            bool d = O.Dark;
            bg = C(d ? 0x10161C : 0xF3F6F8); panel = C(d ? 0x1A222B : 0xFFFFFF);
            ink = C(d ? 0xEDF4F8 : 0x182635); muted = C(d ? 0xA1B2C3 : 0x617388);
            soft = C(d ? 0x232F3B : 0xF1F5F8); line = C(d ? 0x2C3A47 : 0xE1E8ED);
            tint = C(d ? 0x153E3B : 0xE0F5EF); teal = C(d ? 0x50DEC4 : 0x007B67);
            accent = C(d ? 0x33D0B3 : 0x059D83); blue = C(d ? 0x7EA7FF : 0x4975ED);
            orange = C(d ? 0xFDB76E : 0xED8C34); purple = C(d ? 0xB6A0FD : 0x9276DD);
            BackColor = bg; search.BackColor = panel; search.ForeColor = ink;
            int value = d ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref value, sizeof(int));
        }
        static GraphicsPath Rounded(int x, int y, int w, int h, int radius)
        {
            int d = Math.Min(radius * 2, Math.Min(w, h));
            var path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure(); return path;
        }
        void Box(int x, int y, int w, int h, Color color, int r = 0)
        {
            if (w <= 0 || h <= 0) return;
            using (var b = new SolidBrush(color))
            {
                if (r == 0) g.FillRectangle(b, x, y, w, h);
                else using (var path = Rounded(x, y, w, h, r)) g.FillPath(b, path);
            }
        }
        void Dot(float x, float y, float r, Color color)
        {
            using (var b = new SolidBrush(color)) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
        }
        void Line(float x, float y, float u, float v, Color c, float width = 1, bool dash = false)
        {
            using (var p = new Pen(c, width))
            {
                if (dash) p.DashPattern = new float[] { 4, 4 };
                g.DrawLine(p, x, y, u, v);
            }
        }
        void Card(int x, int y, int w, int h)
        {
            Box(x, y + 2, w, h, Alpha(Color.Black, O.Dark ? 16 : 5), 16);
            Box(x, y, w, h, line, 16); Box(x + 1, y + 1, w - 2, h - 2, panel, 15);
        }
        Font Face(int size, bool bold, bool numeric)
        {
            int id = size + (bold ? 100 : 0) + (numeric ? 200 : 0);
            if (!fonts.TryGetValue(id, out var f))
                fonts[id] = f = new Font(numeric ? "Segoe UI" : "Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }
        void T(string text, int x, int y, int w, int size = 14, Color color = default, bool bold = false, int align = 0, int height = 26, bool numeric = false)
        {
            if (w < 1 || string.IsNullOrEmpty(text)) return;
            using (var b = new SolidBrush(color.IsEmpty ? ink : color))
            using (var format = new StringFormat { Alignment = (StringAlignment)align, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, Face(size, bold, numeric), b, new RectangleF(x, y, w, height), format);
        }
        void Figure(string value, string unit, int x, int y, int w, int size, Color c, Color sub)
        {
            int used = (int)Math.Ceiling(g.MeasureString(value, Face(size, true, true), 1000, StringFormat.GenericTypographic).Width);
            T(value, x - 3, y, w, size, c, true, 0, size + 15, true);
            if (value != "—") T(unit, x + used + 7, y + size - 13, w - used - 7, 16, sub, true, 0, 23, true);
        }
        void Hit(int x, int y, int w, int h, Action act = null, string tip = null) => hits.Add((new Rectangle(x, y, w, h), act, tip));
        bool Over(int x, int y, int w, int h) => new Rectangle(x, y, w, h).Contains(mouse);
        void Tip(string text)
        {
            int width = Math.Min(Content - 12, (int)Math.Ceiling(g.MeasureString(text, Face(13, false, false)).Width) + 26);
            int x = Math.Max(6, Math.Min(mouse.X - width / 2, W - width - 8));
            int y = mouse.Y < 51 ? mouse.Y + 24 : mouse.Y - 47;
            Box(x, y, width, 35, ink, 8); T(text, x + 6, y, width - 12, 13, panel, false, 1, 35);
        }
        void Button(string label, int x, int y, int w, Action action, bool primary = false, int h = 36, string icon = null)
        {
            bool hover = Over(x, y, w, h) && action != null;
            Color c = action == null ? muted : primary ? (O.Dark ? bg : Color.White) : hover ? teal : ink;
            if (action == null) Box(x, y, w, h, soft, 9);
            else if (primary) Box(x, y, w, h, hover ? accent : teal, 9);
            else
            {
                Box(x, y, w, h, hover ? teal : line, 9);
                Box(x + 1, y + 1, w - 2, h - 2, hover ? tint : panel, 8);
            }
            if (icon != null) IconAt(icon, x + (label == "" ? (w - 17) / 2 : 13), y + (h - 17) / 2, 17, c);
            int pad = icon != null ? 22 : 0;
            T(label, x + pad, y, w - pad, 14, c, primary, 1, h);
            if (action != null) Hit(x, y, w, h, action);
        }
        void Segments(int x, int y, int w, int h, string[] labels, int selectedIndex, Action<int> choose)
        {
            Box(x, y, w, h, O.Dark ? C(0x101820) : C(0xE7EDF1), 10);
            int n = labels.Length;
            for (int i = 0; i < n; i++)
            {
                int id = i, left = x + 3 + i * (w - 6) / n, width = x + 3 + (i + 1) * (w - 6) / n - left;
                bool on = i == selectedIndex;
                if (on)
                {
                    Box(left, y + 4, width, h - 6, Alpha(Color.Black, 20), 7);
                    Box(left, y + 3, width, h - 6, O.Dark ? C(0x2B3D49) : panel, 7);
                }
                T(labels[i], left, y, width, 13, on ? teal : Over(left, y, width, h) ? ink : muted, on, 1, h);
                Hit(left, y, width, h, () => choose(id));
            }
        }
        void Badge(string text, int x, int y, int w, int h, Color fg, Color back)
        {
            Box(x, y, w, h, back, 6);
            T(text, x, y, w, 11, fg, true, 1, h);
        }
        void Key(string text, int x, int y, Color color, int w = 100)
        {
            Dot(x + 5, y + 13, 4.5f, color); T(text, x + 15, y, w, 13, muted);
        }
        void Empty(string message, int x, int y, int w) => T(message, x, y, w, 14, muted, false, 1);
        static string Energy(double wh) => wh >= 1000 ? $"{wh / 1000:0.000} kWh" : $"{wh:0.00} Wh";
        static string Power(double w) => w > 0 ? $"{w:0.0} W" : "—";
        static string Temp(double t) => t > 0 ? $"{t:0} °C" : "—";
        static string Duration(double s) => s >= 3600 ? $"{(int)(s / 3600)} 小时 {(int)(s % 3600 / 60)} 分" : s >= 60 ? $"{(int)(s / 60)} 分 {(int)(s % 60)} 秒" : $"{s:0} 秒";
        string Cost(double wh)
        {
            double cost = wh * O.Rate / 1000;
            return cost > 0 && cost < .001 ? "< ¥ 0.001" : "¥ " + cost.ToString("0.000");
        }
        // A single vector set so icons stay sharp across per-monitor scaling factors.
        void IconAt(string name, int x, int y, int size, Color color)
        {
            var state = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size / 24f, size / 24f);
            using (var p = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var b = new SolidBrush(color))
            {
                void L(float x1, float y1, float x2, float y2) => g.DrawLine(p, x1, y1, x2, y2);
                void R(int x0, int y0, int w, int h, int r) { using (var path = Rounded(x0, y0, w, h, r)) g.DrawPath(p, path); }
                void Circle(float cx, float cy, float radius) => g.DrawEllipse(p, cx - radius, cy - radius, radius * 2, radius * 2);
                switch (name)
                {
                    case "bolt": g.FillPolygon(b, new[] { new Point(14, 1), new Point(4, 14), new Point(11, 14), new Point(9, 23), new Point(21, 10), new Point(13, 10) }); break;
                    case "pulse": L(1, 12, 6, 12); L(6, 12, 10, 3); L(10, 3, 14, 21); L(14, 21, 18, 12); L(18, 12, 23, 12); break;
                    case "calendar": R(3, 5, 18, 16, 3); L(7, 3, 7, 7); L(17, 3, 17, 7); L(3, 10, 21, 10); L(7, 14, 8, 14); L(12, 14, 13, 14); L(7, 17, 8, 17); break;
                    case "apps": R(3, 3, 7, 7, 2); R(14, 3, 7, 7, 2); R(3, 14, 7, 7, 2); R(14, 14, 7, 7, 2); break;
                    case "fan":
                        g.TranslateTransform(12, 12); Circle(0, 0, 2);
                        for (int i = 0; i < 3; i++)
                        {
                            g.DrawBezier(p, -1, -2, -2, -10, 3, -12, 7, -8);
                            g.DrawBezier(p, 7, -8, 10, -4, 3, -5, 2, 0); g.RotateTransform(120);
                        }
                        break;
                    case "settings":
                        g.TranslateTransform(12, 12); Circle(0, 0, 3.2f);
                        var nodes = new PointF[32];
                        for (int i = 0; i < 32; i++)
                        {
                            double a = (i - 0.5) * Math.PI / 16, r = i % 4 < 2 ? 10.3 : 8.2;
                            nodes[i] = new PointF((float)(Math.Cos(a) * r), (float)(Math.Sin(a) * r));
                        }
                        g.DrawPolygon(p, nodes); break;
                    case "moon": g.DrawBezier(p, 10, 3, -2, 6, 4, 26, 17, 20); g.DrawBezier(p, 17, 20, 19, 19, 21, 17, 21, 15); g.DrawBezier(p, 21, 15, 12, 18, 6, 10, 10, 3); break;
                    case "sun": g.TranslateTransform(12, 12); Circle(0, 0, 5); for (int i = 0; i < 8; i++) { L(8, 0, 10, 0); g.RotateTransform(45); } break;
                    case "cpu":
                        R(5, 5, 14, 14, 2); R(9, 9, 6, 6, 1);
                        for (int i = 8; i <= 16; i += 4) { L(i, 2, i, 5); L(i, 19, i, 22); L(2, i, 5, i); L(19, i, 22, i); }
                        break;
                    case "gpu": R(3, 6, 19, 12, 2); Circle(15.5f, 12, 3); L(6, 10, 8, 10); L(6, 14, 8, 14); L(1, 3, 3, 3); L(3, 3, 3, 20); L(7, 20, 13, 20); break;
                    case "plug": L(8, 2, 8, 7); L(16, 2, 16, 7); L(4, 7, 20, 7); L(6, 7, 6, 12); L(18, 7, 18, 12); g.DrawArc(p, 6, 6, 12, 12, 0, 180); L(12, 18, 12, 22); break;
                    case "export": L(12, 2, 12, 15); L(7, 10, 12, 15); L(12, 15, 17, 10); L(4, 15, 4, 20); L(4, 20, 20, 20); L(20, 15, 20, 20); break;
                    case "search": Circle(10, 10, 7); L(15, 15, 21, 21); break;
                    case "close": L(6, 6, 18, 18); L(18, 6, 6, 18); break;
                    case "left": L(14, 6, 8, 12); L(8, 12, 14, 18); break;
                    case "right": L(10, 6, 16, 12); L(16, 12, 10, 18); break;
                    case "lock": R(5, 10, 14, 11, 2); g.DrawArc(p, 8, 3, 8, 9, 180, 180); L(8, 7, 8, 10); L(16, 7, 16, 10); L(12, 14, 12, 17); break;
                    case "info": Circle(12, 12, 9); L(12, 11, 12, 16); L(12, 7, 12, 7.5f); break;
                    case "board": R(3, 3, 18, 18, 3); R(6, 6, 7, 7, 1); L(17, 7, 17, 13); L(6, 17, 17, 17); break;
                    case "folder": L(2, 6, 2, 19); L(2, 19, 22, 19); L(22, 19, 22, 8); L(22, 8, 11, 8); L(11, 8, 9, 5); L(9, 5, 2, 5); break;
                    case "power": g.DrawArc(p, 3, 4, 18, 18, -55, 290); L(12, 2, 12, 12); break;
                    case "up": L(6, 15, 12, 9); L(12, 9, 18, 15); break;
                    case "down": L(6, 9, 12, 15); L(12, 15, 18, 9); break;
                    case "edit": g.DrawPolygon(p, new[] { new PointF(4, 20), new PointF(4.8f, 15.5f), new PointF(16.2f, 4.1f), new PointF(19.9f, 7.8f), new PointF(8.5f, 19.2f) }); L(13.8f, 6.5f, 17.5f, 10.2f); break;
                }
            }
            g.Restore(state);
        }
    }
}
