using System.Drawing;
using System.Windows.Forms;

namespace BPlus.LiveMap
{
    sealed class OffsetChoice { public double Dist = 5; public int Copies = 1; public int Side; /* 0 left, 1 right, 2 both */ public bool OwnLayer, KeepOriginal = true, Vertices; }

    static class OffsetUi
    {
        static CheckBox Chk(string t, int x, int y, int w, bool on) { return new CheckBox { Text = t, Left = x, Top = y, Width = w, Height = 22, Checked = on, ForeColor = Theme.Text, BackColor = Color.Transparent }; }
        static RadioButton Rad(string t, int x, int y, int w, bool on) { return new RadioButton { Text = t, Left = x, Top = y, Width = w, Height = 22, Checked = on, ForeColor = Theme.Text, BackColor = Color.Transparent }; }

        public static OffsetChoice Show(int shapes)
        {
            using (var f = Theme.Base("B+ CAD Tools - Offset", 540, 330))
            {
                f.Controls.Add(Theme.Lbl(shapes + " shapes selected (lines, arcs, circles, polylines).", 16, 12, 500, true));
                f.Controls.Add(Theme.Lbl("Offset distance", 16, 46, 130));
                var dist = new TextBox { Left = 150, Top = 43, Width = 80, Text = "5.00", BorderStyle = BorderStyle.FixedSingle }; Theme.Style(dist);
                f.Controls.Add(dist); f.Controls.Add(Theme.Lbl("m", 236, 46, 20, true));
                f.Controls.Add(Theme.Lbl("Number of copies", 290, 46, 130));
                var cop = new TextBox { Left = 424, Top = 43, Width = 60, Text = "1", BorderStyle = BorderStyle.FixedSingle }; Theme.Style(cop); f.Controls.Add(cop);
                f.Controls.Add(Theme.Lbl("Side", 16, 82, 130));
                var s0 = Rad("Left", 150, 80, 90, true); var s1 = Rad("Right", 250, 80, 90, false); var s2 = Rad("Both sides", 350, 80, 140, false);
                f.Controls.AddRange(new Control[] { s0, s1, s2 });
                f.Controls.Add(Theme.Lbl("Left and right follow the drawing direction of each shape. For a closed shape, left is outside or inside depending on how it was drawn.", 16, 108, 500, true) as Label);
                ((Label)f.Controls[f.Controls.Count - 1]).Height = 36;
                f.Controls.Add(Theme.Lbl("Layer", 16, 154, 130));
                var l0 = Rad("Same layer as the shape", 150, 152, 190, true); var l1 = Rad("BP-OFFSET", 350, 152, 150, false);
                f.Controls.AddRange(new Control[] { l0, l1 });
                var keep = Chk("Keep the original shape", 16, 184, 400, true); var vx = Chk("Put a point at each vertex of the offset", 16, 210, 480, false);
                f.Controls.AddRange(new Control[] { keep, vx });
                f.Controls.Add(Theme.Lbl("Points go on layer BP-OFFSET-PT, at the height of the vertex.", 40, 234, 460, true));
                var err = Theme.Lbl("", 16, 262, 500); err.ForeColor = Color.FromArgb(255, 170, 120); f.Controls.Add(err);
                var ok = Theme.Btn("Run", 330, 290, 100, true); var cancel = Theme.Btn("Cancel", 440, 290, 90);
                OffsetChoice res = null;
                ok.Click += (s, e) =>
                {
                    double d; int n;
                    if (!Theme.TryNum(dist.Text, out d) || d <= 0) { err.Text = "Type the distance as a number above 0."; return; }
                    if (!int.TryParse(cop.Text.Trim(), out n) || n < 1 || n > 50) { err.Text = "Number of copies: a whole number from 1 to 50."; return; }
                    res = new OffsetChoice { Dist = d, Copies = n, Side = s2.Checked ? 2 : s1.Checked ? 1 : 0, OwnLayer = l1.Checked, KeepOriginal = keep.Checked, Vertices = vx.Checked };
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                return Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == DialogResult.OK ? res : null;
            }
        }
    }
}
