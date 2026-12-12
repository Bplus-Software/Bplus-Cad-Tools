using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
    sealed class UnitsChoice { public int From; public bool Convert; public bool Backup = true; }

    static class UnitsUi
    {
        static readonly int[] Codes = { 1, 2, 21, 4, 5, 6, 7, 10, 3, 14, 15, 16, 22, 23, 24 };
        public static UnitsChoice Ask(int current, string civilNow, string geoNow, string lunits, int modelCount)
        {
            using (var f = Theme.Base("B+ CAD Tools - Units to meters", 620, 470))
            {
                var amber = Color.FromArgb(255, 200, 90);
                f.Controls.Add(Theme.Lbl("Current (read from this drawing)", 16, 12, 400, true));
                f.Controls.Add(Theme.Lbl("DWG units (INSUNITS)", 30, 38, 200)); f.Controls.Add(Theme.Lbl(UnitsMath.Name(current), 250, 38, 340));
                f.Controls.Add(Theme.Lbl("UNITS: length format", 30, 62, 200)); f.Controls.Add(Theme.Lbl(lunits, 250, 62, 340));
                f.Controls.Add(Theme.Lbl("Civil 3D Drawing Settings units", 30, 86, 220)); f.Controls.Add(Theme.Lbl(civilNow, 250, 86, 340));
                f.Controls.Add(Theme.Lbl("Geographic data", 30, 110, 200)); f.Controls.Add(Theme.Lbl(geoNow, 250, 110, 340));
                f.Controls.Add(Theme.Lbl("The drawing is really drawn in", 16, 148, 220, true));
                var names = new[] { "Select the actual source unit" }.Concat(Codes.Select(UnitsMath.Name)).ToArray(); var cb = AdjustUi.Combo(250, 144, 200, names);
                int idx = Array.IndexOf(Codes, current); cb.SelectedIndex = idx + 1;
                f.Controls.Add(cb);
                var note = Theme.Lbl("", 16, 176, 580, true); f.Controls.Add(note);
                f.Controls.Add(Theme.Lbl("What to do with the drawing", 16, 208, 400, true));
                var r0 = AdjustUi.Rad("Labels only: set the units to meters, nothing is moved or scaled", 30, 234, 560, true);
                var r1 = AdjustUi.Rad("Convert: scale model space about 0,0,0 and set the units to meters", 30, 262, 560, false);
                f.Controls.Add(r0); f.Controls.Add(r1);
                var warn = Theme.Lbl("", 30, 292, 560, true); warn.Height = 40; warn.ForeColor = amber; f.Controls.Add(warn);
                var bk = AdjustUi.Chk("Save a backup copy first (name_before-meters.dwg)", 16, 346, 420, true); f.Controls.Add(bk);
                f.Controls.Add(Theme.Lbl("Not scaled: paper space, xrefs, block definitions. One UNDO undoes the change.", 16, 374, 580, true));
                var ok = Theme.Btn("Apply", 392, 416, 100, true); var cancel = Theme.Btn("Cancel", 502, 416, 100);
                Action refresh = () =>
                {
                    int code = cb.SelectedIndex > 0 ? Codes[cb.SelectedIndex - 1] : 0; double fac = UnitsMath.Factor(code);
                    ok.Enabled = !r1.Checked || fac > 0;
                    if (fac <= 0) { note.Text = "Source unit not confirmed."; warn.Text = Ar.T("Labels only does not change any geometry. Choose the source unit before converting."); return; }
                    note.Text = code == 6 ? "Already meters: nothing to convert." : "1 " + UnitsMath.Name(code).ToLowerInvariant().TrimEnd('s') + " = " + fac.ToString("0.########", CultureInfo.InvariantCulture) + " m   (x " + fac.ToString("0.########", CultureInfo.InvariantCulture) + ")";
                    warn.Text = r0.Checked ? "Labels only: if the numbers in the drawing are really in " + UnitsMath.Name(code).ToLowerInvariant() + ", they will be read as meters (wrong by " + (fac == 0 ? 0 : 1 / fac).ToString("0.##", CultureInfo.InvariantCulture) + "x)." : "Convert: " + modelCount + " model space objects will be scaled by " + fac.ToString("0.########", CultureInfo.InvariantCulture) + ". If a model object cannot be scaled, the conversion is cancelled.";
                };
                cb.SelectedIndexChanged += (s, e) => refresh(); r0.CheckedChanged += (s, e) => refresh(); refresh();
                UnitsChoice res = null;
                ok.Click += (s, e) => { res = new UnitsChoice { From = cb.SelectedIndex > 0 ? Codes[cb.SelectedIndex - 1] : 0, Convert = r1.Checked, Backup = bk.Checked }; f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.Controls.AddRange(new Control[] { ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                return Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == DialogResult.OK ? res : null;
            }
        }
    }

    public partial class Commands
    {
        // ---- Civil 3D Drawing Settings, reached by reflection (Civil 3D is not referenced; on plain AutoCAD this simply reports "not Civil 3D") ----
        static object CivilUnitZone(out string why)
        {
            why = null;
            try
            {
                Assembly asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AeccDbMgd");
                if (asm == null) { why = "not Civil 3D"; return null; }
                var app = asm.GetType("Autodesk.Civil.ApplicationServices.CivilApplication"); var civ = app.GetProperty("ActiveDocument", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
                var settings = civ.GetType().GetProperty("Settings").GetValue(civ, null); var drw = settings.GetType().GetProperty("DrawingSettings").GetValue(settings, null);
                return drw.GetType().GetProperty("UnitZoneSettings").GetValue(drw, null);
            }
            catch (System.Exception e) { why = "Civil 3D settings not reachable (" + (e.InnerException ?? e).Message + ")"; return null; }
        }
        static string CivilUnitsNow()
        {
            string why; var uz = CivilUnitZone(out why); if (uz == null) return why;
            try { var p = uz.GetType().GetProperty("DrawingUnits"); return p == null ? "no DrawingUnits property" : Convert.ToString(p.GetValue(uz, null)); } catch (System.Exception e) { return "unreadable (" + (e.InnerException ?? e).Message + ")"; }
        }
        static string CivilUnitsSetMeters()
        {
            string why; var uz = CivilUnitZone(out why); if (uz == null) return why;
            try
            {
                var p = uz.GetType().GetProperty("DrawingUnits"); if (p == null || !p.CanWrite) return "this Civil 3D has no writable DrawingUnits";
                var names = Enum.GetNames(p.PropertyType); Log.Write("BPUNITS: Civil drawing unit values: " + string.Join(", ", names));
                string pick = names.FirstOrDefault(n => n.Equals("Meter", StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault(n => n.Equals("Meters", StringComparison.OrdinalIgnoreCase));
                if (pick == null) return "no Meter value in " + string.Join("/", names);
                p.SetValue(uz, Enum.Parse(p.PropertyType, pick), null);
                string back = Convert.ToString(p.GetValue(uz, null)); return back.Equals(pick, StringComparison.OrdinalIgnoreCase) ? null : "set, but it reads back as " + back;
            }
            catch (System.Exception e) { return "Civil 3D refused (" + (e.InnerException ?? e).Message + ")"; }
        }

        static bool IsCivil(Entity e) { string d = ""; try { d = e.GetRXClass().DxfName ?? ""; } catch { } return d.StartsWith("AECC", StringComparison.OrdinalIgnoreCase) || (e.GetType().Namespace ?? "").StartsWith("Autodesk.Civil", StringComparison.Ordinal); }
        static int CivilRank(string d) { d = d.ToUpperInvariant(); if (d.Contains("PROFILE") || d.Contains("CORRIDOR") || d.Contains("SAMPLE") || d.Contains("SECTION")) return 2; if (d.Contains("ALIGN")) return 1; return 0; }

        [CommandMethod("BPUNITS")]
        public static void UnitsCmd() { Guard("BPUNITS", UnitsRun); }

        static void UnitsRun()
        {
            var doc = Doc; var ed = doc.Editor; var db = doc.Database; var inv = CultureInfo.InvariantCulture;
            int cur = (int)db.Insunits; string geoNow = "none";
            try { if (!db.GeoDataObject.IsNull) using (var tr = db.TransactionManager.StartOpenCloseTransaction()) { var g = (GeoLocationData)tr.GetObject(db.GeoDataObject, OpenMode.ForRead); geoNow = "yes, units " + g.HorizontalUnits; } } catch { geoNow = "present, not readable"; }
            string[] lt = { "?", "Scientific", "Decimal", "Engineering", "Architectural", "Fractional" }; int lu = db.Lunits;
            string luS = (lu >= 1 && lu < lt.Length ? lt[lu] : "?") + ", precision " + db.Luprec;
            int count = 0; using (var tr = db.TransactionManager.StartOpenCloseTransaction()) { var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead); foreach (ObjectId id in ms) count++; }
            var ch = UnitsUi.Ask(cur, CivilUnitsNow(), geoNow, luS, count); if (ch == null) return;
            double f = UnitsMath.Factor(ch.From);
            Log.Write("BPUNITS: " + AcApp.Version + ", INSUNITS " + cur + ", chosen source " + ch.From + ", convert " + ch.Convert + ", factor " + f + ", civil units " + CivilUnitsNow() + ", geo " + geoNow + ", model space objects " + count);
            if (ch.Convert && f <= 0) { MessageBox.Show(Ar.T("That unit has no known size in meters."), Ar.T("B+ CAD Tools")); return; }
            if (ch.From == UnitsMath.Meters && ch.Convert) { MessageBox.Show(Ar.T("The drawing is already in meters: nothing to convert."), Ar.T("B+ CAD Tools")); return; }
            if (ch.Backup)
            {
                string src = doc.Name; bool named = false; try { named = File.Exists(src); } catch { }
                if (!named) { if (MessageBox.Show(Ar.T("This drawing has not been saved, so no backup copy can be made. Continue without it?"), Ar.T("B+ CAD Tools"), MessageBoxButtons.YesNo) != DialogResult.Yes) return; }
                else
                {
                    bool dirty = false; try { dirty = Convert.ToInt32(AcApp.GetSystemVariable("DBMOD")) != 0; } catch { }
                    if (dirty && MessageBox.Show(Ar.T("The drawing has unsaved changes. The backup copy is made from the file on disk, without them. Continue?"), Ar.T("B+ CAD Tools"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    string bak = Path.Combine(Path.GetDirectoryName(src), Path.GetFileNameWithoutExtension(src) + "_before-meters.dwg");
                    try { int n = 1; while (File.Exists(bak)) bak = Path.Combine(Path.GetDirectoryName(src), Path.GetFileNameWithoutExtension(src) + "_before-meters" + (++n) + ".dwg"); File.Copy(src, bak); ed.WriteMessage("\n[B+] Backup: " + bak + "\n"); Log.Write("BPUNITS backup " + bak); }
                    catch (System.Exception ex) { if (MessageBox.Show(Ar.T("The backup copy failed: ") + ex.Message + Ar.T("\nContinue without it?"), Ar.T("B+ CAD Tools"), MessageBoxButtons.YesNo) != DialogResult.Yes) return; }
                }
            }
            int scaled = 0, civilScaled = 0, xrefs = 0; var skipped = new List<string>(); bool depFailed = false; var unlocked = new List<ObjectId>();
            using (doc.LockDocument())
            {
                if (ch.Convert)
                {
                    var m = Matrix3d.Scaling(f, Point3d.Origin);
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                        var plain = new List<Entity>(); var civil = new List<KeyValuePair<int, Entity>>();
                        foreach (ObjectId id in ms)
                        {
                            var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (e == null) throw new InvalidOperationException("Could not read model object " + id.Handle);
                            var br = e as BlockReference;
                            if (br != null) { var d = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead); if (d.IsFromExternalReference || d.IsFromOverlayReference) { xrefs++; continue; } }
                            if (IsCivil(e)) civil.Add(new KeyValuePair<int, Entity>(CivilRank(e.GetRXClass().DxfName ?? ""), e)); else plain.Add(e);
                        }
                        foreach (var e in plain)
                        {
                            try { var l = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead); if (l.IsLocked) { l.UpgradeOpen(); l.IsLocked = false; unlocked.Add(l.ObjectId); } } catch { }
                            try { e.UpgradeOpen(); e.TransformBy(m); scaled++; }
                            catch (System.Exception ex) { skipped.Add((e.GetRXClass().DxfName ?? e.GetType().Name) + " " + e.Handle + ": " + ex.Message); }
                        }
                        foreach (var p in civil.OrderBy(k => k.Key))
                        {
                            var e = p.Value; string dx = e.GetRXClass().DxfName ?? e.GetType().Name;
                            if (depFailed && p.Key == 2) { skipped.Add(dx + " " + e.Handle + ": skipped, an object it depends on was not scaled"); continue; }
                            Extents3d? before = null; try { before = e.GeometricExtents; } catch { }
                            try
                            {
                                e.UpgradeOpen(); e.TransformBy(m);
                                if (before.HasValue) { Extents3d? after = null; try { after = e.GeometricExtents; } catch { } if (after.HasValue && !(UnitsMath.Scaled(before.Value.MaxPoint.X - before.Value.MinPoint.X, after.Value.MaxPoint.X - after.Value.MinPoint.X, f) && UnitsMath.Scaled(before.Value.MaxPoint.Y - before.Value.MinPoint.Y, after.Value.MaxPoint.Y - after.Value.MinPoint.Y, f))) throw new InvalidOperationException("size after scaling does not match"); }
                                civilScaled++; scaled++;
                            }
                            catch (System.Exception ex)
                            {
                                skipped.Add(dx + " " + e.Handle + ": " + ex.Message); if (p.Key < 2) depFailed = true;
                            }
                        }
                        if (skipped.Count > 0)
                        {
                            tr.Abort();
                            foreach (var item in skipped) Log.Write("BPUNITS not converted: " + item);
                            MessageBox.Show(Ar.T("Conversion cancelled. No geometry changes were committed and the unit settings were not changed. See the log for details.") + "\n\n" + string.Join("\n", skipped.Take(8)), Ar.T("B+ CAD Tools"));
                            return;
                        }
                        foreach (var lid in unlocked) ((LayerTableRecord)tr.GetObject(lid, OpenMode.ForWrite)).IsLocked = true;
                        tr.Commit();
                    }
                }
                db.Insunits = UnitsValue.Meters; try { db.Lunits = 2; } catch { }
                string geoErr = null;
                try
                {
                    if (!db.GeoDataObject.IsNull) using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var g = (GeoLocationData)tr.GetObject(db.GeoDataObject, OpenMode.ForWrite);
                        g.HorizontalUnits = UnitsValue.Meters;
                        if (ch.Convert) g.DesignPoint = new Point3d(g.DesignPoint.X * f, g.DesignPoint.Y * f, g.DesignPoint.Z * f);
                        tr.Commit();
                    }
                }
                catch (System.Exception ex) { geoErr = ex.Message; Log.Write("BPUNITS geo data: " + ex); }
                string civErr = CivilUnitsSetMeters();
                Log.Write("BPUNITS result: scaled " + scaled + " (Civil " + civilScaled + "), skipped " + skipped.Count + ", xrefs " + xrefs + ", geo " + (geoErr ?? "ok") + ", Civil settings " + (civErr ?? "ok"));
                foreach (var s in skipped) Log.Write("BPUNITS skipped: " + s);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("INSUNITS = Meters, UNITS = Decimal."); sb.AppendLine("Civil 3D Drawing Settings: " + (civErr == null ? "set to Meter" : "not changed (" + civErr + ")"));
                if (!db.GeoDataObject.IsNull) sb.AppendLine("Geographic data units: " + (geoErr == null ? "Meters" : "not changed (" + geoErr + ")"));
                if (ch.Convert) { sb.AppendLine("Scaled " + scaled + " objects by " + f.ToString("0.########", inv) + " (Civil 3D: " + civilScaled + ")."); if (xrefs > 0) sb.AppendLine(xrefs + " xrefs were left alone."); if (skipped.Count > 0) { sb.AppendLine("Not converted (" + skipped.Count + "):"); foreach (var s in skipped.Take(12)) sb.AppendLine("  " + s); if (skipped.Count > 12) sb.AppendLine("  ... the rest is in the log."); } }
                else sb.AppendLine("Labels only: no object was moved or scaled.");
                sb.AppendLine("One UNDO reverts the object changes; check the Civil 3D settings and the units after it.");
                MessageBox.Show(sb.ToString(), Ar.T("B+ CAD Tools - Units to meters"));
            }
            if (ch.Convert) try { doc.SendStringToExecute("_.ZOOM _E ", true, false, false); } catch { }
        }
    }
}
