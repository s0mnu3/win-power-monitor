using System;
using System.Drawing;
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
            foreach (var size in new[] { new Size(950, 640), new Size(1260, 840) })
            {
                ClientSize = size;
                for (int i = 0; i < 5; i++) { Navigate(i); Render(); }
            }
            check(W >= BaseWidth && H >= BaseHeight, "dashboard resizes in both themes");
            Navigate(0); Render();
            Click(X + 130, BodyY + 207);
            Click(X + 259, BodyY + 207);
            int fx = (W - 702) / 2, fy = (H - 586) / 2;
            Click(fx + 158, fy + 196); Click(fx + 390, fy + 329);
            check(supplyDraft.Rated == 1000 && supplyDraft.Grade == 3 && O.Rated == 850, "preview does not write settings");
            Click(fx + 495, fy + 546);
            check(supplyDraft == null && O.Grade == 4, "cancel preserves supply profile");
            Click(X + 259, BodyY + 207);
            Click(fx + 158, fy + 196); Click(fx + 390, fy + 329); Click(fx + 595, fy + 547);
            check(O.Grade == 3 && db.Load().Rated == 1000, "save updates profile");
            FlipTheme(); Navigate(3); Render();
            dragPoint = GrabPoint(handles[1]); MoveHandle(editor.Y); dragPoint = -1;
            check(draft.Mid == draft.High && draft.Valid && !engine.Fans.Active, "drag clamps at adjacent point without applying");
            S.Apps["Browser.exe"] = new Share { Cpu = 7, Gpu = 1 };
            S.Apps["Renderer.exe"] = new Share { Cpu = 1, Gpu = 5 };
            Navigate(2); Render();
            Click(RightEdge - 170, BodyY + 22);
            check(ranking[0].Key == "Renderer.exe", "GPU sorting");
            search.Text = "BROW"; Render();
            check(ranking.Length == 1 && selected == "Browser.exe", "search follows selection");
            search.Text = "missing"; Render();
            check(ranking.Length == 0 && selected == "", "empty search clears details");
        }
    }
}
