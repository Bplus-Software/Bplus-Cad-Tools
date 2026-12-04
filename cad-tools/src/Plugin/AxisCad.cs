using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using BPlus.LiveMap.Core;
using AcColor = Autodesk.AutoCAD.Colors.Color;
using AcPoly = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace BPlus.LiveMap
{
    sealed class AxisChoice
    {
        public bool Manual; public int CountX = 5, CountY = 4; public double[] SpX, SpY; public int KindX, KindY; public string StartX = "1", StartY = "A";
        public double Angle, Ext = 1.5, BubbleSize; public System.Drawing.Color AxisColor = System.Drawing.Color.FromArgb(255, 80, 80), BubbleColor = System.Drawing.Color.FromArgb(255, 210, 60);
        public bool Dash = true; public int Shape; public int BubbleAt; public bool Dims = true, DimManual; public double DimOffset = 2;
    }

    static class AxisUi
    {
        static Button ColorBtn(System.Drawing.Color c, int x, int y)
        {
            var b = new Button { Left = x, Top = y, Width = 70, Height = 24, BackColor = c, FlatStyle = FlatStyle.Flat, Text = "" }; b.FlatAppearance.BorderColor = Theme.Dim;
            b.Click += (s, e) => { using (var d = new ColorDialog { Color = b.BackColor, FullOpen = true }) if (d.ShowDialog() == DialogResult.OK) b.BackColor = d.Color; };
            return b;
        }

        /// <summary>select() hides the dialog and lets the user pick the origin; returns a status text or null.</summary>
        public static AxisChoice Ask(Func<string> selectOrigin, Dictionary<string, string> status)
        {
            using (var f = Theme.Base("B+ CAD Tools - Grid axes", 640, 650))
            {
                var green = Color.FromArgb(120, 210, 140);
                var m0 = AdjustUi.Rad("Automatic (type counts and spacings)", 16, 4, 300, true); var m1 = AdjustUi.Rad("Manual (click each axis)", 330, 4, 280, false);
                var pm = new Panel { Left = 0, Top = 8, Width = 640, Height = 30, BackColor = Color.Transparent }; pm.Controls.Add(m0); pm.Controls.Add(m1); f.Controls.Add(pm);
                int y = 48;
                f.Controls.Add(Theme.Lbl("Axes along X (vertical lines)", 16, y, 250, true)); f.Controls.Add(Theme.Lbl("Count", 16, y + 28, 60)); var cx = AdjustUi.Box(80, y + 26, 50, "5"); f.Controls.Add(cx);
                f.Controls.Add(Theme.Lbl("Spacings (m)", 146, y + 28, 90)); var sx = AdjustUi.Box(240, y + 26, 200, "6, 6, 4.5, 4.5"); f.Controls.Add(sx);
                f.Controls.Add(Theme.Lbl("Labels", 456, y + 28, 50)); var kx = AdjustUi.Combo(510, y + 26, 110, "Number", "Letter", "Prefix + number"); f.Controls.Add(kx);
                f.Controls.Add(Theme.Lbl("Start / prefix", 456, y + 58, 90)); var tx = AdjustUi.Box(550, y + 56, 70, "1"); f.Controls.Add(tx);
                f.Controls.Add(Theme.Lbl("Spacing list: 6, 6, 4.5 or 4@6. The last value repeats.", 16, y + 58, 430, true));
                y += 96;
                f.Controls.Add(Theme.Lbl("Axes along Y (horizontal lines)", 16, y, 250, true)); f.Controls.Add(Theme.Lbl("Count", 16, y + 28, 60)); var cy = AdjustUi.Box(80, y + 26, 50, "4"); f.Controls.Add(cy);
                f.Controls.Add(Theme.Lbl("Spacings (m)", 146, y + 28, 90)); var sy = AdjustUi.Box(240, y + 26, 200, "3@5"); f.Controls.Add(sy);
                f.Controls.Add(Theme.Lbl("Labels", 456, y + 28, 50)); var ky = AdjustUi.Combo(510, y + 26, 110, "Number", "Letter", "Prefix + number"); ky.SelectedIndex = 1; f.Controls.Add(ky);
                f.Controls.Add(Theme.Lbl("Start / prefix", 456, y + 58, 90)); var ty = AdjustUi.Box(550, y + 56, 70, "A"); f.Controls.Add(ty);
                y += 96;
                f.Controls.Add(Theme.Lbl("Origin (automatic mode)", 16, y + 5, 170)); var bo = Theme.Btn("Select <", 200, y, 100); var lo = Theme.Lbl("", 312, y + 5, 150, true);
                Action refresh = () => { string st; bool has = status.TryGetValue("origin", out st) && !string.IsNullOrEmpty(st); lo.Text = has ? st : "nothing selected yet"; lo.ForeColor = has ? green : Theme.Dim; }; refresh();
                bo.Click += (s, e) => { f.Hide(); string r = null; try { r = selectOrigin(); } catch (System.Exception ex) { MessageBox.Show(Ar.T("Selection failed: ") + ex.Message, Ar.T("B+ CAD Tools")); } if (r != null) status["origin"] = r; refresh(); f.Show(); f.Activate(); };
                f.Controls.Add(bo); f.Controls.Add(lo);
                f.Controls.Add(Theme.Lbl("Angle (deg)", 470, y + 5, 80)); var ta = AdjustUi.Box(556, y + 3, 64, "0");
                f.Controls.Add(ta);
                y += 38;
                f.Controls.Add(Theme.Lbl("Extension beyond the last axis (m)", 16, y + 5, 260)); var te = AdjustUi.Box(280, y + 3, 70, "1.50"); f.Controls.Add(te); y += 36;
                f.Controls.Add(Theme.Lbl("Axis line colour", 16, y + 3, 130)); var ca = ColorBtn(System.Drawing.Color.FromArgb(255, 80, 80), 150, y); f.Controls.Add(ca);
                f.Controls.Add(Theme.Lbl("Line type", 250, y + 3, 80)); var lt = AdjustUi.Combo(334, y, 140, "Dash-dot (CENTER)", "Continuous"); f.Controls.Add(lt); y += 34;
                f.Controls.Add(Theme.Lbl("Bubble shape", 16, y + 3, 130)); var sh = AdjustUi.Combo(150, y, 100, "Circle", "Square", "Hexagon"); f.Controls.Add(sh);
                f.Controls.Add(Theme.Lbl("Size (m)", 266, y + 3, 70)); var tb = AdjustUi.Box(340, y, 60, "auto"); f.Controls.Add(tb);
                f.Controls.Add(Theme.Lbl("At", 416, y + 3, 24)); var at = AdjustUi.Combo(444, y, 90, "Start", "End", "Both"); at.SelectedIndex = 0; f.Controls.Add(at); y += 34;
                f.Controls.Add(Theme.Lbl("Bubble and text colour", 16, y + 3, 170)); var cb = ColorBtn(System.Drawing.Color.FromArgb(255, 210, 60), 190, y); f.Controls.Add(cb); y += 38;
                var cd = AdjustUi.Chk("Dimensions", 16, y, 130, true); f.Controls.Add(cd);
                var d0 = AdjustUi.Rad("Automatic (each bay + overall)", 150, 4, 250, true); var d1 = AdjustUi.Rad("Manual (click each row)", 400, 4, 220, false);
                var pd = new Panel { Left = 0, Top = y - 4, Width = 640, Height = 30, BackColor = Color.Transparent }; pd.Controls.Add(d0); pd.Controls.Add(d1); f.Controls.Add(pd); y += 32;
                f.Controls.Add(Theme.Lbl("Dimension offset from the axis ends (m)", 36, y + 5, 300)); var to = AdjustUi.Box(340, y + 3, 60, "2.00"); f.Controls.Add(to); y += 34;
                f.Controls.Add(Theme.Lbl("Native AutoCAD dimensions in the current dimension style. Automatic mode starts at the origin you picked.", 16, y, 610, true));
                var ok = Theme.Btn("Create", 402, 612, 120, true); var cancel = Theme.Btn("Cancel", 532, 612, 92); AxisChoice res = null;
                ok.Click += (s, e) =>
                {
                    int nx, ny; double ang, ext, off, bs = 0; double[] lx, ly;
                    if (!int.TryParse(cx.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out nx) || nx < 2 || nx > AxisMath.MaxAxes) { MessageBox.Show(f, Ar.T("The count along X must be a whole number from 2 to 200."), Ar.T("B+ CAD Tools")); return; }
                    if (!int.TryParse(cy.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ny) || ny < 2 || ny > AxisMath.MaxAxes) { MessageBox.Show(f, Ar.T("The count along Y must be a whole number from 2 to 200."), Ar.T("B+ CAD Tools")); return; }
                    lx = null; ly = null;
                    if (!m1.Checked) { if (!AxisMath.ParseList(sx.Text, out lx)) { MessageBox.Show(f, Ar.T("Spacings along X: type numbers above 0, like 6, 6, 4.5 or 4@6."), Ar.T("B+ CAD Tools")); return; } if (!AxisMath.ParseList(sy.Text, out ly)) { MessageBox.Show(f, Ar.T("Spacings along Y: type numbers above 0, like 5, 5, 4 or 3@5."), Ar.T("B+ CAD Tools")); return; } }
                    if (!Theme.TryNum(ta.Text, out ang)) { MessageBox.Show(f, Ar.T("The angle must be a number (0 = North)."), Ar.T("B+ CAD Tools")); return; }
                    if (!Theme.TryNum(te.Text, out ext) || ext < 0) { MessageBox.Show(f, Ar.T("The extension must be a number, 0 or more."), Ar.T("B+ CAD Tools")); return; }
                    if (!Theme.TryNum(to.Text, out off) || off < 0) { MessageBox.Show(f, Ar.T("The dimension offset must be a number, 0 or more."), Ar.T("B+ CAD Tools")); return; }
                    string bt = tb.Text.Trim(); if (bt.Length > 0 && !bt.Equals("auto", StringComparison.OrdinalIgnoreCase) && (!Theme.TryNum(bt, out bs) || bs <= 0)) { MessageBox.Show(f, Ar.T("The bubble size must be a number above 0, or auto."), Ar.T("B+ CAD Tools")); return; }
                    string st; if (!m1.Checked && !(status.TryGetValue("origin", out st) && !string.IsNullOrEmpty(st))) { MessageBox.Show(f, Ar.T("Origin: press Select < to pick the starting point first."), Ar.T("B+ CAD Tools")); return; }
                    res = new AxisChoice { Manual = m1.Checked, CountX = nx, CountY = ny, SpX = lx, SpY = ly, KindX = kx.SelectedIndex, KindY = ky.SelectedIndex, StartX = tx.Text.Trim(), StartY = ty.Text.Trim(), Angle = ang, Ext = ext,
                        BubbleSize = bs, AxisColor = ca.BackColor, BubbleColor = cb.BackColor, Dash = lt.SelectedIndex == 0, Shape = sh.SelectedIndex, BubbleAt = at.SelectedIndex, Dims = cd.Checked, DimManual = d1.Checked, DimOffset = off };
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                return Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == DialogResult.OK ? res : null;
            }
        }
    }

    public partial class Commands
    {
        [CommandMethod("BPAXIS")]
        public static void AxisCmd() { Guard("BPAXIS", AxisRun); }

        static void AxisRun()
        {
            var doc = Doc; var ed = doc.Editor; var db = doc.Database; var inv = CultureInfo.InvariantCulture; var status = new Dictionary<string, string>();
            Point3d origin = Point3d.Origin; bool haveOrigin = false;
            Func<string> selOrigin = () => { var r = ed.GetPoint(Ar.T("\nPick the first axis crossing (origin): ")); if (r.Status != PromptStatus.OK) return null; origin = r.Value; haveOrigin = true; return r.Value.X.ToString("F3", inv) + ", " + r.Value.Y.ToString("F3", inv); };
            var ch = AxisUi.Ask(selOrigin, status); if (ch == null) return;
            double a = ch.Angle * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
            Func<double, double, Point3d> W = (x, y) => new Point3d(ca * x - sa * y, sa * x + ca * y, 0);   // grid frame -> world
            Func<Point3d, double[]> G = p => new[] { ca * p.X + sa * p.Y, -sa * p.X + ca * p.Y };           // world -> grid frame
            double[] px, py;
            if (!ch.Manual)
            {
                if (!haveOrigin) return; var o = G(origin);
                px = AxisMath.Positions(ch.CountX, ch.SpX).Select(v => v + o[0]).ToArray(); py = AxisMath.Positions(ch.CountY, ch.SpY).Select(v => v + o[1]).ToArray();
            }
            else
            {
                var lx = new List<double>(); var ly = new List<double>();
                for (int pass = 0; pass < 2; pass++)
                {
                    var list = pass == 0 ? lx : ly; int want = pass == 0 ? ch.CountX : ch.CountY;
                    while (list.Count < want)
                    {
                        string nm = AxisMath.Label(list.Count, pass == 0 ? ch.KindX : ch.KindY, pass == 0 ? ch.StartX : ch.StartY);
                        var po = new PromptPointOptions("\n" + (pass == 0 ? Ar.T("Click the position of the vertical axis ") : Ar.T("Click the position of the horizontal axis ")) + nm + " (" + (list.Count + 1) + "/" + want + Ar.T(", Enter = finish): ")) { AllowNone = true };
                        var r = ed.GetPoint(po); if (r.Status == PromptStatus.None && list.Count >= 2) break; if (r.Status != PromptStatus.OK) { if (r.Status == PromptStatus.None) { ed.WriteMessage(Ar.T("\n[B+] At least 2 axes are needed in each direction.\n")); } return; }
                        list.Add(G(r.Value)[pass]);
                    }
                }
                px = lx.ToArray(); py = ly.ToArray();
            }
            double xmin = px.Min(), xmax = px.Max(), ymin = py.Min(), ymax = py.Max();
            double th = Config.TextH(); double dia = ch.BubbleSize > 0 ? ch.BubbleSize : 3 * th, rad = dia / 2;
            // dimension rows (grid frame): X dims at the bottom (y), Y dims on the right (x)
            double dyRow1 = ymin - ch.Ext - ((ch.BubbleAt == 0 || ch.BubbleAt == 2) ? dia : 0) - ch.DimOffset, gap = Math.Max(3 * th, 1.0), dyRow2 = dyRow1 - gap;
            double dxRow1 = xmax + ch.Ext + ((ch.BubbleAt == 1 || ch.BubbleAt == 2) ? dia : 0) + ch.DimOffset, dxRow2 = dxRow1 + gap;
            if (ch.Dims && ch.DimManual)
            {
                Func<string, double, int, double> pickRow = (msg, dflt, idx) => { var r = ed.GetPoint("\n" + msg + Ar.T(" (Enter = skip): ")); if (r.Status != PromptStatus.OK) return double.NaN; return G(r.Value)[idx]; };
                dyRow1 = pickRow(Ar.T("Click where the dimension line of the X bays goes"), dyRow1, 1); dyRow2 = pickRow(Ar.T("Click where the overall X dimension goes"), dyRow2, 1);
                dxRow1 = pickRow(Ar.T("Click where the dimension line of the Y bays goes"), dxRow1, 0); dxRow2 = pickRow(Ar.T("Click where the overall Y dimension goes"), dxRow2, 0);
            }
            int nLines = 0, nBub = 0, nDim = 0; bool dashFailed = false;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                var layA = SurveyCad.EnsureLayer(tr, db, "BP-AXES", 1); var layB = SurveyCad.EnsureLayer(tr, db, "BP-AXES-BUBBLE", 2); var layD = SurveyCad.EnsureLayer(tr, db, "BP-AXES-DIM", 3);
                AcColor colA = AcColor.FromRgb(ch.AxisColor.R, ch.AxisColor.G, ch.AxisColor.B), colB = AcColor.FromRgb(ch.BubbleColor.R, ch.BubbleColor.G, ch.BubbleColor.B);
                string lt = null;
                if (ch.Dash)
                {
                    var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                    if (!ltt.Has("CENTER")) { try { db.LoadLineTypeFile("CENTER", "acad.lin"); } catch { } ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead); }
                    if (ltt.Has("CENTER")) lt = "CENTER"; else dashFailed = true;
                }
                Action<Entity, ObjectId, AcColor> add = (en, lay, col) => { en.LayerId = lay; en.Color = col; ms.AppendEntity(en); tr.AddNewlyCreatedDBObject(en, true); };
                Action<double, double, string> bubble = (cxw, cyw, text) =>
                {
                    var c = W(cxw, cyw);
                    if (ch.Shape == 0) add(new Circle(c, Vector3d.ZAxis, rad), layB, colB);
                    else
                    {
                        var pts = AxisMath.Polygon(cxw, cyw, ch.Shape == 1 ? rad * Math.Sqrt(2) : rad, ch.Shape == 1 ? 4 : 6); var pl = new AcPoly();
                        for (int i = 0; i < pts.Length; i++) { var w = W(pts[i][0], pts[i][1]); pl.AddVertexAt(i, new Point2d(w.X, w.Y), 0, 0, 0); }
                        pl.Closed = true; add(pl, layB, colB);
                    }
                    var tx = new DBText { TextString = text, Height = Math.Min(th, rad * 0.9), Rotation = 0, HorizontalMode = TextHorizontalMode.TextMid, VerticalMode = TextVerticalMode.TextVerticalMid };
                    tx.SetDatabaseDefaults(db); tx.Position = c; tx.AlignmentPoint = c; tx.TextString = text; tx.Height = Math.Min(th, rad * 0.9); tx.HorizontalMode = TextHorizontalMode.TextMid; tx.VerticalMode = TextVerticalMode.TextVerticalMid; tx.AlignmentPoint = c; add(tx, layB, colB); nBub += 2;
                };
                for (int i = 0; i < px.Length; i++)
                {
                    double y0 = ymin - ch.Ext, y1 = ymax + ch.Ext; var ln = new Line(W(px[i], y0), W(px[i], y1)); if (lt != null) ln.Linetype = lt; add(ln, layA, colA); nLines++;
                    string t = AxisMath.Label(i, ch.KindX, ch.StartX);
                    if (ch.BubbleAt == 0 || ch.BubbleAt == 2) bubble(px[i], y0 - rad, t); if (ch.BubbleAt == 1 || ch.BubbleAt == 2) bubble(px[i], y1 + rad, t);
                }
                for (int j = 0; j < py.Length; j++)
                {
                    double x0 = xmin - ch.Ext, x1 = xmax + ch.Ext; var ln = new Line(W(x0, py[j]), W(x1, py[j])); if (lt != null) ln.Linetype = lt; add(ln, layA, colA); nLines++;
                    string t = AxisMath.Label(j, ch.KindY, ch.StartY);
                    if (ch.BubbleAt == 0 || ch.BubbleAt == 2) bubble(x0 - rad, py[j], t); if (ch.BubbleAt == 1 || ch.BubbleAt == 2) bubble(x1 + rad, py[j], t);
                }
                if (ch.Dims)
                {
                    Action<Point3d, Point3d, Point3d, double> dim = (p1, p2, at, rot) => { var d = new RotatedDimension(rot, p1, p2, at, "", db.Dimstyle); d.SetDatabaseDefaults(db); d.DimensionStyle = db.Dimstyle; add(d, layD, AcColor.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByLayer, 256)); nDim++; };
                    var sx = px.OrderBy(v => v).ToArray(); var sy = py.OrderBy(v => v).ToArray();
                    if (!double.IsNaN(dyRow1)) for (int i = 0; i + 1 < sx.Length; i++) dim(W(sx[i], ymin), W(sx[i + 1], ymin), W(sx[i], dyRow1), a);
                    if (!double.IsNaN(dyRow2) && sx.Length > 2) dim(W(sx[0], ymin), W(sx[sx.Length - 1], ymin), W(sx[0], dyRow2), a);
                    if (!double.IsNaN(dxRow1)) for (int j = 0; j + 1 < sy.Length; j++) dim(W(xmax, sy[j]), W(xmax, sy[j + 1]), W(dxRow1, sy[j]), a + Math.PI / 2);
                    if (!double.IsNaN(dxRow2) && sy.Length > 2) dim(W(xmax, sy[0]), W(xmax, sy[sy.Length - 1]), W(dxRow2, sy[0]), a + Math.PI / 2);
                }
                tr.Commit();
            }
            ed.WriteMessage("\n[B+] Axes: " + px.Length + " vertical + " + py.Length + " horizontal on layer BP-AXES, " + (nBub / 2) + " bubble(s)" + (ch.Dims ? ", " + nDim + " dimension(s) on BP-AXES-DIM" : "") + Ar.T(". One UNDO removes everything.") + (dashFailed ? Ar.T(" The CENTER line type could not be loaded, so the lines are continuous.") : "") + "\n");
        }
    }
}
