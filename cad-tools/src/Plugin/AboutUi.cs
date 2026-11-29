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

        const string Org = "https://github.com/Bplus-Software";
        static Label Link(string text, string url, int x, int y, int w)
        {
            var l = new Label { Text = text, Left = x, Top = y, Width = w, Height = 20, ForeColor = Color.FromArgb(90, 170, 255), BackColor = Color.Transparent, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9f, FontStyle.Underline) };
            l.Click += (s, e) => Open(url); return l;
        }

        public static void Show()
        {
            string[][] apps = {
                new[] { "B+ Media Player", "Windows and Android", Org + "/Bplus-media-player" },
                new[] { "B+ Offline Share", "Windows and Android", Org + "/Bplus-Offline-Share" },
                new[] { "B+ Windows Tweaks", "Windows", Org + "/Bplus-windows-tweaks" },
                new[] { "B+ Downloader", "Android", Org + "/Bplus-Downloader" },
                new[] { "B+ CAD Tools", "Windows: AutoCAD and Civil 3D", Org + "/Bplus-Cad-Tools" } };
            using (var f = Theme.Base("About B+ CAD Tools", 520, 430))
            {
                int y = 16;
                f.Controls.Add(new Label { Text = "B+ CAD Tools " + App.Version, Left = 20, Top = y, Width = 480, Height = 26, Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Color.Transparent }); y += 30;
                f.Controls.Add(Theme.Lbl("Early experimental version for AutoCAD and Civil 3D 2021 to 2026.", 20, y, 480, true)); y += 22;
                f.Controls.Add(Link("Updates: github.com/Bplus-Software/Bplus-Cad-Tools", Org + "/Bplus-Cad-Tools", 20, y, 480)); y += 22;
                f.Controls.Add(Theme.Lbl("Settings and log: " + Paths.Dir, 20, y, 480, true)); y += 34;
                f.Controls.Add(new Label { Text = Ar.T("My programs"), Left = 20, Top = y, Width = 480, Height = 22, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Color.Transparent }); y += 26;
                foreach (var a in apps) { f.Controls.Add(Link(a[0], a[2], 28, y, 190)); f.Controls.Add(Theme.Lbl(a[1], 224, y, 280, true)); y += 24; }
                y += 12;
                f.Controls.Add(Theme.Lbl("Please pray for my father (Helmi Saadoun): mercy and forgiveness.", 20, y, 480, true)); y += 32;
                var b1 = Theme.Btn("Mail me", 20, y, 110); var b2 = Theme.Btn("Facebook page", 140, y, 110); var b3 = Theme.Btn("YouTube channel", 260, y, 110); var b4 = Theme.Btn("GitHub page", 380, y, 110);
                b1.Click += (s, e) => Open(Mail); b2.Click += (s, e) => Open(Facebook); b3.Click += (s, e) => Open(YouTube); b4.Click += (s, e) => Open(Org);
                y += 40;
                var close = Theme.Btn("Close", 410, y, 90, true); close.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { b1, b2, b3, b4, close }); f.CancelButton = close;
                f.ClientSize = new Size(520, y + 48);
                Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f);
            }
        }
    }
}
