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
using AcPoly = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace BPlus.LiveMap
{
    sealed class GridChoice { public double Dx = 10, Dy = 10, Angle; public bool Crossing, Points = true, Cogo, UseSurface, InsideOnly = true; }

    static class GridUi
    {
        /// <summary>select(key) hides the dialog and lets the user pick: key "poly" or "surf". Returns a status text, or null.</summary>
        public static GridChoice Ask(Func<string, string> select, Dictionary<string, string> status, bool civil)
        {
            using (var f = Theme.Base("B+ CAD Tools - Grid in a boundary", 620, 520))
            {
                var green = Color.FromArgb(120, 210, 140);
                Func<string, int, int, Control[]> pick = (key, x, y) =>
                {
                    var b = Theme.Btn("Select <", x, y, 100); var l = Theme.Lbl("", x + 112, y + 5, 230, true);
                    Action refresh = () => { string st; bool has = status.TryGetValue(key, out st) && !string.IsNullOrEmpty(st); l.Text = has ? st : "nothing selected yet"; l.ForeColor = has ? green : Theme.Dim; };
                    refresh();
                    b.Click += (s, e) =>
                    {
                        f.Hide(); string r = null; try { r = select(key); } catch (System.Exception ex) { r = null; MessageBox.Show(Ar.T("Selection failed: ") + ex.Message, Ar.T("B+ CAD Tools")); }
                        if (r != null) status[key] = r; refresh(); f.Show(); f.Activate();
                    };
                    return new Control[] { b, l };
                };
                f.Controls.Add(Theme.Lbl("Boundary (closed polyline)", 16, 14, 260)); foreach (var c in pick("poly", 300, 10)) f.Controls.Add(c);
                f.Controls.Add(Theme.Lbl("Spacing along X (m)", 16, 52, 200)); var tx = AdjustUi.Box(300, 50, 90, "10.00"); f.Controls.Add(tx);
                f.Controls.Add(Theme.Lbl("Spacing along Y (m)", 16, 84, 200)); var ty = AdjustUi.Box(300, 82, 90, "10.00"); f.Controls.Add(ty);
                f.Controls.Add(Theme.Lbl("Grid angle (degrees)", 16, 116, 200)); var ta = AdjustUi.Box(300, 114, 90, "0"); f.Controls.Add(ta);
                f.Controls.Add(Theme.Lbl("0 = North/East (drawing X and Y), counter-clockwise", 400, 118, 210, true));
                var cx = AdjustUi.Chk("Include cells that cross the boundary (unticked = whole cells only)", 16, 154, 580); f.Controls.Add(cx);
                f.Controls.Add(Theme.Lbl("Output: the cells are drawn as closed polylines on layer BP-GRID.", 16, 184, 580, true));
                var cp = AdjustUi.Chk("Also create points at the grid intersections", 16, 218, 580, true); f.Controls.Add(cp);
                var r0 = AdjustUi.Rad("Plain CAD points", 40, 246, 200, true); var r1 = AdjustUi.Rad("Civil 3D COGO points", 250, 246, 220, false); r1.Enabled = civil;
                var pnT = new Panel { Left = 0, Top = 242, Width = 620, Height = 30, BackColor = Color.Transparent }; r0.Top = 4; r1.Top = 4; pnT.Controls.Add(r0); pnT.Controls.Add(r1); f.Controls.Add(pnT);
                if (!civil) f.Controls.Add(Theme.Lbl("COGO points need Civil 3D (this is plain AutoCAD).", 40, 274, 540, true));
                var e0 = AdjustUi.Rad("No elevation (Z = 0)", 40, 6, 200, true); var e1 = AdjustUi.Rad("Level from a Civil 3D surface", 250, 6, 220, false); e1.Enabled = civil;
                var pnE = new Panel { Left = 0, Top = 300, Width = 620, Height = 30, BackColor = Color.Transparent }; e0.Top = 4; e1.Top = 4; pnE.Controls.Add(e0); pnE.Controls.Add(e1); f.Controls.Add(pnE);
                foreach (var c in pick("surf", 300, 334)) f.Controls.Add(c);
                f.Controls.Add(Theme.Lbl("Surface", 40, 339, 200));
                var ci = AdjustUi.Chk("Only points inside the boundary", 40, 374, 540, true); f.Controls.Add(ci);
                f.Controls.Add(Theme.Lbl("Points where the surface has no level are skipped and counted.", 40, 402, 560, true));
                f.Controls.Add(Theme.Lbl("Select < hides this window, you pick in the drawing, then you come back here. One UNDO removes everything.", 16, 438, 590, true));
                var ok = Theme.Btn("Create", 382, 476, 120, true); var cancel = Theme.Btn("Cancel", 512, 476, 92); GridChoice res = null;
                Func<string, bool> has = k => { string st; return status.TryGetValue(k, out st) && !string.IsNullOrEmpty(st); };
                ok.Click += (s, e) =>
                {
                    double x, y, a;
                    if (!Theme.TryNum(tx.Text, out x) || x <= 0) { MessageBox.Show(f, Ar.T("The spacing along X must be a number above 0."), Ar.T("B+ CAD Tools")); return; }
                    if (!Theme.TryNum(ty.Text, out y) || y <= 0) { MessageBox.Show(f, Ar.T("The spacing along Y must be a number above 0."), Ar.T("B+ CAD Tools")); return; }
                    if (!Theme.TryNum(ta.Text, out a)) { MessageBox.Show(f, Ar.T("The angle must be a number (0 = North)."), Ar.T("B+ CAD Tools")); return; }
                    if (!has("poly")) { MessageBox.Show(f, Ar.T("Boundary: press Select < to pick the closed polyline first."), Ar.T("B+ CAD Tools")); return; }
                    if (cp.Checked && e1.Checked && !has("surf")) { MessageBox.Show(f, Ar.T("Surface: press Select < to pick the Civil 3D surface first."), Ar.T("B+ CAD Tools")); return; }
                    res = new GridChoice { Dx = x, Dy = y, Angle = a, Crossing = cx.Checked, Points = cp.Checked, Cogo = r1.Checked, UseSurface = e1.Checked, InsideOnly = ci.Checked }; f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                return Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == DialogResult.OK ? res : null;
            }
        }
    }

    public partial class Commands
    {
        [CommandMethod("BPGRID", CommandFlags.UsePickSet)]
        public static void GridCmd() { Guard("BPGRID", GridRun); }

        static void GridRun()
        {
            var doc = Doc; var ed = doc.Editor; var inv = CultureInfo.InvariantCulture; var status = new Dictionary<string, string>();
            ObjectId polyId = ObjectId.Null, surfId = ObjectId.Null; bool civil = CivilBridge.Present;
            Func<string, string> select = key =>
            {
                if (key == "surf")
                {
                    var peo = new PromptEntityOptions(Ar.T("\nPick the Civil 3D surface: ")); var per = ed.GetEntity(peo); if (per.Status != PromptStatus.OK) return null;
                    if (!IsSurface(per.ObjectId)) { ed.WriteMessage(Ar.T("\n[B+] That is not a Civil 3D surface. Surfaces exist only in Civil 3D: start Civil 3D (not plain AutoCAD) for this.\n")); return null; }
                    surfId = per.ObjectId; return SurfaceName(doc, per.ObjectId) + "  (selected)";
                }
                var po = new PromptEntityOptions(Ar.T("\nPick the closed polyline that limits the grid: ")); po.SetRejectMessage(Ar.T("\nOnly a polyline.")); po.AddAllowedClass(typeof(AcPoly), true);
                var pr = ed.GetEntity(po); if (pr.Status != PromptStatus.OK) return null;
                using (var t0 = doc.Database.TransactionManager.StartTransaction()) { var pl0 = (AcPoly)t0.GetObject(pr.ObjectId, OpenMode.ForRead); if (!pl0.Closed) { ed.WriteMessage(Ar.T("\n[B+] The polyline must be closed.\n")); return null; } polyId = pr.ObjectId; return Ar.T("1 polyline (") + pl0.Area.ToString("N1", inv) + " m\u00B2)"; }
            };
            // a closed polyline selected before the command is taken as the boundary
            var pre = Sel.Peek(ed);
            foreach (var id in pre) { if (id.IsNull || (id.ObjectClass.DxfName ?? "").ToUpperInvariant() != "LWPOLYLINE") continue; using (var t0 = doc.Database.TransactionManager.StartTransaction()) { var p0 = t0.GetObject(id, OpenMode.ForRead) as AcPoly; if (p0 != null && p0.Closed) { polyId = id; status["poly"] = "1 polyline (" + p0.Area.ToString("N1", inv) + " m\u00B2)  (selected)"; } } if (!polyId.IsNull) break; }
            var ch = GridUi.Ask(select, status, civil); if (ch == null) return;
            var poly = new List<double[]>();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var pl = (AcPoly)tr.GetObject(polyId, OpenMode.ForRead); int n = pl.NumberOfVertices;
                for (int i = 0; i < n; i++)
                {
                    var v = pl.GetPoint2dAt(i); poly.Add(new[] { v.X, v.Y });
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9) for (int k = 1; k < 16; k++) { var q = pl.GetPointAtParameter(i + k / 16.0); poly.Add(new[] { q.X, q.Y }); }
                }
                var g = GridMath.Build(poly, ch.Dx, ch.Dy, ch.Angle, ch.Crossing, ch.Points && ch.InsideOnly);
                if (g.TooMany) { MessageBox.Show(Ar.T("That would be more than ") + GridMath.MaxCells.ToString("N0", inv) + Ar.T(" cells. Use a larger spacing."), Ar.T("B+ CAD Tools")); return; }
                int cells = g.Whole.Count + g.Crossing.Count;
                if (cells == 0) { MessageBox.Show(Ar.T("No cell fits inside the boundary. Use a smaller spacing, or tick the option for cells that cross the boundary."), Ar.T("B+ CAD Tools")); return; }
                var pts = ch.Points ? (ch.InsideOnly ? g.Nodes : g.AllNodes) : new List<double[]>();
                Func<double, double, double> zf = (x, y) => 0.0; Elev ev = null;
                if (ch.Points && ch.UseSurface) { ev = CivilElev(tr, surfId, SurfaceName(doc, surfId)); if (ev == null) { MessageBox.Show(Ar.T("This object has no elevation method. Surfaces work only in Civil 3D, not in plain AutoCAD."), Ar.T("B+ CAD Tools")); return; } zf = ev.Z; }
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(doc.Database), OpenMode.ForWrite);
                var layG = SurveyCad.EnsureLayer(tr, doc.Database, "BP-GRID", 3); var layP = SurveyCad.EnsureLayer(tr, doc.Database, "BP-GRID-PT", 1);
                Action<double[][]> draw = c =>
                {
                    var p = new AcPoly(); for (int i = 0; i < 4; i++) p.AddVertexAt(i, new Point2d(c[i][0], c[i][1]), 0, 0, 0); p.Closed = true; p.LayerId = layG;
                    ms.AppendEntity(p); tr.AddNewlyCreatedDBObject(p, true);
                };
                foreach (var c in g.Whole) draw(c); foreach (var c in g.Crossing) draw(c);
                int made = 0, noZ = 0; string firstErr = null; SurveyCad.PointStyle(false);
                foreach (var q in pts)
                {
                    double z = 0; if (ev != null) { z = zf(q[0], q[1]); if (double.IsNaN(z) || double.IsInfinity(z)) { noZ++; continue; } }
                    var loc = new Point3d(q[0], q[1], z);
                    if (ch.Cogo) { string er = CivilBridge.AddNext(doc.Database, loc); if (er != null) { firstErr = er; break; } made++; }
                    else { var dp = new DBPoint(loc) { LayerId = layP }; ms.AppendEntity(dp); tr.AddNewlyCreatedDBObject(dp, true); made++; }
                }
                if (firstErr != null) { ed.WriteMessage("\n[B+] COGO points failed: " + firstErr + Ar.T(". Nothing was drawn.\n")); tr.Abort(); return; }
                tr.Commit();
                ed.WriteMessage("\n[B+] Grid: " + cells + " cell(s) (" + g.Whole.Count + " whole, " + g.Crossing.Count + " crossing) on layer BP-GRID" +
                    (ch.Points ? "; " + made + " " + (ch.Cogo ? "COGO" : "CAD") + " point(s)" + (noZ > 0 ? ", " + noZ + " skipped (no surface level)" : "") + (ev != null ? ", levels from the surface" : ", Z = 0") : "") + ". One UNDO removes it.\n");
            }
        }
    }
}
