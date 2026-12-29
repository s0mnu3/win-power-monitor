using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WattTray
{
    sealed partial class Dashboard
    {
        // Render and interact only with the temporary test database.
        internal void TestPanels(Action<bool, string> check)
        {
            void Render()
            {
                using (var bmp = new Bitmap(Width, Height))
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            }
            void Click(int x, int y)
            {
                var action = At(new Point(x, y)).action;
                if (action == null) throw new Exception($"No click target at {x},{y}");
                action(); Render();
            }
            foreach (var size in new[] { new Size(960, 640), new Size(1320, 860) })
            {
                ClientSize = size;
                for (int i = 0; i < 5; i++) { Navigate(i); Render(); }
            }
            check(W >= BaseWidth && H >= BaseHeight, "dashboard resizes in both themes");
            Navigate(0); Render();
            // Switch power trend window to 1 hour and back to 15 minutes.
            Click(RightEdge - 50, BodyY + 160 + 25);
            check(timeIndex == 3, "power trend supports 1-hour window");
            Click(RightEdge - 115, BodyY + 160 + 25);
            check(timeIndex == 2, "power trend switches window cleanly");
            // Open SupplyPanel from compact EfficiencyCard button.
            Click(RightEdge - 50, BodyY + 24);
            int fx = (W - 702) / 2, fy = (H - 586) / 2;
            Click(fx + 158, fy + 196); Click(fx + 390, fy + 329);
            check(supplyDraft.Rated == 1000 && supplyDraft.Grade == 3 && O.Rated == 850, "preview does not write settings");
            Click(fx + 495, fy + 546);
            check(supplyDraft == null && O.Grade == 4, "cancel preserves supply profile");
            // Open SupplyPanel from compact EfficiencyMini curve and save.
            Click(RightEdge - 80, BodyY + 108);
            Click(fx + 158, fy + 196); Click(fx + 390, fy + 329); Click(fx + 595, fy + 547);
            check(O.Grade == 3 && db.Load().Rated == 1000, "save updates profile");
            // Switch to Laptop mode inside SupplyPanel and render pure-iGPU overview + settings.
            Click(RightEdge - 80, BodyY + 108);
            Click(fx + 590, fy + 33);
            check(supplyDraft.DeviceMode == 2 && supplyDraft.IsLaptop && supplyDraft.Rated == 100 && supplyDraft.Grade == 2 && supplyDraft.Other == 8, "supply panel switches to laptop adapter presets");
            Click(fx + 595, fy + 547);
            S.Cpu = 15; S.Gpu = 0; S.IntegratedOnly = true; S.HasDiscreteGpu = false; S.GpuName = "AMD Radeon(TM) Graphics";
            Navigate(0); Render();
            S.Line = PowerLineStatus.Offline; S.BatteryPercent = 64; S.BatteryRate = -21;
            Render();
            check(S.WallWatts(O) == 0 && S.Watts > 0, "battery overview keeps the wall and device readings separate");
            S.Line = PowerLineStatus.Online; S.BatteryRate = 0;
            Navigate(4); Render();
            Click(X + (Content - 16) / 2 - 96, BodyY + 30);
            check(showCalibration, "advanced calibration expands on demand");
            Click(X + (Content - 16) / 2 - 96, BodyY + 30);
            check(!showCalibration, "calibration controls collapse");
            check(O.IsLaptop && db.Load().DeviceMode == 2 && S.Complete, "laptop mode & iGPU overview render cleanly");
            // Restore desktop mode for remaining fan checks.
            Click(RightEdge - 140, BodyY + 245 + (H - BaseHeight) / 3 + 16 + 28);
            S.IntegratedOnly = false; S.GpuName = "GPU";
            check(!O.IsLaptop && O.DeviceMode == 1, "settings page switches back to desktop mode");
            S.Hybrid = S.HasDiscreteGpu = true;
            S.GpuName = "AMD Radeon RX 7800 XT";
            S.SetGpu(45, 50, 13, "ADLX");
            Navigate(0); Render();
            check(S.Complete && S.GpuFeedbackOk, "desktop with enabled iGPU and discrete card renders both roles");
            S.Cpu = 0; S.CpuSource = "系统未提供 CPU 封装功耗";
            Render();
            check(!S.Complete, "missing package power does not display a whole-system value");
            S.Hybrid = S.HasDiscreteGpu = false; S.Gpu = 0; S.GpuName = "GPU";
            FlipTheme(); Navigate(3); Render();
            dragPoint = GrabPoint(handles[0]); MoveHandle(new Point(editor.X, editor.Bottom)); dragPoint = -1;
            check(draft.Low == 0 && draft.T1 == FanPlan.MinTemp && draft.Valid, "2D drag reaches 30C and 0 percent fan stop");
            dragPoint = GrabPoint(handles[1]); MoveHandle(new Point(editor.Right, editor.Y)); dragPoint = -1;
            check(draft.Mid == draft.High && draft.T2 == draft.T3 - 2 && draft.Valid && !engine.Fans.Active, "2D drag clamps temperature and duty at adjacent point");
            dragPoint = GrabPoint(handles[3]); MoveHandle(new Point(editor.Right, editor.Y + editor.Height / 5)); dragPoint = -1;
            check(draft.T4 == FanPlan.MaxTemp && draft.Top >= draft.High && draft.Valid, "4th high-temp node adjusts both X and Y");
            // Verify GPU fan distinction & custom rename rendering.
            engine.Fans.SyncGpu("NVIDIA GeForce RTX 5070", new[] { new GpuFan { Index = 0, Rpm = 0, Percent = 0 } });
            db.SaveFanName("GPU|gpu/0", "显卡静音扇");
            Navigate(3); Render();
            check(fans.Length == 1 && fans[0].IsGpu && !fans[0].Ready && fans[0].DisplayName == "显卡静音扇" && editor.IsEmpty, "GPU fan separated and renamed safely");
            db.SaveFanName("GPU|gpu/0", "");
            Reload(); Render();
            check(fans[0].DisplayName == "显卡风扇", "resetting fan name restores hardware label");
            // Switch game/GPU handback strategy segment and verify persistence.
            Click(X + 60, BottomEdge - 114);
            check(O.GameMode == 0 && db.Load().GameMode == 0, "game handback mode persists off");
            Click(X + Content * 42 / 100 - 60, BottomEdge - 114);
            check(O.GameMode == 2 && db.Load().GameMode == 2, "game handback mode persists auto-resume");
            S.Apps["Browser.exe"] = new Share { Cpu = 7, Gpu = 1 };
            S.Apps["Renderer.exe"] = new Share { Cpu = 1, Gpu = 5 };
            Navigate(2); Render();
            Click(RightEdge - 170, BodyY + 22);
            check(ranking[0].Key == "Renderer.exe", "GPU sorting");
            search.Text = "BROW"; Render();
            check(ranking.Length == 1 && selected == "Browser.exe", "search follows selection");
            search.Text = "missing"; Render();
            check(ranking.Length == 0 && selected == "", "empty search clears details");
            // Switch UI language across EN / JA / KO via Settings switcher and render all panels + supply modal.
            Navigate(4); Render();
            int prefsH = 245 + (H - BaseHeight) / 3;
            int langRowY = BodyY + 53 + 3 * ((prefsH - 65) / 4) + ((prefsH - 65) / 4) / 2;
            foreach (var target in new[] { (mode: 2, locale: Locale.En, cx: RightEdge - 170), (mode: 3, locale: Locale.Ja, cx: RightEdge - 110), (mode: 4, locale: Locale.Ko, cx: RightEdge - 50) })
            {
                Navigate(4); Render();
                Click(target.cx, langRowY);
                check(O.Language == target.mode && L.Current == target.locale && db.Load().Language == target.mode, $"UI switches to {target.locale} and persists");
                for (int i = 0; i < 5; i++) { Navigate(i); Render(); }
                Navigate(0); OpenSupply(); Render(); CloseSupply(false);
            }
            Navigate(4); Render();
            Click(RightEdge - 292, langRowY);
            check(O.Language == 0, "UI language resets to auto");
        }
    }
}
