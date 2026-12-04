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
    sealed class DimChoice { public bool Sides = true, Overall = true, Diameter = true, ArcLen, Angles, Merge = true; public double Offset, MinLen = 0.10; }

    static class DimUi
    {
        public static DimChoice Ask(Func<string> select, Dictionary<string, string> status)
        {
            using (var f = Theme.Base("B+ CAD Tools - Auto dimensions", 620, 560))
            {
                var green = Color.FromArgb(120, 210, 140);
                f.Controls.Add(Theme.Lbl("Objects", 16, 16, 140)); var b = Theme.Btn("Select <", 200, 12, 100); var l = Theme.Lbl("", 312, 17, 290, true);
                Action refresh = () => { string st; bool has = status.TryGetValue("objs", out st) && !string.IsNullOrEmpty(st); l.Text = has ? st : "nothing selected yet"; l.ForeColor = has ? green : Theme.Dim; }; refresh();
                b.Click += (s, e) => { f.Hide(); string r = null; try { r = select(); } catch (System.Exception ex) { MessageBox.Show(Ar.T("Selection failed: ") + ex.Message, Ar.T("B+ CAD Tools")); } if (r != null) status["objs"] = r; refresh(); f.Show(); f.Activate(); };
                f.Controls.Add(b); f.Controls.Add(l);
                f.Controls.Add(Theme.Lbl("Polylines, rectangles, lines, circles and arcs.", 16, 46, 580, true));
                var c1 = AdjustUi.Chk("Dimension every side (horizontal, vertical or aligned with the true length)", 16, 80, 590, true); f.Controls.Add(c1);
                var c2 = AdjustUi.Chk("Add the overall width and height on an outer row", 16, 110, 590, true); f.Controls.Add(c2);
                f.Controls.Add(Theme.Lbl("Circles", 16, 146, 140)); var cd = AdjustUi.Combo(200, 143, 140, "Diameter", "Radius"); f.Controls.Add(cd);
                var c3 = AdjustUi.Chk("Add the arc length for arcs", 16, 180, 590); f.Controls.Add(c3);
                var c4 = AdjustUi.Chk("Add the angle at each corner (the angle between the two sides, under 180)", 16, 210, 590); f.Controls.Add(c4);
                var c5 = AdjustUi.Chk("Merge straight vertices into one side", 16, 240, 590, true); f.Controls.Add(c5);
                f.Controls.Add(Theme.Lbl("Offset from the shape (m)", 16, 280, 200)); var to = AdjustUi.Box(220, 278, 70, "auto"); f.Controls.Add(to);
                f.Controls.Add(Theme.Lbl("auto = 3 x the text height in B+ settings", 300, 282, 300, true));
                f.Controls.Add(Theme.Lbl("Skip sides shorter than (m)", 16, 314, 200)); var tm = AdjustUi.Box(220, 312, 70, "0.10"); f.Controls.Add(tm);
                f.Controls.Add(Theme.Lbl("Every dimension goes on the OUTSIDE of the shape. In tight corners two dimensions can touch.", 16, 360, 590, true));
                f.Controls.Add(Theme.Lbl("Native AutoCAD dimensions in the current dimension style, layer BP-DIM. One UNDO removes them all.", 16, 384, 590, true));
                f.Controls.Add(Theme.Lbl("Select < hides this window, you pick in the drawing, then you come back here.", 16, 408, 590, true));
                var ok = Theme.Btn("Create", 382, 504, 120, true); var cancel = Theme.Btn("Cancel", 512, 504, 92); DimChoice res = null;
                ok.Click += (s, e) =>
                {
                    double off = 0, ml; string t = to.Text.Trim(); string st;
                    if (!(status.TryGetValue("objs", out st) && !string.IsNullOrEmpty(st))) { MessageBox.Show(f, Ar.T("Objects: press Select < to pick the shapes first."), Ar.T("B+ CAD Tools")); return; }
                    if (t.Length > 0 && !t.Equals("auto", StringComparison.OrdinalIgnoreCase) && (!Theme.TryNum(t, out off) || off <= 0)) { MessageBox.Show(f, Ar.T("The offset must be a number above 0, or auto."), Ar.T("B+ CAD Tools")); return; }
                    if (!Theme.TryNum(tm.Text, out ml) || ml < 0) { MessageBox.Show(f, Ar.T("The shortest side must be a number, 0 or more."), Ar.T("B+ CAD Tools")); return; }
                    if (!c1.Checked && !c2.Checked && !c4.Checked && !c3.Checked) { /* circles and arcs are still dimensioned */ }
                    res = new DimChoice { Sides = c1.Checked, Overall = c2.Checked, Diameter = cd.SelectedIndex == 0, ArcLen = c3.Checked, Angles = c4.Checked, Merge = c5.Checked, Offset = off, MinLen = ml }; f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                return Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == DialogResult.OK ? res : null;
            }
        }
    }

    public partial class Commands
    {
        [CommandMethod("BPDIMAUTO", CommandFlags.UsePickSet)]
        public static void DimAutoCmd() { Guard("BPDIMAUTO", DimAutoRun); }

        static void DimAutoRun()
        {
            var doc = Doc; var ed = doc.Editor; var db = doc.Database; var inv = CultureInfo.InvariantCulture; var status = new Dictionary<string, string>();
            const string Names = "LWPOLYLINE,LINE,CIRCLE,ARC"; ObjectId[] ids = new ObjectId[0];
            Func<string> select = () =>
            {
                var r = Sel.Get(ed, new PromptSelectionOptions { MessageForAdding = Ar.T("\nSelect polylines, lines, circles and arcs") }, Names, new ObjectId[0]); if (r.Status != PromptStatus.OK || r.Value.Count == 0) return null;
                ids = r.Value.GetObjectIds(); return ids.Length + " object(s) selected";
            };
            var pre = Sel.Peek(ed).Where(i => !i.IsNull && Names.Split(',').Contains((i.ObjectClass.DxfName ?? "").ToUpperInvariant())).ToArray();
            if (pre.Length > 0) { ids = pre; status["objs"] = pre.Length + " object(s) selected"; }
            var ch = DimUi.Ask(select, status); if (ch == null || ids.Length == 0) return;
            double th = Config.TextH(); double off = ch.Offset > 0 ? ch.Offset : 3 * th, gap = Math.Max(3 * th, 1.0);
            int nDim = 0, nSkip = 0, nFail = 0; string firstErr = null;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                var lay = SurveyCad.EnsureLayer(tr, db, "BP-DIM", 3); var style = db.Dimstyle;
                Action<Func<Dimension>> add = make => { try { var d = make(); d.SetDatabaseDefaults(db); d.DimensionStyle = style; d.LayerId = lay; ms.AppendEntity(d); tr.AddNewlyCreatedDBObject(d, true); nDim++; } catch (System.Exception ex) { nFail++; if (firstErr == null) firstErr = ex.Message; } };
                Func<double, double, Point3d> P = (x, y) => new Point3d(x, y, 0);
                double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue; var allSides = new List<DimSeg>();
                foreach (var id in ids)
                {
                    var en = tr.GetObject(id, OpenMode.ForRead) as Entity; if (en == null) continue;
                    try { var ex = en.GeometricExtents; minx = Math.Min(minx, ex.MinPoint.X); miny = Math.Min(miny, ex.MinPoint.Y); maxx = Math.Max(maxx, ex.MaxPoint.X); maxy = Math.Max(maxy, ex.MaxPoint.Y); } catch { }
                    var circ = en as Circle; var arc = en as Arc; var ln = en as Line; var pl = en as AcPoly;
                    if (circ != null)
                    {
                        var c = circ.Center; double r = circ.Radius, k = Math.Sqrt(0.5);
                        if (ch.Diameter) add(() => new DiametricDimension(P(c.X - r * k, c.Y - r * k), P(c.X + r * k, c.Y + r * k), 0, "", style));
                        else add(() => new RadialDimension(c, P(c.X + r * k, c.Y + r * k), 2 * th, "", style));
                    }
                    else if (arc != null)
                    {
                        var c = arc.Center; var mid = arc.GetPointAtDist(arc.Length / 2); add(() => new RadialDimension(c, mid, 2 * th, "", style));
                        if (ch.ArcLen) { double dx = mid.X - c.X, dy = mid.Y - c.Y, dl = Math.Sqrt(dx * dx + dy * dy); var ap = P(mid.X + dx / dl * off, mid.Y + dy / dl * off); add(() => new ArcDimension(c, arc.StartPoint, arc.EndPoint, ap, "", style)); }
                    }
                    else
                    {
                        var verts = new List<double[]>(); bool closed = false;
                        if (ln != null) { verts.Add(new[] { ln.StartPoint.X, ln.StartPoint.Y, 0 }); verts.Add(new[] { ln.EndPoint.X, ln.EndPoint.Y, 0 }); }
                        else if (pl != null) { closed = pl.Closed; for (int i = 0; i < pl.NumberOfVertices; i++) { var v = pl.GetPoint2dAt(i); verts.Add(new[] { v.X, v.Y, pl.GetBulgeAt(i) }); } }
                        if (verts.Count < 2) continue;
                        var sides = DimMath.Sides(verts, closed, ch.MinLen, ch.Merge); allSides.AddRange(sides);
                        if (ch.Sides)
                            foreach (var s in sides)
                            {
                                if (s.Kind == 3) { var c = P(s.Cx, s.Cy); var mid = P(s.Mx, s.My); var sc = s; add(() => new RadialDimension(c, mid, 2 * th, "", style)); if (ch.ArcLen) { var ap = P(sc.Mx + sc.Nx * off, sc.My + sc.Ny * off); add(() => new ArcDimension(c, P(sc.X1, sc.Y1), P(sc.X2, sc.Y2), ap, "", style)); } continue; }
                                var a = P(s.X1, s.Y1); var b = P(s.X2, s.Y2); var at = P((s.X1 + s.X2) / 2 + s.Nx * off, (s.Y1 + s.Y2) / 2 + s.Ny * off);
                                if (s.Kind == 1) add(() => new RotatedDimension(0, a, b, at, "", style)); else if (s.Kind == 2) add(() => new RotatedDimension(Math.PI / 2, a, b, at, "", style)); else add(() => new AlignedDimension(a, b, at, "", style));
                            }
                        if (ch.Angles)
                        {
                            for (int i = 0; i < sides.Count; i++)
                            {
                                var s1 = sides[i]; var s2 = sides[(i + 1) % sides.Count]; if (!closed && i == sides.Count - 1) break; if (s1.Kind == 3 || s2.Kind == 3) continue;
                                if (Math.Abs(s1.X2 - s2.X1) > 1e-6 || Math.Abs(s1.Y2 - s2.Y1) > 1e-6) { nSkip++; continue; }
                                double vx = s1.X2, vy = s1.Y2, ux = s1.X1 - vx, uy = s1.Y1 - vy, wx = s2.X2 - vx, wy = s2.Y2 - vy, ul = Math.Sqrt(ux * ux + uy * uy), wl = Math.Sqrt(wx * wx + wy * wy);
                                double bx = ux / ul + wx / wl, by = uy / ul + wy / wl, bl = Math.Sqrt(bx * bx + by * by); if (bl < 1e-9) { nSkip++; continue; }
                                double rr = Math.Min(Math.Min(ul, wl) * 0.3, Math.Max(off, th * 3)); var ap = P(vx + bx / bl * rr, vy + by / bl * rr); var cc = P(vx, vy); var p1 = P(s1.X1, s1.Y1); var p2 = P(s2.X2, s2.Y2);
                                add(() => new Point3AngularDimension(cc, p1, p2, ap, "", style));
                            }
                        }
                    }
                }
                if (ch.Overall && allSides.Count > 0 && minx < maxx)
                {
                    if (!DimMath.HasFullSide(allSides, true, maxx - minx) || !ch.Sides) add(() => new RotatedDimension(0, P(minx, miny), P(maxx, miny), P(minx, miny - off - gap), "", style));
                    if (!DimMath.HasFullSide(allSides, false, maxy - miny) || !ch.Sides) add(() => new RotatedDimension(Math.PI / 2, P(minx, miny), P(minx, maxy), P(minx - off - gap, miny), "", style));
                }
                tr.Commit();
            }
            ed.WriteMessage("\n[B+] Dimensions: " + nDim + " created on layer BP-DIM" + (nFail > 0 ? "; " + nFail + " failed (" + firstErr + ")" : "") + (nSkip > 0 ? "; " + nSkip + " corner(s) skipped" : "") + Ar.T(". One UNDO removes them.") + "\n");
        }
    }
}
