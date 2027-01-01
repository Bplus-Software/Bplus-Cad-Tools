using System;
using System.Drawing;
using System.Windows.Forms;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    /// <summary>The four quality settings. The choice is saved and used on the very next draw, so High gives a high-quality map
    /// straight away instead of drawing normally and then asking for Raise quality.</summary>
    static class MapQualityUi
    {
        public static void Show(Autodesk.AutoCAD.ApplicationServices.Document doc)
        {
            int current = Config.Quality;
            using (var f = Theme.Base("B+ CAD Tools - Map quality", 520, 340))
            {
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
                var wa = Screen.FromControl(f).WorkingArea; f.StartPosition = FormStartPosition.Manual;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Bar };
                var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bar };
                f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();

                var head = Theme.Lbl("How fine the map is drawn", 16, 12, 470, false); head.Height = 22; head.Font = new Font(f.Font, FontStyle.Bold);
                var rb = new RadioButton[4];
                string[] names = { "Low", "Normal (the way it worked before)", "High", "Very high" };
                string[] tips =
                {
                    "One level coarser than the screen. Least map data.",
                    "Matched to the screen, as the map always was.",
                    "One level finer than the screen from the first draw, with more tiles allowed. Uses more map data.",
                    "Two levels finer, with the most tiles allowed. Uses the most map data; the screen says when Esri has nothing finer."
                };
                for (int i = 0; i < 4; i++)
                {
                    var r = new RadioButton { Left = 16, Top = 44 + i * 54, Width = 470, Height = 22, Text = names[i], ForeColor = Theme.Text, BackColor = Color.Transparent, Checked = current == i };
                    var t = Theme.Lbl(tips[i], 36, 68 + i * 54, 450, true);
                    rb[i] = r;
                    body.Controls.AddRange(new Control[] { r, t });
                }
                body.Controls.Add(Theme.Lbl("It applies to the very next draw, and this session starts at Normal again.", 16, 264, 470, true));

                var ok = Theme.Btn("OK", 0, 12, 90, true); var cancel = Theme.Btn("Cancel", 0, 12, 90);
                ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                bar.Controls.AddRange(new Control[] { ok, cancel });
                Action place = () => { cancel.Left = bar.ClientSize.Width - cancel.Width - 16; ok.Left = cancel.Left - ok.Width - 10; };
                bar.Resize += (s, e) => place();
                ok.Click += (s, e) =>
                {
                    for (int i = 0; i < 4; i++) if (rb[i].Checked) Config.Quality = i;
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.AcceptButton = ok; f.CancelButton = cancel;
                Theme.Fit(f, body, bar, wa, 520, 300);
                f.Load += (s, e) => place();
                if (AcApp.ShowModalDialog(f) != DialogResult.OK) return;
                Ribbon.SyncQuality();
                try { Engine.RedrawForQuality(doc); } catch (Exception e) { Log.Write("Redraw for quality: " + e.Message); }
            }
        }
    }
}
