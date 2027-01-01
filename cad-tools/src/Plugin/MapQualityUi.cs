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

                var saved = Engine.SelectedSavedMap(doc);
                bool onMap = !saved.IsNull;
                var head = Theme.Lbl(onMap ? "How fine the selected saved map is drawn" : "How fine the map is drawn", 16, 12, 470, false); head.Height = 22; head.Font = new Font(f.Font, FontStyle.Bold);
                var target = Theme.Lbl(onMap
                    ? "A saved map is selected: the level you pick raises that map. It is never redrawn coarser than it already is."
                    : "No saved map is selected: the level you pick redraws the map on screen, and it is used on the first draw from now on.",
                    16, 36, 470, true);
                var rb = new RadioButton[4];
                string[] names = { "Low", "Normal (the way it worked before)", "High", "Very high" };
                // The four levels mean the same thing in both cases, but the words have to fit what they act on: the screen's own
                // resolution when nothing is selected, the selected picture's own zoom when one is.
                string[] tips = onMap ? new[]
                {
                    "Keeps the zoom this map already has. Least map data.",
                    "Keeps the zoom this map already has.",
                    "One zoom finer than the map already is, with more tiles allowed. Uses more map data.",
                    "Two zooms finer, with the most tiles allowed. Uses the most map data; the screen says when Esri has nothing finer."
                } : new[]
                {
                    "One level coarser than the screen. Least map data.",
                    "Matched to the screen, as the map always was.",
                    "One level finer than the screen from the first draw, with more tiles allowed. Uses more map data.",
                    "Two levels finer, with the most tiles allowed. Uses the most map data; the screen says when Esri has nothing finer."
                };
                for (int i = 0; i < 4; i++)
                {
                    var r = new RadioButton { Left = 16, Top = 72 + i * 54, Width = 470, Height = 22, Text = names[i], ForeColor = Theme.Text, BackColor = Color.Transparent, Checked = current == i };
                    var t = Theme.Lbl(tips[i], 36, 96 + i * 54, 450, true);
                    rb[i] = r;
                    body.Controls.AddRange(new Control[] { r, t });
                }
                body.Controls.AddRange(new Control[] { target });
                body.Controls.Add(Theme.Lbl("It applies immediately, and this session starts at Normal again.", 16, 292, 470, true));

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
                Theme.Fit(f, body, bar, wa, 520, 330);
                f.Load += (s, e) => place();
                // The selected map is read BEFORE the dialog opens: opening a modal window takes the selection away, and reading it
                // afterwards is what made the level choice quietly redraw the view instead of raising the map he had selected.
                var sel = Engine.SelectedSavedMap(doc);
                if (AcApp.ShowModalDialog(f) != DialogResult.OK) return;
                Ribbon.SyncQuality();
                try
                {
                    if (!sel.IsNull) Engine.RaiseQuality(doc, sel);   // a saved map is raised, never coarser than it already is
                    else Engine.RedrawForQuality(doc);                // otherwise the map on screen is redrawn at the level just chosen
                }
                catch (Exception e) { Log.Write("Applying the quality: " + e.Message); }
            }
        }
    }
}
