using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>Data shown by the Orient plan result window, and the choices read back from it.</summary>
    sealed class OrientView
    {
        public int Objects; public List<string[]> Rows = new List<string[]>();
        public string Rotation = "", Shift = "", ScaleCheck = ""; public bool ScaleWarn;
        public bool Replace, Table, SetCs;
    }
    sealed class PolarInput { public double Distance, AzimuthDeg, Dz, RotationDeg; public bool Replace; }
    sealed class TraverseView
    {
        public string Info = "", Misclosure = "", Linear = "", Precision = "", Length = "", Points = "0", EndText = "", Message = "";
        public bool Closed = true, Replace, Table, CanApply, HasEnd; public List<string[]> Rows = new List<string[]>();
    }
    sealed class ScaleView
    {
        public bool TabB;
        // tab A
        public string CsName = "", PointsA = "0", MeanZ = "", FactorA = "", NoteA = ""; public List<string[]> LegRows = new List<string[]>();
        // tab B
        public string Pairs = "", FactorB = "", RotationB = "", ShiftB = "", MaxRes = "", NoteB = ""; public List<string[]> ResRows = new List<string[]>();
        public bool ScaleObjects; public bool CanScale; public bool Good;
    }

    static class AdjustUi
    {
        internal static TextBox Box(int x, int y, int w, string t = "") { var b = new TextBox { Left = x, Top = y, Width = w, BorderStyle = BorderStyle.FixedSingle, Text = t }; Theme.Style(b); return b; }
        internal static CheckBox Chk(string t, int x, int y, int w, bool v = false) { return new CheckBox { Text = t, Left = x, Top = y, Width = w, Checked = v, ForeColor = Theme.Text, BackColor = Color.Transparent }; }
        internal static RadioButton Rad(string t, int x, int y, int w, bool v = false) { return new RadioButton { Text = t, Left = x, Top = y, Width = w, Height = 22, Checked = v, ForeColor = Theme.Text, BackColor = Color.Transparent }; }
        internal static ComboBox Combo(int x, int y, int w, params string[] items) { var c = new ComboBox { Left = x, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat }; Theme.Style(c); c.Items.AddRange(items); if (items.Length > 0) c.SelectedIndex = 0; return c; }
        internal static ListView Grid(int x, int y, int w, int h, params string[] cols)
        {
            var lv = new ListView { Left = x, Top = y, Width = w, Height = h, View = View.Details, FullRowSelect = true, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable, BackColor = Theme.Field, ForeColor = Theme.Text };
            Theme.DarkList(lv); int cw = (w - 6) / cols.Length; foreach (var c in cols) lv.Columns.Add(c, cw); return lv;
        }
        internal static Label Val(string t, int x, int y, int w, bool bold = true, Color? c = null) { return new Label { Text = t, Left = x, Top = y, Width = w, Height = 20, ForeColor = c ?? Theme.Text, BackColor = Color.Transparent, Font = new Font("Segoe UI", 9f, bold ? FontStyle.Bold : FontStyle.Regular) }; }
        static readonly Color Warn = Color.FromArgb(255, 190, 110), Good = Color.FromArgb(120, 220, 140);
        internal static string Sg(double v, string f = "F3") { return (v >= 0 ? "+" : "-") + Math.Abs(v).ToString(f, CultureInfo.InvariantCulture); }
        internal static string Dms(double deg) { double a = Math.Abs(deg); double t = Math.Round(a * 3600); int d = (int)(t / 3600); t -= d * 3600; int m = (int)(t / 60); int s = (int)(t - m * 60); return (deg < 0 ? "-" : "+") + d.ToString("00") + "-" + m.ToString("00") + "-" + s.ToString("00"); }

        // ---- Shift: orient by one point (distance, direction, level) ----
        public static bool Polar(int count, out PolarInput res)
        {
            res = null;
            using (var f = Theme.Base("Orient by one point", 520, 470))
            {
                f.Controls.Add(Theme.Lbl("The plan point you pick moves by this distance, direction and level. The whole plan moves with it. The size of the plan does not change.", 20, 12, 480, true).Tall(40));
                f.Controls.Add(Theme.Lbl("Horizontal distance (m)", 20, 68, 200)); var dist = Box(240, 65, 120); f.Controls.Add(dist);
                f.Controls.Add(Theme.Lbl("Direction", 20, 102, 200)); var dir = Box(240, 99, 120); var dtype = Combo(370, 98, 130, "Azimuth", "Bearing"); f.Controls.Add(dir); f.Controls.Add(dtype);
                var hint = Theme.Lbl("Azimuth from north, clockwise: 45-30-00 or 45.5", 240, 126, 260, true); f.Controls.Add(hint);
                dtype.SelectedIndexChanged += (s, e) => hint.Text = Ar.T(dtype.SelectedIndex == 0 ? "Azimuth from north, clockwise: 45-30-00 or 45.5" : "Bearing such as N45-30-00E or S10W");
                f.Controls.Add(Theme.Lbl("Level change (m)", 20, 158, 200)); var dz = Box(240, 155, 120, "0.000"); f.Controls.Add(dz);
                f.Controls.Add(Theme.Lbl("Plan rotation (optional)", 20, 192, 200)); var rot = Combo(240, 189, 120, "Keep as is", "Rotate by angle"); f.Controls.Add(rot);
                var ang = Box(370, 190, 80, "0"); ang.Enabled = false; var angl = Theme.Lbl("degrees", 456, 192, 60, true); f.Controls.Add(ang); f.Controls.Add(angl);
                rot.SelectedIndexChanged += (s, e) => ang.Enabled = rot.SelectedIndex == 1;
                f.Controls.Add(Theme.Lbl("Rotation turns counter-clockwise about the point you pick.", 20, 222, 480, true));
                f.Controls.Add(Theme.Lbl("Original shape", 20, 258, 300));
                var keep = Rad("Keep the original and add the moved copy (layer BP-REAL)", 40, 284, 450, true); var rep = Rad("Replace: delete the original, keep the moved one", 40, 310, 450);
                f.Controls.Add(keep); f.Controls.Add(rep);
                f.Controls.Add(Theme.Lbl(Ar.T("Selected: ") + count + Ar.T(" object(s)") + Ar.T(". One UNDO reverses it."), 20, 346, 480, true));
                var info = new Label { Left = 20, Top = 372, Width = 480, Height = 20, ForeColor = Color.FromArgb(255, 150, 120), BackColor = Color.Transparent }; f.Controls.Add(info);
                var ok = Theme.Btn("Next", 300, 418, 100, true); var cancel = Theme.Btn("Cancel", 410, 418, 90);
                PolarInput pi = null;
                ok.Click += (s, e) =>
                {
                    double d, z, az = 0, rr = 0;
                    if (!Theme.TryNum(dist.Text, out d) || d < 0) { info.Text = "Distance must be a number, 0 or more."; return; }
                    if (!Theme.TryNum(dz.Text, out z)) { info.Text = "Level change must be a number."; return; }
                    if (dtype.SelectedIndex == 0) { if (!Orient.ParseAngle(dir.Text, out az)) { info.Text = "Type the azimuth as 45-30-00 or 45.5."; return; } }
                    else if (!Orient.ParseBearing(dir.Text, out az)) { info.Text = "Type the bearing like N45-30-00E or S10W."; return; }
                    if (rot.SelectedIndex == 1 && !Theme.TryNum(ang.Text, out rr)) { info.Text = "Rotation must be a number of degrees."; return; }
                    if (d == 0 && z == 0 && rr == 0) { info.Text = "Nothing to do: distance, level and rotation are all 0."; return; }
                    pi = new PolarInput { Distance = d, AzimuthDeg = az % 360, Dz = z, RotationDeg = rr, Replace = rep.Checked }; f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.Add(ok); f.Controls.Add(cancel); f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog() != DialogResult.OK) return false;
                res = pi; return true;
            }
        }

        internal static Label Tall(this Label l, int h) { l.Height = h; return l; }

        // ---- Orient plan result window. Returns "apply", "add", "export" or null (cancel). ----
        public static string OrientResult(OrientView v)
        {
            using (var f = Theme.Base("Orient plan: result", 640, 580))
            {
                f.Controls.Add(Theme.Lbl(Ar.T("Objects selected: ") + v.Objects + Ar.T("     Vertices picked: ") + v.Rows.Count, 16, 12, 600, true));
                var lv = Grid(16, 40, 608, 140, "#", "Plan E", "Plan N", "Real E", "Real N", "Resid. (m)"); f.Controls.Add(lv);
                foreach (var r in v.Rows) lv.Items.Add(new ListViewItem(r));
                f.Controls.Add(Val(Ar.T("Rotation") + "  " + v.Rotation + "     " + Ar.T("Shift") + "  " + v.Shift, 16, 194, 608));
                f.Controls.Add(Theme.Lbl("Dimensions fixed (scale = 1).", 16, 222, 600, true));
                f.Controls.Add(Val(v.ScaleCheck, 16, 246, 608, false, v.ScaleWarn ? Warn : Theme.Dim));
                f.Controls.Add(Theme.Lbl("Original shape", 16, 282, 300));
                var keep = Rad("Keep the original and add the corrected one (layer BP-REAL)", 36, 308, 580, !v.Replace); var rep = Rad("Replace: delete the original, keep the corrected one", 36, 334, 580, v.Replace);
                f.Controls.Add(keep); f.Controls.Add(rep);
                f.Controls.Add(Theme.Lbl("Both are one UNDO step.", 36, 362, 400, true));
                var cs = Chk("Set the drawing coordinate system (NGN, Aramco ...)", 36, 388, 580, v.SetCs); var tb = Chk("Insert table in drawing (optional)", 36, 414, 580, v.Table);
                f.Controls.Add(cs); f.Controls.Add(tb);
                f.Controls.Add(Theme.Lbl("The table lists each picked vertex with its real counterpart: you pick where it goes, layer BP-TABLE.", 36, 440, 590, true));
                string act = null;
                var add = Theme.Btn("Add vertex", 16, 530, 110); var exp = Theme.Btn("Export points", 136, 530, 120); var ok = Theme.Btn("Apply", 434, 530, 90, true); var cancel = Theme.Btn("Cancel", 534, 530, 90);
                Action save = () => { v.Replace = rep.Checked; v.SetCs = cs.Checked; v.Table = tb.Checked; };
                add.Click += (s, e) => { save(); act = "add"; f.DialogResult = DialogResult.OK; };
                exp.Click += (s, e) => { save(); act = "export"; f.DialogResult = DialogResult.OK; };
                ok.Click += (s, e) => { save(); act = "apply"; f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.Add(add); f.Controls.Add(exp); f.Controls.Add(ok); f.Controls.Add(cancel); f.CancelButton = cancel;
                return f.ShowDialog() == DialogResult.OK ? act : null;
            }
        }

        // ---- Traverse adjustment. Returns "pick", "end", "apply", "export", "recalc" or null. ----
        public static string Traverse(TraverseView v)
        {
            using (var f = Theme.Base("Traverse adjustment", 620, 700))
            {
                f.Controls.Add(Theme.Lbl("Traverse points (in order)", 16, 18, 260)); var pick = Theme.Btn("Pick in drawing", 330, 12, 150); f.Controls.Add(pick);
                f.Controls.Add(Val(v.Points + Ar.T(" picked"), 490, 17, 120, false, Theme.Dim));
                f.Controls.Add(Theme.Lbl("Type", 16, 54, 260)); var type = Combo(330, 51, 200, "Closed loop", "Open (known end point)"); type.SelectedIndex = v.Closed ? 0 : 1; f.Controls.Add(type); bool ready = false; f.Shown += (s0, e0) => ready = true;
                f.Controls.Add(Theme.Lbl(v.Closed ? "Closed: the LAST point is the computed return to the first." : "Known end point (open traverse only)", 16, 86, 310, true)); var end = Theme.Btn("Pick end point", 330, 82, 150); end.Enabled = !v.Closed; f.Controls.Add(end);
                f.Controls.Add(Val(v.Closed ? "" : v.EndText, 490, 87, 120, false, Theme.Dim));
                f.Controls.Add(Theme.Lbl("Method", 16, 124, 260)); var meth = Combo(330, 121, 200, "Bowditch (compass rule)"); meth.Enabled = false; f.Controls.Add(meth);
                f.Controls.Add(Theme.Lbl("Result", 16, 160, 200));
                string[] k = { "Points", "Total length", "Misclosure  dE / dN", "Linear misclosure", "Precision" }; string[] val = { v.Points, v.Length, v.Misclosure, v.Linear, v.Precision };
                for (int i = 0; i < 5; i++) { f.Controls.Add(Theme.Lbl(k[i], 28, 186 + i * 24, 280, true)); f.Controls.Add(Val(val[i], 330, 186 + i * 24, 280, false)); }
                f.Controls.Add(Theme.Lbl("Corrections per point", 16, 314, 300, true));
                var lv = Grid(16, 338, 588, 150, "Point", "dE", "dN", "Adjusted E", "Adjusted N"); f.Controls.Add(lv);
                foreach (var r in v.Rows) lv.Items.Add(new ListViewItem(r));
                var msg = Val(v.Message, 16, 494, 588, false, Warn); f.Controls.Add(msg);
                f.Controls.Add(Theme.Lbl("Original points", 16, 522, 300));
                var keep = Rad("Keep the originals and add the adjusted points (layer BP-ADJ)", 36, 548, 570, !v.Replace); var rep = Rad("Replace: move the points to the adjusted positions (originals deleted)", 36, 572, 570, v.Replace);
                f.Controls.Add(keep); f.Controls.Add(rep);
                var tb = Chk("Insert table in drawing (optional)", 36, 598, 570, v.Table); f.Controls.Add(tb);
                string act = null;
                var exp = Theme.Btn("Export points", 16, 640, 120); var ok = Theme.Btn("Apply", 414, 640, 90, true); var close = Theme.Btn("Close", 514, 640, 90); ok.Enabled = v.CanApply; exp.Enabled = v.CanApply;
                Action save = () => { v.Replace = rep.Checked; v.Table = tb.Checked; };
                pick.Click += (s, e) => { save(); act = "pick"; f.DialogResult = DialogResult.OK; };
                end.Click += (s, e) => { save(); act = "end"; f.DialogResult = DialogResult.OK; };
                type.SelectedIndexChanged += (s, e) => { if (!ready) return; save(); v.Closed = type.SelectedIndex == 0; act = "recalc"; f.DialogResult = DialogResult.OK; };
                exp.Click += (s, e) => { save(); act = "export"; f.DialogResult = DialogResult.OK; };
                ok.Click += (s, e) => { save(); act = "apply"; f.DialogResult = DialogResult.OK; };
                close.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.Add(exp); f.Controls.Add(ok); f.Controls.Add(close); f.CancelButton = close;
                return f.ShowDialog() == DialogResult.OK ? act : null;
            }
        }

        // ---- Scale factor: two methods in one window. Returns "selA", "selD", "selF", "calc", "scale", "report", "tab" or null. ----
        public static string ScaleFactor(ScaleView v)
        {
            using (var f = Theme.Base("Scale factor", 640, 660))
            {
                var ta = Rad("A. Grid to ground (coordinate system)", 16, 12, 300, !v.TabB); var tbb = Rad("B. Drawing vs field coordinates", 330, 12, 300, v.TabB);
                ta.Appearance = Appearance.Button; tbb.Appearance = Appearance.Button; ta.FlatStyle = FlatStyle.Flat; tbb.FlatStyle = FlatStyle.Flat; ta.Height = tbb.Height = 28; ta.TextAlign = tbb.TextAlign = ContentAlignment.MiddleCenter;
                ta.BackColor = !v.TabB ? Theme.Accent : Color.FromArgb(86, 98, 116); tbb.BackColor = v.TabB ? Theme.Accent : Color.FromArgb(86, 98, 116);
                f.Controls.Add(ta); f.Controls.Add(tbb);
                string act = null;
                ta.Click += (s, e) => { if (v.TabB) { v.TabB = false; act = "tab"; f.DialogResult = DialogResult.OK; } };
                tbb.Click += (s, e) => { if (!v.TabB) { v.TabB = true; act = "tab"; f.DialogResult = DialogResult.OK; } };
                var calc = Theme.Btn("Calculate", 330, 590, 100, true); var rep = Theme.Btn("Report", 440, 590, 90); var close = Theme.Btn("Close", 540, 590, 84);
                CheckBox so = null; Button sc = null;
                if (!v.TabB)
                {
                    f.Controls.Add(Theme.Lbl("Select the points (at least two). Nothing to type.", 16, 54, 600, true)); var sel = Theme.Btn("Select points", 16, 80, 160); f.Controls.Add(sel);
                    sel.Click += (s, e) => { act = "selA"; f.DialogResult = DialogResult.OK; };
                    f.Controls.Add(Theme.Lbl("Coordinate system (read from the drawing)", 16, 124, 300, true)); f.Controls.Add(Val(v.CsName, 330, 124, 290, false));
                    f.Controls.Add(Theme.Lbl("Points selected", 16, 150, 300, true)); f.Controls.Add(Val(v.PointsA, 330, 150, 290, false));
                    f.Controls.Add(Theme.Lbl("Mean elevation (from the points' Z)", 16, 176, 300, true)); f.Controls.Add(Val(v.MeanZ, 330, 176, 290, false));
                    f.Controls.Add(Theme.Lbl("Per line (consecutive points by number)", 16, 210, 400, true));
                    var lv = Grid(16, 234, 608, 150, "Line", "Grid (m)", "Ground (m)", "Factor", "ppm"); f.Controls.Add(lv); foreach (var r in v.LegRows) lv.Items.Add(new ListViewItem(r));
                    f.Controls.Add(Val(v.NoteA, 16, 392, 608, false, Warn).Tall(60));
                    f.Controls.Add(Theme.Lbl("Combined scale factor (grid to ground)", 16, 466, 310)); f.Controls.Add(Val(v.FactorA, 330, 466, 290, true, v.Good ? Good : Theme.Text));
                    f.Controls.Add(Theme.Lbl("Ground distance = distance on the ellipsoid from the points' lon/lat, raised to the mean elevation.", 16, 494, 608, true));
                }
                else
                {
                    f.Controls.Add(Theme.Lbl("Select the drawing points, then the field points. They are matched by point number.", 16, 54, 610, true));
                    var d = Theme.Btn("Drawing points", 16, 80, 160); var fl = Theme.Btn("Field points", 186, 80, 160); f.Controls.Add(d); f.Controls.Add(fl);
                    d.Click += (s, e) => { act = "selD"; f.DialogResult = DialogResult.OK; }; fl.Click += (s, e) => { act = "selF"; f.DialogResult = DialogResult.OK; };
                    f.Controls.Add(Theme.Lbl("Pairs matched", 16, 124, 300, true)); f.Controls.Add(Val(v.Pairs, 330, 124, 290, false));
                    f.Controls.Add(Theme.Lbl("Scale factor (field / drawing)", 16, 154, 300)); f.Controls.Add(Val(v.FactorB, 330, 154, 290, true, v.Good ? Good : Theme.Text));
                    f.Controls.Add(Theme.Lbl("Rotation", 16, 180, 300, true)); f.Controls.Add(Val(v.RotationB, 330, 180, 290, false));
                    f.Controls.Add(Theme.Lbl("Shift (dE, dN)", 16, 206, 300, true)); f.Controls.Add(Val(v.ShiftB, 330, 206, 290, false));
                    f.Controls.Add(Theme.Lbl("Largest residual", 16, 232, 300, true)); f.Controls.Add(Val(v.MaxRes, 330, 232, 290, false));
                    f.Controls.Add(Theme.Lbl("Per point", 16, 266, 300, true));
                    var lv = Grid(16, 290, 608, 160, "Point", "Residual dE", "Residual dN", "Residual (m)"); f.Controls.Add(lv); foreach (var r in v.ResRows) lv.Items.Add(new ListViewItem(r));
                    f.Controls.Add(Val(v.NoteB, 16, 456, 608, false, Warn).Tall(40));
                }
                so = Chk("Scale selected objects by this factor (off by default)", 16, 530, 420, v.ScaleObjects); so.Enabled = v.CanScale; f.Controls.Add(so);
                sc = Theme.Btn("Scale objects...", 16, 556, 160); sc.Enabled = v.CanScale && v.ScaleObjects; f.Controls.Add(sc);
                so.CheckedChanged += (s, e) => { v.ScaleObjects = so.Checked; sc.Enabled = v.CanScale && so.Checked; };
                sc.Click += (s, e) => { act = "scale"; f.DialogResult = DialogResult.OK; };
                calc.Click += (s, e) => { act = "calc"; f.DialogResult = DialogResult.OK; }; rep.Click += (s, e) => { act = "report"; f.DialogResult = DialogResult.OK; }; close.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                rep.Enabled = v.CanScale;
                f.Controls.Add(calc); f.Controls.Add(rep); f.Controls.Add(close); f.CancelButton = close;
                return f.ShowDialog() == DialogResult.OK ? act : null;
            }
        }
    }
}
