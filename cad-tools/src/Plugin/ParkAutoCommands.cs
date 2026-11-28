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
using ColorMethod = Autodesk.AutoCAD.Colors.ColorMethod;
using AcColor = Autodesk.AutoCAD.Colors.Color;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcPoly = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace BPlus.LiveMap
{
    sealed class AutoParkChoice { public ParkPreset Stall; public double Aisle = 6, Setback = 0.5, AccWidth = 3.6, Angle = double.NaN; public int Accessible = 2; public bool Numbers = true, Summary = true; }

    static class ParkAutoUi
    {
        static string N(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
        static TextBox Tb(string t, int x, int y, int w) { var b = new TextBox { Left = x, Top = y, Width = w, Text = t, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(b); return b; }

        public static AutoParkChoice Ask(double area, int obstacles, List<ParkPreset> pr, Func<AutoParkChoice, AutoParkResult> calc)
        {
            AutoParkChoice res = null;
            using (var f = Theme.Base("B+ CAD Tools - Auto parking", 540, 470))
            {
                f.Controls.Add(Theme.Lbl("Area " + area.ToString("F1", CultureInfo.InvariantCulture) + " m2, obstacles: " + obstacles, 16, 12, 500, true));
                var rb = new RadioButton[3];
                for (int i = 0; i < 3; i++) { rb[i] = new RadioButton { Left = 16, Top = 38 + i * 26, Width = 500, Height = 24, ForeColor = Theme.Text, BackColor = Color.Transparent, Checked = i == 1, Text = pr[i].Name + ":  " + N(pr[i].Width) + " x " + N(pr[i].Length) + " m" }; f.Controls.Add(rb[i]); }
                f.Controls.Add(Theme.Lbl("Stall width", 16, 124, 110)); var w = Tb(N(pr[1].Width), 130, 121, 60); f.Controls.Add(w);
                f.Controls.Add(Theme.Lbl("Stall length", 200, 124, 110)); var l = Tb(N(pr[1].Length), 314, 121, 60); f.Controls.Add(l);
                f.Controls.Add(Theme.Lbl("Aisle width", 16, 154, 110)); var a = Tb(N(6.0), 130, 151, 60); f.Controls.Add(a);
                f.Controls.Add(Theme.Lbl("Setback from the edge", 200, 154, 150)); var sb = Tb("0.5", 354, 151, 60); f.Controls.Add(sb);
                f.Controls.Add(Theme.Lbl("m", 420, 154, 30, true));
                f.Controls.Add(Theme.Lbl("Accessible stalls (number)", 16, 184, 200)); var acc = Tb("2", 220, 181, 50); f.Controls.Add(acc);
                f.Controls.Add(Theme.Lbl("They go at the row ends, at the start and at the end.", 16, 208, 500, true));
                Action fillFromType = () => { int t = rb[0].Checked ? 0 : rb[1].Checked ? 1 : 2; w.Text = N(pr[t].Width); l.Text = N(pr[t].Length); a.Text = N(pr[t].Aisle); };
                for (int i = 0; i < 3; i++) rb[i].CheckedChanged += (s, e) => fillFromType();
                var autoDir = new RadioButton { Left = 16, Top = 4, Width = 300, Text = "Best direction (tries several)", Checked = true, ForeColor = Theme.Text, BackColor = Color.Transparent };
                var fixDir = new RadioButton { Left = 16, Top = 28, Width = 200, Text = "Row angle (degrees)", ForeColor = Theme.Text, BackColor = Color.Transparent };
                var ang = Tb("0", 220, 26, 60, true); ang.Enabled = false; fixDir.CheckedChanged += (s, e) => ang.Enabled = fixDir.Checked;
                var aw = Tb("3.6", 220, 56, 60, true); var awl = Theme.Lbl("Accessible stall width", 16, 59, 190);
                var num = new CheckBox { Left = 16, Top = 84, Width = 480, Text = "Number the stalls", Checked = true, ForeColor = Theme.Text, BackColor = Color.Transparent };
                var sum = new CheckBox { Left = 16, Top = 108, Width = 480, Text = "Add a summary table", Checked = true, ForeColor = Theme.Text, BackColor = Color.Transparent };
                var adv = new Panel { Left = 0, Top = 270, Width = 530, Height = 136, BackColor = Color.Transparent, Visible = SectionUi.AdvOpen };
                adv.Controls.AddRange(new Control[] { autoDir, fixDir, ang, aw, awl, num, sum }); f.Controls.Add(adv);
                var advBtn = Theme.Btn("Advanced options  (show)", 16, 232, 220); f.Controls.Add(advBtn);
                var info = new Label { Left = 16, Top = 276, Width = 500, Height = 40, ForeColor = Color.FromArgb(255, 150, 120), BackColor = Color.Transparent }; f.Controls.Add(info);
                var prev = Theme.Btn("Count preview", 16, 326, 140); var ok = Theme.Btn("Draw", 330, 326, 90, true); var cancel = Theme.Btn("Cancel", 428, 326, 90);
                Action<bool> setAdv = open => { SectionUi.AdvOpen = open; adv.Visible = open; int d0 = open ? 136 : 0; info.Top = 276 + d0; foreach (var c in new Control[] { prev, ok, cancel }) c.Top = 326 + d0; f.Height = 470 + d0; advBtn.Text = Ar.T(open ? "Advanced options  (hide)" : "Advanced options  (show)"); };
                advBtn.Click += (s, e) => setAdv(!SectionUi.AdvOpen); setAdv(SectionUi.AdvOpen);
                Func<AutoParkChoice> read = () =>
                {
                    double wv, lv, av, sv, awv, an = double.NaN; int ac;
                    if (!Theme.TryNum(w.Text, out wv) || wv <= 0 || wv > 20 || !Theme.TryNum(l.Text, out lv) || lv <= 0 || lv > 30) { info.Text = Ar.T("Stall width and length: numbers above 0."); return null; }
                    if (!Theme.TryNum(a.Text, out av) || av < 0 || av > 30 || !Theme.TryNum(sb.Text, out sv) || sv < 0 || sv > 10) { info.Text = Ar.T("Aisle and setback: numbers, 0 or more."); return null; }
                    if (!int.TryParse(acc.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ac) || ac < 0 || ac > 200) { info.Text = Ar.T("Accessible stalls: a whole number from 0 to 200."); return null; }
                    if (!Theme.TryNum(aw.Text, out awv) || awv < 2 || awv > 8) { info.Text = Ar.T("Accessible stall width: 2 to 8 m."); return null; }
                    if (fixDir.Checked) { if (!Theme.TryNum(ang.Text, out an)) { info.Text = Ar.T("Row angle: a number."); return null; } }
                    int t = rb[0].Checked ? 0 : rb[1].Checked ? 1 : 2; var p = pr[t].Copy(); p.Width = wv; p.Length = lv; p.Aisle = av;
                    info.Text = "";
                    return new AutoParkChoice { Stall = p, Aisle = av, Setback = sv, AccWidth = awv, Angle = an, Accessible = ac, Numbers = num.Checked, Summary = sum.Checked };
                };
                prev.Click += (s, e) =>
                {
                    var c = read(); if (c == null) return;
                    try { prev.Enabled = false; f.Cursor = Cursors.WaitCursor; var r = calc(c); info.ForeColor = Color.FromArgb(150, 220, 160); info.Text = Ar.T("Fits: ") + r.Stalls.Count + Ar.T(" stalls, of them accessible: ") + r.AccessibleCount + Ar.T(". Row angle: ") + r.Angle.ToString("0.#", CultureInfo.InvariantCulture) + Ar.T(" degrees."); }
                    catch (System.Exception ex) { info.ForeColor = Color.FromArgb(255, 150, 120); info.Text = ex.Message; }
                    finally { prev.Enabled = true; f.Cursor = Cursors.Default; }
                };
                ok.Click += (s, e) => { var c = read(); if (c == null) return; res = c; f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { prev, ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                AcApp.ShowModalDialog(f);
            }
            return res;
        }
        static TextBox Tb(string t, int x, int y, int w, bool dummy) { return Tb(t, x, y, w); }
    }

    public partial class Commands
    {
        static double[] PolyPts(AcPoly pl)
        {
            var l = new List<double>(); int n = pl.NumberOfVertices; int segs = pl.Closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                if (pl.GetSegmentType(i) == SegmentType.Arc) { for (int k = 0; k < 12; k++) { var p = pl.GetPointAtParameter(i + k / 12.0); l.Add(p.X); l.Add(p.Y); } }
                else { var p = pl.GetPoint2dAt(i); l.Add(p.X); l.Add(p.Y); }
            }
            return l.ToArray();
        }

        [CommandMethod("BPPARKAUTO")]
        public static void ParkAuto()
        {
            Guard("BPPARKAUTO", () =>
            {
                var doc = Doc; var ed = doc.Editor; var db = doc.Database;
                var eo = new PromptEntityOptions(Ar.T("\nSelect the closed polyline of the parking area: ")); eo.SetRejectMessage(Ar.T("\nOnly a closed polyline.")); eo.AddAllowedClass(typeof(AcPoly), true);
                var er = ed.GetEntity(eo); if (er.Status != PromptStatus.OK) return;
                double[] boundary; var obstacles = new List<double[]>();
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var pl = (AcPoly)tr.GetObject(er.ObjectId, OpenMode.ForRead);
                    if (!pl.Closed) { ed.WriteMessage(Ar.T("\n[B+] The polyline must be closed.\n")); return; }
                    boundary = PolyPts(pl); tr.Commit();
                }
                var so = new PromptSelectionOptions { MessageForAdding = Ar.T("\nSelect closed polylines to keep clear (islands, trees, buildings), or press Enter to skip: ") };
                var sr = ed.GetSelection(so, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") }));
                if (sr.Status == PromptStatus.OK)
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        foreach (var id in sr.Value.GetObjectIds()) { if (id == er.ObjectId) continue; var pl = tr.GetObject(id, OpenMode.ForRead) as AcPoly; if (pl != null && pl.Closed) obstacles.Add(PolyPts(pl)); }
                        tr.Commit();
                    }
                Func<AutoParkChoice, AutoParkInput> mk = c => { var i = new AutoParkInput { Boundary = boundary, Stall = c.Stall, Aisle = c.Aisle, Setback = c.Setback, Angle = c.Angle, Accessible = c.Accessible, AccessibleWidth = c.AccWidth }; i.Obstacles.AddRange(obstacles); return i; };
                var ch = ParkAutoUi.Ask(ParkingAuto.Area(boundary), obstacles.Count, ParkingUi.Presets(), c => ParkingAuto.Run(mk(c)));
                if (ch == null) return;
                var r = ParkingAuto.Run(mk(ch));
                if (r.Stalls.Count == 0) { ed.WriteMessage(Ar.T("\n[B+] No stall fits in this area with these sizes.\n")); return; }
                double th = Math.Min(Config.TextHeight, Math.Max(0.3, ch.Stall.Width * 0.5));
                using (doc.LockDocument())
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var lay = SurveyCad.EnsureLayer(tr, db, "B+_PARKING", 3);
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                    Action<Entity> add = en => { en.LayerId = lay; ms.AppendEntity(en); tr.AddNewlyCreatedDBObject(en, true); };
                    int no = 0;
                    foreach (var s in r.Stalls)
                    {
                        var pl = new AcPoly(); for (int k = 0; k < 4; k++) pl.AddVertexAt(k, new Point2d(s.C[k * 2], s.C[k * 2 + 1]), 0, 0, 0); pl.Closed = true;
                        pl.Color = s.Accessible ? AcColor.FromColorIndex(ColorMethod.ByAci, 5) : AcColor.FromColorIndex(ColorMethod.ByLayer, 256); add(pl); no++;
                        if (ch.Numbers)
                        {
                            double cx = (s.C[0] + s.C[2] + s.C[4] + s.C[6]) / 4, cy = (s.C[1] + s.C[3] + s.C[5] + s.C[7]) / 4;
                            add(new DBText { TextString = no.ToString(CultureInfo.InvariantCulture), Height = th, HorizontalMode = TextHorizontalMode.TextCenter, VerticalMode = TextVerticalMode.TextVerticalMid, Position = new Point3d(cx, cy, 0), AlignmentPoint = new Point3d(cx, cy, 0) });
                        }
                    }
                    if (ch.Summary)
                    {
                        double maxX = double.MinValue, maxY = double.MinValue; for (int i = 0; i < boundary.Length; i += 2) { maxX = Math.Max(maxX, boundary[i]); maxY = Math.Max(maxY, boundary[i + 1]); }
                        var rows = new List<string[]> {
                            new[] { Ar.T("Parking summary"), "" },
                            new[] { Ar.T("Stall type"), ch.Stall.Name + "  " + ch.Stall.Width.ToString("0.##", CultureInfo.InvariantCulture) + " x " + ch.Stall.Length.ToString("0.##", CultureInfo.InvariantCulture) + " m" },
                            new[] { Ar.T("Regular stalls"), r.Standard.ToString(CultureInfo.InvariantCulture) },
                            new[] { Ar.T("Accessible stalls"), r.AccessibleCount.ToString(CultureInfo.InvariantCulture) },
                            new[] { Ar.T("Total stalls"), r.Stalls.Count.ToString(CultureInfo.InvariantCulture) },
                            new[] { Ar.T("Area (m2)"), r.BoundaryArea.ToString("F1", CultureInfo.InvariantCulture) },
                            new[] { Ar.T("Area per stall (m2)"), ((r.BoundaryArea - r.ObstacleArea) / r.Stalls.Count).ToString("F1", CultureInfo.InvariantCulture) } };
                        bool done = false;
                        try
                        {
                            var t = new Table(); t.TableStyle = db.Tablestyle; t.SetSize(rows.Count, 2); t.Position = new Point3d(maxX + 5 * th, maxY, 0);
                            t.SetRowHeight(th * 2.2); t.SetColumnWidth(th * 14);
                            for (int i = 0; i < rows.Count; i++) for (int j = 0; j < 2; j++) { t.Cells[i, j].TextString = rows[i][j]; t.Cells[i, j].TextHeight = th; }
                            t.GenerateLayout(); add(t); done = true;
                        }
                        catch (System.Exception ex) { Log.Write("BPPARKAUTO table: " + ex.Message); }
                        if (!done) add(new MText { Contents = string.Join("\\P", rows.Select(x => x[0] + (x[1] == "" ? "" : ": " + x[1]))), TextHeight = th, Location = new Point3d(maxX + 5 * th, maxY, 0) });
                    }
                    tr.Commit();
                }
                ed.WriteMessage("\n[B+] " + r.Stalls.Count + Ar.T(" stalls drawn on layer B+_PARKING (accessible: ") + r.AccessibleCount + Ar.T("), row angle ") + r.Angle.ToString("0.#", CultureInfo.InvariantCulture) + Ar.T(" degrees. One UNDO removes all of it.\n"));
            });
        }
    }
}
