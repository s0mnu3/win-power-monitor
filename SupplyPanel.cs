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
            if (save && draft != null)
            {
                Save(draft);
                EventLog.Note($"切换电源配置 {draft.DeviceLabel} {draft.Rated:0} W {draft.SupplyTag} {draft.Volts} V");
            }
            Invalidate();
        }
        void SupplyPanel()
        {
            var o = supplyDraft;
            bool laptop = o.IsLaptop;
            int[] presets = Supply.PresetsFor(laptop);
            string[] grades = Supply.LocalizedGrades(laptop);
            int minW = Supply.MinWatts(laptop), maxW = Supply.MaxWatts(laptop);
            int x = (W - 702) / 2, y = (H - 586) / 2;
            hits.Clear();
            Box(0, 0, W, H, Alpha(C(0x071826), 130));
            Card(x, y, 702, 586);
            T(L.T(laptop ? "笔记本电源适配器" : "电源规格"), x + 23, y + 14, 240, 21, ink, true, 0, 40);
            Segments(x + 368, y + 16, 260, 34, new[] { L.F("自动({0})", Host.DetectedDeviceName), L.T("台式机"), L.T("笔记本") }, o.DeviceMode, i => o.SetDeviceMode(i));
            Button("", x + 644, y + 16, 35, () => CloseSupply(false), h: 34, icon: "close");
            T(L.T("额定输出"), x + 23, y + 66, 180, 15, ink, true);
            T(L.F(laptop ? "笔记本适配器 · 可自定义 {0} 至 {1} W" : "台式机 ATX · 可自定义 {0} 至 {1} W", minW, maxW), x + 267, y + 66, 410, 13, muted, false, 2);
            for (int i = 0; i < presets.Length; i++)
            {
                int watts = presets[i], cx = x + 24 + i % 6 * 110, cy = y + 101 + i / 6 * 40;
                bool active = o.Rated == watts;
                if (active)
                {
                    Box(cx, cy, 103, 34, teal, 9);
                    T(watts + " W", cx, cy, 103, 14, O.Dark ? bg : panel, true, 1, 34);
                }
                else Button(watts + " W", cx, cy, 103, () => o.Rated = watts, h: 34);
            }
            bool custom = !presets.Contains((int)o.Rated);
            Button(custom ? L.F("自定义 {0} W", o.Rated.ToString("0")) : L.T("自定义瓦数"), x + 24, y + 221, 164, () =>
                Edit(L.T(laptop ? "适配器额定输出 (W)" : "电源额定输出 (W)"), o.Rated, minW, maxW, 0, v => o.Rated = v), custom, 34);
            T(L.T("市电电压"), x + 342, y + 225, 120, 14, muted, false, 2);
            Segments(x + 474, y + 221, 203, 34, new[] { "230 V", "115 V" }, o.Use115 ? 1 : 0, i => o.Use115 = i == 1);
            T(L.T(laptop ? "适配器效率等级（DoE VI / CoC Tier 2 / GaN）" : "80 PLUS 效率等级"), x + 23, y + 273, 520, 15, ink, true);
            Segments(x + 24, y + 308, 653, 39, grades, o.Grade, i => o.Grade = i);
            Box(x + 24, y + 365, 653, 131, soft, 12);
            T($"{o.Rated:0} W  ·  {o.SupplyTag}  ·  {o.Volts} V", x + 39, y + 376, 360, 15, teal, true);
            T(L.T("按负载率估算转换效率"), x + 400, y + 376, 259, 13, muted, false, 2);
            int[] loads = { 5, 10, 20, 50, 75, 100 };
            for (int i = 0; i < loads.Length; i++)
            {
                double dc = o.Rated * loads[i] / 100;
                int ix = x + 28 + i * 107;
                if (i != 0) Line(ix, y + 417, ix, y + 477, line);
                T(L.F("{0}% 负载", loads[i]), ix, y + 413, 107, 13, muted, false, 1);
                T($"{dc / o.Input(dc) * 100:0.0}%", ix, y + 441, 107, 18, ink, true, 1, 32, true);
            }
            string footerTip = L.T(o.IsLaptop != O.IsLaptop
                ? "切换设备类型将同步应用推荐负载与基线，保存后仅影响新记录。"
                : "参考曲线用于估算，保存后仅影响新记录。");
            T(footerTip, x + 23, y + 531, 427, 13, muted);
            Button(L.T("取消"), x + 462, y + 525, 91, () => CloseSupply(false), h: 39);
            Button(L.T("保存配置"), x + 565, y + 525, 112, () => CloseSupply(true), true, 39);
        }
    }
}
