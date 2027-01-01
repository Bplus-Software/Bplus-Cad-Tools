using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    static class AdjustCad
    {
        static string F(double v) { return v.ToString("F3", CultureInfo.InvariantCulture); }

        /// <summary>A point typed or picked, in world coordinates (the current UCS is applied).</summary>
        public static PromptStatus GetPt(Editor ed, string msg, bool allowNone, out Point3d p)
        {
            p = Point3d.Origin;
            var o = new PromptPointOptions(msg) { AllowNone = allowNone };
            var r = ed.GetPoint(o);
            if (r.Status == PromptStatus.OK) p = r.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            return r.Status;
        }

        /// <summary>Applies one matrix per object in a single transaction (one UNDO). replace: change the original in place; otherwise add a transformed copy on the layer.
        /// extra runs in the same transaction (for a table). Returns the number done; skipped counts objects that could not be changed (locked layer, unsupported type).</summary>
        public static int Apply(Document doc, IList<ObjectId> ids, IList<Matrix3d> ms, bool replace, string layer, Action<Transaction, BlockTableRecord, Database> extra, out int skipped)
        {
            skipped = 0; int done = 0; var db = doc.Database;
            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var msp = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                ObjectId lay = replace ? ObjectId.Null : SurveyCad.EnsureLayer(tr, db, layer, 3);
                for (int i = 0; i < ids.Count; i++)
                {
                    try
                    {
                        var en = tr.GetObject(ids[i], replace ? OpenMode.ForWrite : OpenMode.ForRead) as Entity; if (en == null) { if (replace) throw new InvalidOperationException(Ar.T("An object could not be opened; no in-place changes were committed.")); skipped++; continue; }
                        if (replace) en.TransformBy(ms[i]);
                        else { var c = en.GetTransformedCopy(ms[i]); c.LayerId = lay; msp.AppendEntity(c); tr.AddNewlyCreatedDBObject(c, true); }
                        done++;
                    }
                    catch (System.Exception ex) { if (replace) throw new InvalidOperationException(Ar.T("An object could not be opened or moved; no in-place changes were committed."), ex); skipped++; Log.Write("Orient/adjust skipped an object: " + ex.Message); }
                }
                if (extra != null) extra(tr, msp, db);
                tr.Commit();
            }
            return done;
        }

        /// <summary>An AutoCAD table: header row, then rows. Text height in drawing units.</summary>
        public static void AddTable(Transaction tr, BlockTableRecord msp, Database db, Point3d pos, string title, string[] header, IList<string[]> rows, string layer, double th)
        {
            var t = new Table(); t.SetDatabaseDefaults(db);
            try { t.TableStyle = db.Tablestyle; } catch { }
            int nc = header.Length; t.SetSize(rows.Count + 2, nc); t.Position = pos;
            t.LayerId = SurveyCad.EnsureLayer(tr, db, layer, 7);
            double rh = th * 2.0;
            for (int r = 0; r < rows.Count + 2; r++) t.Rows[r].Height = rh;
            var w = new double[nc];
            for (int c = 0; c < nc; c++) { int m = header[c].Length; foreach (var r in rows) m = Math.Max(m, r[c].Length); w[c] = Math.Max(th * 4, (m + 2) * th * 0.75); t.Columns[c].Width = w[c]; }
            try { t.MergeCells(CellRange.Create(t, 0, 0, 0, nc - 1)); } catch { }
            t.Cells[0, 0].TextString = title;
            for (int c = 0; c < nc; c++) t.Cells[1, c].TextString = header[c];
            for (int r = 0; r < rows.Count; r++) for (int c = 0; c < nc; c++) t.Cells[r + 2, c].TextString = rows[r][c];
            for (int r = 0; r < rows.Count + 2; r++) for (int c = 0; c < nc; c++) { try { t.Cells[r, c].TextHeight = th; t.Cells[r, c].Alignment = CellAlignment.MiddleCenter; } catch { } }
            t.GenerateLayout();
            msp.AppendEntity(t); tr.AddNewlyCreatedDBObject(t, true);
        }

        /// <summary>Saves rows as a csv file the user names. Returns the path, or null when cancelled.</summary>
        public static string SaveCsv(string title, string name, string[] header, IEnumerable<string[]> rows)
        {
            using (var d = new SaveFileDialog { Title = title, Filter = "CSV (*.csv)|*.csv|Text (*.txt)|*.txt", FileName = name })
            {
                if (d.ShowDialog() != DialogResult.OK) return null;
                bool tab = d.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase); string sep = tab ? "\t" : ",";
                Func<string, string> q = s => (s ?? "").IndexOfAny(new[] { ',', '"', '\n', '\r', '\t' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
                var sb = new StringBuilder(); sb.AppendLine(string.Join(sep, header.Select(q)));
                foreach (var r in rows) sb.AppendLine(string.Join(sep, r.Select(q)));
                File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(false)); return d.FileName;
            }
        }

        public static string SaveText(string title, string name, string text)
        {
            using (var d = new SaveFileDialog { Title = title, Filter = "Text (*.txt)|*.txt", FileName = name })
            { if (d.ShowDialog() != DialogResult.OK) return null; File.WriteAllText(d.FileName, text, new UTF8Encoding(false)); return d.FileName; }
        }

        /// <summary>Natural order of point numbers: 2 before 10, A2 before A10.</summary>
        public static int NaturalCompare(string a, string b)
        {
            a = a ?? ""; b = b ?? ""; int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j; while (i < a.Length && char.IsDigit(a[i])) i++; while (j < b.Length && char.IsDigit(b[j])) j++;
                    string x = a.Substring(si, i - si).TrimStart('0'), y = b.Substring(sj, j - sj).TrimStart('0');
                    if (x.Length != y.Length) return x.Length - y.Length; int c = string.CompareOrdinal(x, y); if (c != 0) return c;
                }
                else { int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j])); if (c != 0) return c; i++; j++; }
            }
            return (a.Length - i) - (b.Length - j);
        }
    }

    public partial class Commands
    {
        static Matrix3d RotShift(double rotRad, double sE, double sN, double dz)
        {
            return Matrix3d.Displacement(new Vector3d(sE, sN, dz)) * Matrix3d.Rotation(rotRad, Vector3d.ZAxis, Point3d.Origin);
        }
        static string Nm(CadPoint p, int i) { return string.IsNullOrEmpty(p.P.No) ? "#" + (i + 1) : p.P.No; }

        // ---------------- Orient plan (from Shift) ----------------

        static void OrientPolar(Document doc, ObjectId[] ids)
        {
            var ed = doc.Editor; PolarInput pi;
            if (!AdjustUi.Polar(ids.Length, out pi)) return;
            Point3d a; var st = AdjustCad.GetPt(ed, Ar.T("\nPick the plan point to move (use a snap): "), false, out a); if (st != PromptStatus.OK) return;
            double dE, dN; Orient.Polar(pi.Distance, pi.AzimuthDeg, out dE, out dN);
            var m = Matrix3d.Displacement(new Vector3d(dE, dN, pi.Dz)) * Matrix3d.Rotation(pi.RotationDeg * Math.PI / 180, Vector3d.ZAxis, a);
            int skipped; var ms = ids.Select(x => m).ToList();
            int n = AdjustCad.Apply(doc, ids, ms, pi.Replace, "BP-REAL", null, out skipped);
            ed.WriteMessage(Ar.T("\n[BPlus] Oriented ") + n + Ar.T(" object(s): moved ") + F2(pi.Distance) + Ar.T(" m at azimuth ") + Geo2D.Dms(pi.AzimuthDeg) + Ar.T(", level ") + F2(pi.Dz) + Ar.T(" m, rotation ") + F2(pi.RotationDeg) + Ar.T(" degrees. ") + (skipped > 0 ? skipped + Ar.T(" object(s) could not be changed (locked layer or unsupported type). ") : "") + Ar.T("UNDO reverses it.\n"));
        }

        static void OrientSeveral(Document doc, ObjectId[] ids)
        {
            var ed = doc.Editor; var local = new List<double[]>(); var real = new List<double[]>(); double rotRad = 0; bool askRot = true; var view = new OrientView { Objects = ids.Length };
            while (true)
            {
                // 1) vertices, each with its real coordinates
                while (true)
                {
                    int k = local.Count + 1; Point3d pv, pr;
                    if (AdjustCad.GetPt(ed, Ar.T("\nPick vertex ") + k + Ar.T(" on the plan (use an Endpoint or Node snap): "), false, out pv) != PromptStatus.OK) return;
                    if (AdjustCad.GetPt(ed, Ar.T("\nReal coordinates of vertex ") + k + Ar.T(" (type E,N or pick an existing real point): "), false, out pr) != PromptStatus.OK) return;
                    local.Add(new[] { pv.X, pv.Y }); real.Add(new[] { pr.X, pr.Y });
                    var ko = new PromptKeywordOptions(Ar.T("\nAnother vertex?"), "Yes Done") { AllowNone = true }; ko.Keywords.Default = "Done";
                    var kr = ed.GetKeywords(ko); if (kr.Status == PromptStatus.Cancel) return;
                    if (kr.Status == PromptStatus.OK && kr.StringResult == "Yes") continue;
                    break;
                }
                // 2) one vertex: shift only, ask what to do with rotation
                if (local.Count == 1)
                {
                    var ro = new PromptKeywordOptions(Ar.T("\nRotation reference"), "Keep Angle Second") { AllowNone = true }; ro.Keywords.Default = "Keep";
                    var rr = ed.GetKeywords(ro); if (rr.Status == PromptStatus.Cancel) return;
                    string w = rr.Status == PromptStatus.OK ? rr.StringResult : "Keep";
                    if (w == "Second") continue;
                    rotRad = 0;
                    if (w == "Angle")
                    {
                        var ao = new PromptDoubleOptions(Ar.T("\nRotation in degrees, counter-clockwise about the vertex: ")) { AllowNone = false, DefaultValue = 0, UseDefaultValue = true };
                        var ar = ed.GetDouble(ao); if (ar.Status != PromptStatus.OK) return; rotRad = ar.Value * Math.PI / 180;
                    }
                }
                // 3) result window; it can ask for more vertices
                bool again = false;
                while (true)
                {
                    OrientResult res;
                    try { res = local.Count == 1 ? Orient.FitOne(local[0], real[0], rotRad) : Orient.Fit(local, real); }
                    catch (ArgumentException ex) { ed.WriteMessage("\n[BPlus] " + Ar.T(ex.Message) + "\n"); again = true; local.RemoveAt(local.Count - 1); real.RemoveAt(real.Count - 1); break; }
                    FillOrientView(view, local, real, res);
                    string act = AdjustUi.OrientResult(view);
                    if (act == null) return;
                    if (act == "add") { again = true; break; }
                    if (act == "export") { ExportOriented(doc, ids, res); continue; }
                    // apply
                    Point3d ins = Point3d.Origin;
                    if (view.Table && AdjustCad.GetPt(ed, Ar.T("\nPick the insertion point of the table: "), false, out ins) != PromptStatus.OK) return;
                    var m = RotShift(res.RotationRad, res.ShiftE, res.ShiftN, 0); var ms = ids.Select(x => m).ToList(); int skipped;
                    Action<Transaction, BlockTableRecord, Database> extra = null;
                    if (view.Table)
                    {
                        var rows = view.Rows.Select(r => r).ToList(); double th = Config.TextH();
                        extra = (tr, msp, db) => AdjustCad.AddTable(tr, msp, db, ins, "Orient plan: control points", new[] { "#", "Plan E", "Plan N", "Real E", "Real N", "Resid. (m)" }, rows, "BP-TABLE", th);
                    }
                    int n = AdjustCad.Apply(doc, ids, ms, view.Replace, "BP-REAL", extra, out skipped);
                    ed.WriteMessage(Ar.T("\n[BPlus] Oriented ") + n + Ar.T(" object(s): rotation ") + AdjustUi.Dms(res.RotationDeg) + Ar.T(", shift ") + F2(res.ShiftE) + ", " + F2(res.ShiftN) + Ar.T(", scale 1. ") + (view.Replace ? Ar.T("Originals replaced. ") : Ar.T("Originals kept, corrected copies on layer BP-REAL. ")) + (skipped > 0 ? skipped + Ar.T(" object(s) could not be changed (locked layer or unsupported type). ") : "") + Ar.T("UNDO reverses it.\n"));
                    if (view.SetCs) try { doc.SendStringToExecute("BPGMAPCS ", true, false, false); } catch { }
                    return;
                }
                if (!again) return;
            }
        }

        static void FillOrientView(OrientView v, List<double[]> local, List<double[]> real, OrientResult r)
        {
            v.Rows.Clear();
            for (int i = 0; i < local.Count; i++)
                v.Rows.Add(new[] { (i + 1).ToString(), F2(local[i][0]), F2(local[i][1]), F2(real[i][0]), F2(real[i][1]), F2(r.Residual[i]) });
            v.Rotation = AdjustUi.Dms(r.RotationDeg); v.Shift = "dE " + F2(r.ShiftE) + "  dN " + F2(r.ShiftN);
            if (local.Count < 2 || double.IsNaN(r.ImpliedScale)) { v.ScaleCheck = Ar.T("Scale check: needs two or more vertices."); v.ScaleWarn = false; }
            else
            {
                double ppm = (r.ImpliedScale - 1) * 1e6;
                if (Math.Abs(ppm) > 20) { v.ScaleCheck = Ar.T("Scale check: the vertices imply ") + r.ImpliedScale.ToString("F6", CultureInfo.InvariantCulture) + " (" + AdjustUi.Sg(ppm, "F0") + " ppm), " + Ar.T("NOT applied."); v.ScaleWarn = true; }
                else { v.ScaleCheck = Ar.T("Scale check: the vertices agree with scale 1 (") + AdjustUi.Sg(ppm, "F0") + " ppm)."; v.ScaleWarn = false; }
            }
        }

        static void ExportOriented(Document doc, ObjectId[] ids, OrientResult res)
        {
            var pts = SurveyCad.Collect(doc, new HashSet<ObjectId>(ids));
            if (pts.Count == 0) { doc.Editor.WriteMessage(Ar.T("\n[BPlus] No points in the selected objects to export.\n")); return; }
            var rows = pts.Select(c => { double e, n; res.Apply(c.P.E, c.P.N, out e, out n); return new[] { c.P.No ?? "", F2(e), F2(n), c.P.HasZ ? F2(c.P.Z) : "", c.P.Desc ?? "" }; });
            string path = AdjustCad.SaveCsv("Export oriented points", "oriented-points.csv", new[] { "Point", "Easting", "Northing", "Elevation", "Description" }, rows);
            if (path != null) doc.Editor.WriteMessage(Ar.T("\n[BPlus] Exported ") + pts.Count + Ar.T(" point(s) to ") + path + "\n");
        }

        // ---------------- Traverse adjustment ----------------

        [CommandMethod("BPTRAVERSE")]
        public static void Traverse() { Guard("BPTRAVERSE", TraverseRun); }

        static void TraverseRun()
        {
            var doc = Doc; var ed = doc.Editor; var ids = new List<ObjectId>(); double[] end = null; var v = new TraverseView(); var cad = new Dictionary<ObjectId, CadPoint>();
            TraverseResult res = null; List<CadPoint> pts = new List<CadPoint>();
            while (true)
            {
                pts = ids.Where(i => cad.ContainsKey(i)).Select(i => cad[i]).ToList(); res = null; v.Rows.Clear(); v.Message = ""; v.CanApply = false;
                v.Points = pts.Count.ToString(); v.EndText = end == null ? "" : F2(end[0]) + ", " + F2(end[1]);
                v.Length = v.Misclosure = v.Linear = v.Precision = "";
                if (pts.Count < 3) v.Message = Ar.T("Pick at least 3 points in order.");
                else if (!v.Closed && end == null) v.Message = Ar.T("Open traverse: pick the known end point.");
                else
                {
                    try
                    {
                        res = Adjust.Bowditch(pts.Select(p => new[] { p.P.E, p.P.N }).ToList(), v.Closed ? null : end);
                        v.CanApply = true; v.Length = F2(res.TotalLength) + " m"; v.Misclosure = AdjustUi.Sg(res.MisE) + " / " + AdjustUi.Sg(res.MisN) + " m"; v.Linear = F2(res.LinearMisclosure) + " m";
                        v.Precision = double.IsPositiveInfinity(res.Precision) ? Ar.T("no misclosure") : "1 : " + Math.Round(res.Precision).ToString("N0", CultureInfo.InvariantCulture);
                        for (int i = 0; i < pts.Count; i++) v.Rows.Add(new[] { Nm(pts[i], i), AdjustUi.Sg(res.Correction[i][0]), AdjustUi.Sg(res.Correction[i][1]), F2(res.Adjusted[i][0]), F2(res.Adjusted[i][1]) });
                    }
                    catch (ArgumentException ex) { v.Message = Ar.T(ex.Message); }
                }
                string act = AdjustUi.Traverse(v); if (act == null) return;
                if (act == "recalc") continue;
                if (act == "pick")
                {
                    ids.Clear(); cad.Clear(); var picked = new List<ObjectId>();
                    while (true)
                    {
                        var po = new PromptEntityOptions("x") { AllowNone = true };
                        po.SetRejectMessage(Ar.T("\nThat is not a point.")); po.AddAllowedClass(typeof(Entity), false); po.Keywords.Add("Undo");
                        po.Message = Ar.T("\nPick traverse point ") + (picked.Count + 1) + Ar.T(" (Enter to finish) ") + po.Keywords.GetDisplayString(true);
                        var pr = ed.GetEntity(po);
                        if (pr.Status == PromptStatus.None) break; if (pr.Status == PromptStatus.Cancel) { picked.Clear(); break; }
                        if (pr.Status == PromptStatus.Keyword) { if (picked.Count > 0) picked.RemoveAt(picked.Count - 1); continue; }
                        if (pr.Status != PromptStatus.OK) continue;
                        if (picked.Contains(pr.ObjectId)) { ed.WriteMessage(Ar.T("\nThat point is already picked. For a closed loop the last point is a separate point at the computed return position.\n")); continue; }
                        if (SurveyCad.Collect(doc, new List<ObjectId> { pr.ObjectId }).Count == 0) { ed.WriteMessage(Ar.T("\nThat is not a point.\n")); continue; }
                        picked.Add(pr.ObjectId);
                    }
                    if (picked.Count > 0)
                    {
                        var all = SurveyCad.Collect(doc, new HashSet<ObjectId>(picked)); foreach (var c in all) cad[c.Id] = c; ids.AddRange(picked.Where(i => cad.ContainsKey(i)));
                    }
                    continue;
                }
                if (act == "end")
                {
                    Point3d p; if (AdjustCad.GetPt(ed, Ar.T("\nKnown end point (type E,N or pick): "), false, out p) == PromptStatus.OK) end = new[] { p.X, p.Y };
                    continue;
                }
                if (res == null) continue;
                if (act == "export")
                {
                    var rows = pts.Select((p, i) => new[] { p.P.No ?? "", F2(res.Adjusted[i][0]), F2(res.Adjusted[i][1]), p.P.HasZ ? F2(p.P.Z) : "", p.P.Desc ?? "" });
                    string path = AdjustCad.SaveCsv("Export adjusted points", "adjusted-points.csv", new[] { "Point", "Easting", "Northing", "Elevation", "Description" }, rows);
                    if (path != null) ed.WriteMessage(Ar.T("\n[BPlus] Exported ") + pts.Count + Ar.T(" point(s) to ") + path + "\n");
                    continue;
                }
                if (act == "apply")
                {
                    Point3d ins = Point3d.Origin;
                    if (v.Table && AdjustCad.GetPt(ed, Ar.T("\nPick the insertion point of the table: "), false, out ins) != PromptStatus.OK) continue;
                    var idl = pts.Select(p => p.Id).ToList(); var ms = pts.Select((p, i) => Matrix3d.Displacement(new Vector3d(res.Correction[i][0], res.Correction[i][1], 0))).ToList(); int skipped;
                    Action<Transaction, BlockTableRecord, Database> extra = null;
                    if (v.Table)
                    {
                        var trows = pts.Select((p, i) => new[] { Nm(p, i), F2(p.P.E), F2(p.P.N), F2(res.Adjusted[i][0]), F2(res.Adjusted[i][1]), AdjustUi.Sg(res.Correction[i][0]), AdjustUi.Sg(res.Correction[i][1]) }).ToList(); double th = Config.TextH();
                        extra = (tr, msp, db) => AdjustCad.AddTable(tr, msp, db, ins, "Traverse adjustment (Bowditch)", new[] { "Pt", "Original E", "Original N", "Adjusted E", "Adjusted N", "dE", "dN" }, trows, "BP-TABLE", th);
                    }
                    int n = AdjustCad.Apply(doc, idl, ms, v.Replace, "BP-ADJ", extra, out skipped);
                    ed.WriteMessage(Ar.T("\n[BPlus] Traverse adjusted: ") + n + Ar.T(" point(s), misclosure ") + F2(res.LinearMisclosure) + " m, " + v.Precision + ". " + (v.Replace ? Ar.T("Originals moved. ") : Ar.T("Originals kept, adjusted points on layer BP-ADJ. ")) + (skipped > 0 ? skipped + Ar.T(" point(s) could not be changed (locked layer or unsupported type). ") : "") + Ar.T("UNDO reverses it.\n"));
                    return;
                }
            }
        }

        // ---------------- Scale factor ----------------

        [CommandMethod("BPSCALEFACTOR")]
        public static void ScaleFactorCmd() { Guard("BPSCALEFACTOR", ScaleRun); }

        static List<CadPoint> SelectPoints(Document doc, string prompt)
        {
            var psr = Sel.Get(doc.Editor, new PromptSelectionOptions { MessageForAdding = Ar.T(prompt) }, "POINT,AECC_COGO_POINT"); if (psr.Status != PromptStatus.OK) return null;
            return SurveyCad.Collect(doc, new HashSet<ObjectId>(psr.Value.GetObjectIds()));
        }

        static void ScaleRun()
        {
            var doc = Doc; var ed = doc.Editor; var v = new ScaleView(); List<CadPoint> A = new List<CadPoint>(), D = new List<CadPoint>(), Fd = new List<CadPoint>();
            double factor = 1; double[] basePt = null; string report = "";
            while (true)
            {
                v.CanScale = false; v.Good = false; v.LegRows.Clear(); v.ResRows.Clear(); v.NoteA = v.NoteB = ""; v.FactorA = v.FactorB = ""; report = "";
                if (!v.TabB) report = ComputeScaleA(doc, A, v, out factor, out basePt); else report = ComputeScaleB(D, Fd, v, out factor, out basePt);
                string act = AdjustUi.ScaleFactor(v); if (act == null) return;
                switch (act)
                {
                    case "tab": case "calc": break;
                    case "selA": { var s = SelectPoints(doc, "\nSelect the points: "); if (s != null) { s.Sort((x, y) => AdjustCad.NaturalCompare(x.P.No, y.P.No)); A = s; } break; }
                    case "selD": { var s = SelectPoints(doc, "\nSelect the DRAWING points: "); if (s != null) D = s; break; }
                    case "selF": { var s = SelectPoints(doc, "\nSelect the FIELD points: "); if (s != null) Fd = s; break; }
                    case "report": { string p = AdjustCad.SaveText("Save the scale factor report", "scale-factor.txt", report); if (p != null) ed.WriteMessage(Ar.T("\n[BPlus] Report saved to ") + p + "\n"); break; }
                    case "scale":
                        {
                            if (!v.CanScale || basePt == null) break;
                            var psr = Sel.Get(ed, new PromptSelectionOptions { MessageForAdding = Ar.T("\nSelect the objects to scale: ") }, null); if (psr.Status != PromptStatus.OK) break;
                            var m = Matrix3d.Scaling(factor, new Point3d(basePt[0], basePt[1], 0)); int n = 0, sk = 0;
                            using (doc.LockDocument()) using (var tr = doc.Database.TransactionManager.StartTransaction())
                            {
                                foreach (var id in psr.Value.GetObjectIds())
                                {
                                    var en = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                                    if (en == null) throw new InvalidOperationException(Ar.T("An object could not be opened; no in-place changes were committed."));
                                    en.TransformBy(m); n++;
                                }
                                tr.Commit();
                            }
                            ed.WriteMessage(Ar.T("\n[BPlus] Scaled ") + n + Ar.T(" object(s) by ") + factor.ToString("F8", CultureInfo.InvariantCulture) + Ar.T(" about the first point. ") + (sk > 0 ? sk + Ar.T(" could not be changed. ") : "") + Ar.T("UNDO reverses it.\n"));
                            break;
                        }
                }
            }
        }

        static string ComputeScaleA(Document doc, List<CadPoint> A, ScaleView v, out double factor, out double[] basePt)
        {
            factor = 1; basePt = null; v.PointsA = A.Count.ToString(); v.CsName = ""; v.MeanZ = "";
            var db = doc.Database; CsProvider prov = null;
            try { prov = DrawingCs.Get(db); } catch (System.Exception e) { Log.Write("Scale factor: coordinate system read failed: " + e.Message); }
            if (prov == null) { v.CsName = Ar.T("none"); v.NoteA = Ar.T("The drawing has no coordinate system. Set it first with the Coordinate system button."); return "No coordinate system."; }
            v.CsName = prov.Description ?? "";
            if (A.Count < 2) { v.NoteA = Ar.T("Select at least two points."); return "Select at least two points."; }
            double u = DrawingCs.LengthToMetre(db); var sb = new StringBuilder();
            double zsum = 0; int zc = 0; foreach (var p in A) if (p.P.HasZ && Math.Abs(p.P.Z) > 1e-9) { zsum += p.P.Z; zc++; }
            double h = zc > 0 ? zsum / zc * u : 0; v.MeanZ = zc > 0 ? h.ToString("F2", CultureInfo.InvariantCulture) + " m" : Ar.T("none (all Z are 0): elevation not applied");
            double sg = 0, sgr = 0; sb.AppendLine("Scale factor, grid to ground"); sb.AppendLine("Coordinate system: " + v.CsName); sb.AppendLine("Mean elevation used: " + h.ToString("F2", CultureInfo.InvariantCulture) + " m (height above the ellipsoid assumed; geoid height not applied)");
            try
            {
                for (int i = 0; i + 1 < A.Count; i++)
                {
                    double g = Geo2D.Distance(A[i].P.E, A[i].P.N, A[i + 1].P.E, A[i + 1].P.N) * u; if (g < 1e-6) continue;
                    double lo1, la1, lo2, la2; prov.ToLonLat(A[i].P.E, A[i].P.N, out lo1, out la1); prov.ToLonLat(A[i + 1].P.E, A[i + 1].P.N, out lo2, out la2);
                    double gr; double f = GridGround.Factor(g, lo1, la1, lo2, la2, h, out gr); sg += g; sgr += gr;
                    string nm = Nm(A[i], i) + "-" + Nm(A[i + 1], i + 1); string row = nm + "  grid " + g.ToString("F4", CultureInfo.InvariantCulture) + "  ground " + gr.ToString("F4", CultureInfo.InvariantCulture) + "  factor " + f.ToString("F8", CultureInfo.InvariantCulture);
                    v.LegRows.Add(new[] { nm, g.ToString("F4", CultureInfo.InvariantCulture), gr.ToString("F4", CultureInfo.InvariantCulture), f.ToString("F8", CultureInfo.InvariantCulture), AdjustUi.Sg((f - 1) * 1e6, "F1") }); sb.AppendLine(row);
                }
            }
            catch (System.Exception e) { Log.Write("Scale factor A: " + e); v.NoteA = Ar.T("Could not convert the points to longitude and latitude: ") + e.Message; return "Conversion failed."; }
            if (sg <= 0) { v.NoteA = Ar.T("The points are all at the same place."); return "No distance."; }
            factor = sgr / sg; v.FactorA = factor.ToString("F8", CultureInfo.InvariantCulture) + "  (" + AdjustUi.Sg((factor - 1) * 1e6, "F1") + " ppm)"; v.CanScale = true; v.Good = true; basePt = new[] { A[0].P.E, A[0].P.N };
            v.NoteA = Ar.T("The height is used as the height above the ellipsoid (the geoid height is not applied).");
            if (Math.Abs(factor - 1) > 1e-3) { v.NoteA += " " + Ar.T("The factor is far from 1: check the coordinate system and the drawing units."); v.Good = false; }
            sb.AppendLine("Combined scale factor (grid to ground, weighted by length): " + factor.ToString("F8", CultureInfo.InvariantCulture) + " (" + ((factor - 1) * 1e6).ToString("F1", CultureInfo.InvariantCulture) + " ppm)");
            return sb.ToString();
        }

        static string ComputeScaleB(List<CadPoint> D, List<CadPoint> Fd, ScaleView v, out double factor, out double[] basePt)
        {
            factor = 1; basePt = null; v.Pairs = "";
            var fmap = new Dictionary<string, CadPoint>(); foreach (var p in Fd) if (!string.IsNullOrEmpty(p.P.No) && !fmap.ContainsKey(p.P.No)) fmap[p.P.No] = p;
            var dd = new List<double[]>(); var ff = new List<double[]>(); var names = new List<string>(); CadPoint firstD = null;
            foreach (var p in D) { CadPoint q; if (!string.IsNullOrEmpty(p.P.No) && fmap.TryGetValue(p.P.No, out q)) { dd.Add(new[] { p.P.E, p.P.N }); ff.Add(new[] { q.P.E, q.P.N }); names.Add(p.P.No); if (firstD == null) firstD = p; } }
            v.Pairs = dd.Count + " of " + D.Count + (Fd.Count > 0 ? " (field points: " + Fd.Count + ")" : "");
            if (dd.Count < 2) { v.NoteB = Ar.T("Select the drawing points and the field points: at least two with the same point number."); return "Fewer than two matching points."; }
            SimilarityResult r;
            try { r = Similarity.Fit(dd, ff); } catch (ArgumentException e) { v.NoteB = Ar.T(e.Message); return e.Message; }
            factor = r.Scale; basePt = new[] { firstD.P.E, firstD.P.N }; v.CanScale = true; v.Good = true;
            v.FactorB = r.Scale.ToString("F8", CultureInfo.InvariantCulture) + "  (" + AdjustUi.Sg((r.Scale - 1) * 1e6, "F1") + " ppm)"; v.RotationB = AdjustUi.Dms(r.RotationRad * 180 / Math.PI);
            v.ShiftB = AdjustUi.Sg(r.ShiftE) + ", " + AdjustUi.Sg(r.ShiftN) + " m"; v.MaxRes = names[r.MaxIndex] + "  " + r.MaxResidual.ToString("F3", CultureInfo.InvariantCulture) + " m";
            var sb = new StringBuilder(); sb.AppendLine("Scale factor, drawing vs field (field / drawing)"); sb.AppendLine("Pairs matched by point number: " + dd.Count);
            sb.AppendLine("Scale factor: " + r.Scale.ToString("F8", CultureInfo.InvariantCulture) + " (" + ((r.Scale - 1) * 1e6).ToString("F1", CultureInfo.InvariantCulture) + " ppm)"); sb.AppendLine("Rotation: " + v.RotationB); sb.AppendLine("Shift: " + v.ShiftB);
            for (int i = 0; i < names.Count; i++) { v.ResRows.Add(new[] { names[i], AdjustUi.Sg(r.ResidualE[i]), AdjustUi.Sg(r.ResidualN[i]), r.Residual[i].ToString("F3", CultureInfo.InvariantCulture) }); sb.AppendLine(names[i] + "  " + AdjustUi.Sg(r.ResidualE[i]) + "  " + AdjustUi.Sg(r.ResidualN[i])); }
            v.NoteB = dd.Count == 2 ? Ar.T("With two pairs the fit is exact: the residuals are 0 and say nothing about quality.") : Ar.T("Residuals are after the best-fit rotation, shift and scale.");
            return sb.ToString();
        }
    }
}
