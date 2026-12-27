using System;
using System.Drawing;
using System.Linq;

namespace WattTray
{
    sealed partial class Dashboard
    {
        Options supplyDraft;
        void OpenSupply() { supplyDraft = O.Copy(); Invalidate(); }
        void CloseSupply(bool save)
        {
            var draft = supplyDraft;
            supplyDraft = null;
            if (save && draft != null) { Save(draft); EventLog.Note($"切换电源配置 {draft.Rated} W {draft.Level} {draft.Volts} V"); }
            Invalidate();
        }
        void SupplyPanel()
        {
            var o = supplyDraft;
            int x = (W - 702) / 2, y = (H - 586) / 2;
            hits.Clear();
            Box(0, 0, W, H, Alpha(C(0x071826), 130));
            Card(x, y, 702, 586);
            T("电源规格", x + 23, y + 14, 246, 21, ink, true, 0, 40);
            Button("", x + 644, y + 16, 35, () => CloseSupply(false), h: 34, icon: "close");
            T("额定输出", x + 23, y + 66, 180, 15, ink, true);
            T("可自定义 300 至 2500 W", x + 317, y + 66, 360, 13, muted, false, 2);
            for (int i = 0; i < Supply.Presets.Length; i++)
            {
                int watts = Supply.Presets[i], cx = x + 24 + i % 6 * 110, cy = y + 101 + i / 6 * 40;
                bool active = o.Rated == watts;
                if (active)
                {
                    Box(cx, cy, 103, 34, teal, 9);
                    T(watts + " W", cx, cy, 103, 14, O.Dark ? bg : panel, true, 1, 34);
                }
                else Button(watts + " W", cx, cy, 103, () => o.Rated = watts, h: 34);
            }
            bool custom = !Supply.Presets.Contains((int)o.Rated);
            Button(custom ? $"自定义 {o.Rated:0} W" : "自定义瓦数", x + 24, y + 221, 164, () =>
                Edit("电源额定输出 (W)", o.Rated, 300, 2500, 0, v => o.Rated = v), custom, 34);
            T("市电电压", x + 352, y + 225, 110, 14, muted, false, 2);
            Segments(x + 474, y + 221, 203, 34, new[] { "230 V", "115 V" }, o.Use115 ? 1 : 0, i => o.Use115 = i == 1);
            T("80 PLUS 效率等级", x + 23, y + 273, 450, 15, ink, true);
            Segments(x + 24, y + 308, 653, 39, Supply.Grades, o.Grade, i => o.Grade = i);
            Box(x + 24, y + 365, 653, 131, soft, 12);
            T($"{o.Rated:0} W  ·  {o.Level}  ·  {o.Volts} V", x + 39, y + 376, 300, 15, teal, true);
            T("按负载率估算转换效率", x + 351, y + 376, 308, 13, muted, false, 2);
            int[] loads = { 5, 10, 20, 50, 75, 100 };
            for (int i = 0; i < loads.Length; i++)
            {
                double dc = o.Rated * loads[i] / 100;
                int ix = x + 28 + i * 107;
                if (i != 0) Line(ix, y + 417, ix, y + 477, line);
                T(loads[i] + "% 负载", ix, y + 413, 107, 13, muted, false, 1);
                T($"{dc / o.Input(dc) * 100:0.0}%", ix, y + 441, 107, 18, ink, true, 1, 32, true);
            }
            T("参考曲线用于估算，保存后仅影响新记录。", x + 23, y + 531, 427, 13, muted);
            Button("取消", x + 462, y + 525, 91, () => CloseSupply(false), h: 39);
            Button("保存配置", x + 565, y + 525, 112, () => CloseSupply(true), true, 39);
        }
    }
}

