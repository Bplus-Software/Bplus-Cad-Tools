using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace BPlus.LiveMap
{
    /// <summary>About page: version, "My programs" list, and calm buttons that open mail, Facebook, YouTube outside AutoCAD.</summary>
    static class AboutUi
    {
        const string Mail = "mailto:basem.sadoun@gmail.com", Facebook = "https://www.facebook.com/share/1Dc1WUNHUF/", YouTube = "https://youtube.com/@basem.sadoun";

        static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception e) { Log.Write("About link: " + e.Message); try { MessageBox.Show(Ar.T("Could not open the link: ") + url, "B+ CAD Tools"); } catch { } } }

        public static void Show()
        {
            string[][] apps = {
                new[] { "B+ Media Player", "ويندوز وأندرويد" },
                new[] { "B+ Offline Share", "ويندوز وأندرويد" },
                new[] { "B+ Windows Tweaks", "ويندوز" },
                new[] { "B+ CAD Tools", "ويندوز: AutoCAD وCivil 3D" } };
            using (var f = Theme.Base("حول B+ CAD Tools", 520, 400))
            {
                int y = 16;
                f.Controls.Add(new Label { Text = "B+ CAD Tools " + App.Version, Left = 20, Top = y, Width = 480, Height = 26, Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Color.Transparent }); y += 30;
                f.Controls.Add(Theme.Lbl("إصدار تجريبي مبدئي لـ AutoCAD وCivil 3D من 2021 إلى 2026.", 20, y, 480, true)); y += 22;
                f.Controls.Add(Theme.Lbl("التحديثات: github.com/Bplus-Software/Bplus-Cad-Tools", 20, y, 480, true)); y += 22;
                f.Controls.Add(Theme.Lbl("الإعدادات والسجل: " + Paths.Dir, 20, y, 480, true)); y += 34;
                f.Controls.Add(new Label { Text = "برامجي", Left = 20, Top = y, Width = 480, Height = 22, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Color.Transparent }); y += 26;
                foreach (var a in apps) { f.Controls.Add(Theme.Lbl(a[0], 28, y, 190)); f.Controls.Add(Theme.Lbl(a[1], 224, y, 280, true)); y += 24; }
                y += 12;
                f.Controls.Add(Theme.Lbl("الرجاء الدعاء لوالدي (حلمي سعدون) بالرحمة والمغفرة.", 20, y, 480, true)); y += 32;
                var b1 = Theme.Btn("راسلني بالبريد", 20, y, 150); var b2 = Theme.Btn("صفحة فيسبوك", 180, y, 150); var b3 = Theme.Btn("قناة يوتيوب", 340, y, 150);
                b1.Click += (s, e) => Open(Mail); b2.Click += (s, e) => Open(Facebook); b3.Click += (s, e) => Open(YouTube);
                y += 40;
                var close = Theme.Btn("إغلاق", 410, y, 90, true); close.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { b1, b2, b3, close }); f.CancelButton = close;
                f.ClientSize = new Size(520, y + 48);
                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f);
            }
        }
    }
}
