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
    sealed class UnitsChoice { public int From; public bool Labels, Convert, Ambient; public bool Backup = true; }

    static class UnitsUi
    {
        static readonly int[] Codes = { 1, 2, 21, 4, 5, 6, 7, 10, 3, 14, 15, 16, 22, 23, 24 };
        public static UnitsChoice Ask(int current, string civilNow, string geoNow, string lunits, int modelCount, bool ambientAvailable)
        {
            using (var f = Theme.Base("B+ CAD Tools - Units to meters", 620, 510))
            {
                var amber = Color.FromArgb(255, 200, 90);
                f.Controls.Add(Theme.Lbl("Current (read from this drawing)", 16, 12, 400, true));
                f.Controls.Add(Theme.Lbl("DWG units (INSUNITS)", 30, 38, 200)); f.Controls.Add(Theme.Lbl(UnitsMath.Name(current), 250, 38, 340));
                f.Controls.Add(Theme.Lbl("UNITS: length format", 30, 62, 200)); f.Controls.Add(Theme.Lbl(lunits, 250, 62, 340));
                f.Controls.Add(Theme.Lbl("Civil 3D Drawing Settings units", 30, 86, 220)); f.Controls.Add(Theme.Lbl(civilNow, 250, 86, 340));
                f.Controls.Add(Theme.Lbl("Geographic data", 30, 110, 200)); f.Controls.Add(Theme.Lbl(geoNow, 250, 110, 340));
                f.Controls.Add(Theme.Lbl("Actual geometry unit", 16, 148, 230, true));
                var names = new[] { "Select the actual source unit" }.Concat(Codes.Select(UnitsMath.Name)).ToArray(); var cb = AdjustUi.Combo(250, 144, 200, names);
                // Drawing metadata above may be wrong; never seed the actual-unit choice from it.
                cb.SelectedIndex = 0;
                f.Controls.Add(cb);
                var note = Theme.Lbl("", 16, 176, 580, true); f.Controls.Add(note);
                f.Controls.Add(Theme.Lbl("What to do with the drawing", 16, 208, 400, true));
                var r0 = AdjustUi.Chk(Ar.T("1. Labels only: set units to meters without scaling"), 30, 234, 560, true);
                var r1 = AdjustUi.Chk(Ar.T("2. Convert with scaling: make a new metric DWG"), 30, 262, 560, false);
                f.Controls.Add(r0); f.Controls.Add(r1);
                var r2 = AdjustUi.Chk(Ar.T("3. Civil 3D display units (distance, dimension, coordinate)"), 30, 290, 560, false);
                r2.Enabled = ambientAvailable; f.Controls.Add(r2);
                var warn = Theme.Lbl("", 30, 320, 560, true); warn.Height = 40; warn.ForeColor = amber; f.Controls.Add(warn);
                var bk = AdjustUi.Chk("Save a backup copy first (name_before-meters.dwg)", 16, 374, 420, true); f.Controls.Add(bk);
                f.Controls.Add(Theme.Lbl("Options 1 and 3 can be combined. Select option 2 on its own.", 16, 401, 580, true));
                f.Controls.Add(Theme.Lbl("Scaling only supports standalone drawings with simple model geometry.", 16, 421, 580));
                var ok = Theme.Btn("Apply", 392, 448, 100, true); var cancel = Theme.Btn("Cancel", 502, 448, 100);
                Action refresh = () =>
                {
                    int code = cb.SelectedIndex > 0 ? Codes[cb.SelectedIndex - 1] : 0; double fac = UnitsMath.Factor(code);
                    r0.Enabled = !r1.Checked; r1.Enabled = !r0.Checked && !r2.Checked; r2.Enabled = ambientAvailable && !r1.Checked;
                    cb.Enabled = r0.Checked || r1.Checked;
                    bk.Enabled = !r1.Checked && (r0.Checked || r2.Checked);
                    ok.Enabled = UnitsSelection.Allowed(r0.Checked, r1.Checked, r2.Checked, ambientAvailable, code);
                    if (!r0.Checked && !r1.Checked && !r2.Checked) { note.Text = ""; warn.Text = Ar.T("Select what to change. Options 1 and 3 can be used together."); return; }
                    if (r2.Checked && !r0.Checked) { note.Text = ""; warn.Text = Ar.T("Only Civil 3D display defaults change. Geometry, DWG units and feature overrides stay as they are."); return; }
                    if (fac <= 0) { note.Text = "Source unit not confirmed."; warn.Text = Ar.T("Choose the actual geometry unit only after checking a known survey measurement."); return; }
                    note.Text = code == 6 ? "Already meters: nothing to convert." : "1 " + UnitsMath.Name(code).ToLowerInvariant().TrimEnd('s') + " = " + fac.ToString("0.########", CultureInfo.InvariantCulture) + " m   (x " + fac.ToString("0.########", CultureInfo.InvariantCulture) + ")";
                    warn.Text = r0.Checked && r2.Checked ? Ar.T("Updates drawing units and Civil 3D display defaults in this DWG, without scaling.") : r0.Checked ? Ar.T("Use Labels only only when survey checks confirm the drawing is already in meters.") : Ar.T("The original stays unchanged. If the copy cannot be verified, no result is saved.");
                };
                cb.SelectedIndexChanged += (s, e) => refresh(); r0.CheckedChanged += (s, e) => refresh(); r1.CheckedChanged += (s, e) => refresh(); r2.CheckedChanged += (s, e) => refresh(); refresh();
                UnitsChoice res = null;
                ok.Click += (s, e) => { res = new UnitsChoice { From = cb.SelectedIndex > 0 ? Codes[cb.SelectedIndex - 1] : 0, Labels = r0.Checked, Convert = r1.Checked, Ambient = r2.Checked, Backup = bk.Checked }; f.DialogResult = DialogResult.OK; };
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
                var drw = CivilDrawingSettings(asm, Doc.Database);
                return drw.GetType().GetProperty("UnitZoneSettings").GetValue(drw, null);
            }
            catch (System.Exception e) { why = "Civil 3D settings not reachable (" + (e.InnerException ?? e).Message + ")"; return null; }
        }
        static object CivilDrawingSettings(Assembly asm, Database db)
        {
            var type = asm.GetType("Autodesk.Civil.ApplicationServices.CivilDocument", true);
            var civ = type.GetMethod("GetCivilDocument", new[] { typeof(Database) }).Invoke(null, new object[] { db });
            var settings = civ.GetType().GetProperty("Settings").GetValue(civ, null);
            return settings.GetType().GetProperty("DrawingSettings").GetValue(settings, null);
        }

        static string SetMetricAmbient(Database db)
        {
            var asm = CivilBridge.Find("AeccDbMgd"); if (asm == null) return Ar.T("Civil 3D is not available.");
            var slots = new List<(object Owner, PropertyInfo Value, object Before, object Meter)>(); int attempted = 0;
            try
            {
                var drawing = CivilDrawingSettings(asm, db);
                var ambient = drawing.GetType().GetProperty("AmbientSettings").GetValue(drawing, null);
                foreach (var name in new[] { "Distance", "Dimension", "Coordinate" })
                {
                    var group = ambient.GetType().GetProperty(name).GetValue(ambient, null);
                    var unit = group.GetType().GetProperty("Unit").GetValue(group, null);
                    var locked = unit.GetType().GetProperty("Locked");
                    if (locked != null && true.Equals(locked.GetValue(unit, null))) throw new InvalidOperationException(name + " is locked.");
                    PropertyInfo val = null;
                    for (var t = unit.GetType(); t != null && val == null; t = t.BaseType)
                        val = t.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    if (val == null || !val.CanRead || !val.CanWrite) throw new InvalidOperationException(name + " has no writable unit value.");
                    object before = val.GetValue(unit, null);
                    var linear = asm.GetType("Autodesk.Civil.LinearUnitType", false);
                    if (linear == null) throw new InvalidOperationException("LinearUnitType is unavailable.");
                    var metre = Enum.Parse(linear, "Meter");
                    object meterValue = val.PropertyType.IsAssignableFrom(linear) ? metre : (val.PropertyType == typeof(int) ? (object)Convert.ToInt32(metre, CultureInfo.InvariantCulture) : throw new InvalidOperationException(name + " has an unknown unit value type."));
                    slots.Add((unit, val, before, meterValue));
                }
                foreach (var slot in slots)
                {
                    attempted++;
                    if (!Equals(slot.Before, slot.Meter)) slot.Value.SetValue(slot.Owner, slot.Meter, null);
                    if (!Equals(slot.Value.GetValue(slot.Owner, null), slot.Meter)) throw new InvalidOperationException("An Ambient unit did not read back as meters.");
                }
                return null;
            }
            catch (System.Exception e)
            {
                bool verifiedRestore = true;
                for (int i = attempted - 1; i >= 0; i--)
                {
                    var slot = slots[i];
                    try { if (!Equals(slot.Value.GetValue(slot.Owner, null), slot.Before)) slot.Value.SetValue(slot.Owner, slot.Before, null); verifiedRestore &= Equals(slot.Value.GetValue(slot.Owner, null), slot.Before); }
                    catch { verifiedRestore = false; }
                }
                string detail = (e.InnerException ?? e).Message; Log.Write("BPUNITS Ambient: " + e);
                return (verifiedRestore ? Ar.T("Ambient changes were not applied.") : Ar.T("Some Ambient values could not be restored. Check Drawing Settings before saving.")) + " " + detail;
            }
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

        [CommandMethod("BPUNITS")]
        public static void UnitsCmd() { Guard("BPUNITS", UnitsRun); }

        static void UnitsRun()
        {
            var doc = Doc; var ed = doc.Editor; var db = doc.Database; var inv = CultureInfo.InvariantCulture;
            int cur = (int)db.Insunits; string geoNow = "none";
            ObjectId geoId; string geoState;
            if (GeoAccess.TryGet(db, out geoId, out geoState) && !geoId.IsNull) { try { using (var tr = db.TransactionManager.StartOpenCloseTransaction()) { var g = (GeoLocationData)tr.GetObject(geoId, OpenMode.ForRead); geoNow = "yes, units " + g.HorizontalUnits; } } catch { geoNow = "present, not readable"; } }
            else if (geoState == "unreadable") geoNow = "present, not readable";
            string[] lt = { "?", "Scientific", "Decimal", "Engineering", "Architectural", "Fractional" }; int lu = db.Lunits;
            string luS = (lu >= 1 && lu < lt.Length ? lt[lu] : "?") + ", precision " + db.Luprec;
            int count = 0; using (var tr = db.TransactionManager.StartOpenCloseTransaction()) { var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead); foreach (ObjectId id in ms) count++; }
            var ch = UnitsUi.Ask(cur, CivilUnitsNow(), geoNow, luS, count, CivilBridge.Present); if (ch == null) return;
            double f = UnitsMath.Factor(ch.From);
            Log.Write("BPUNITS: " + AcApp.Version + ", INSUNITS " + cur + ", chosen source " + ch.From + ", convert " + ch.Convert + ", factor " + f + ", civil units " + CivilUnitsNow() + ", geo " + geoNow + ", model space objects " + count);
            if (!UnitsSelection.Allowed(ch.Labels, ch.Convert, ch.Ambient, CivilBridge.Present, ch.From)) return;
            if (ch.Labels)
            {
                if (ch.From != UnitsMath.Meters) return;
                if (MessageBox.Show(Ar.T("Have you confirmed from survey data that the drawing geometry is already in meters? This changes drawing settings without scaling any object.") + (ch.Ambient ? "\n\n" + Ar.T("Updates drawing units and Civil 3D display defaults in this DWG, without scaling.") : ""), Ar.T("B+ CAD Tools"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            if (ch.Convert && f <= 0) { MessageBox.Show(Ar.T("That unit has no known size in meters."), Ar.T("B+ CAD Tools")); return; }
            if (ch.From == UnitsMath.Meters && ch.Convert) { MessageBox.Show(Ar.T("The drawing is already in meters: nothing to convert."), Ar.T("B+ CAD Tools")); return; }
            if (ch.Convert)
            {
                if (MessageBox.Show(Ar.T("Make a separate scaled DWG after confirming the source unit against survey data? The original will not be saved or changed."), Ar.T("B+ CAD Tools"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string result;
                try { result = ConvertDrawingCopy(doc, f); }
                catch (System.Exception ex) { Log.Write("BPUNITS scaled copy: " + ex); MessageBox.Show(Ar.T("Scaled copy not created. No changes were made to the original drawing by this command.") + "\n\n" + (ex.InnerException ?? ex).Message, Ar.T("B+ CAD Tools")); return; }
                MessageBox.Show(Ar.T("Scaled DWG copy saved:") + "\n" + result, Ar.T("B+ CAD Tools"));
                return;
            }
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
            if (ch.Ambient && !ch.Labels)
            {
                string error; using (doc.LockDocument()) error = SetMetricAmbient(db);
                MessageBox.Show(error ?? Ar.T("Civil 3D drawing-level distance, dimension and coordinate displays are set to meters. Feature and command overrides were not edited."), Ar.T("B+ CAD Tools"));
                return;
            }
            using (doc.LockDocument())
            {
                db.Insunits = UnitsValue.Meters;
                string formatError = null;
                try { db.Lunits = 2; if (db.Lunits != 2) formatError = "did not read back as decimal"; }
                catch (System.Exception ex) { formatError = ex.Message; Log.Write("BPUNITS length display format: " + ex); }
                string geoErr = null; bool geoPresent = false;
                try
                {
                    ObjectId gid; string gstate;
                    geoPresent = GeoAccess.TryGet(db, out gid, out gstate) && !gid.IsNull;
                    if (geoPresent) using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var g = (GeoLocationData)tr.GetObject(gid, OpenMode.ForWrite);
                        g.HorizontalUnits = UnitsValue.Meters;
                        tr.Commit();
                    }
                }
                catch (System.Exception ex) { geoErr = ex.Message; Log.Write("BPUNITS geo data: " + ex); }
                string civErr = CivilUnitsSetMeters();
                Log.Write("BPUNITS labels only: geo " + (geoErr ?? "ok") + ", Civil settings " + (civErr ?? "ok"));
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("INSUNITS: " + db.Insunits + ". UNITS: " + (formatError == null ? "Decimal." : "not verified (" + formatError + ").")); sb.AppendLine("Civil 3D Drawing Settings: " + (civErr == null ? "set to Meter" : "not changed (" + civErr + ")"));
                if (geoPresent || geoErr != null) sb.AppendLine("Geographic data units: " + (geoErr == null ? "Meters" : "not changed (" + geoErr + ")"));
                sb.AppendLine(Ar.T("Labels only: no object was moved or scaled."));
                if (ch.Ambient)
                {
                    var ambientError = SetMetricAmbient(db);
                    sb.AppendLine();
                    sb.AppendLine(ambientError ?? Ar.T("Civil 3D drawing-level distance, dimension and coordinate displays are set to meters. Feature and command overrides were not edited."));
                    if (ambientError != null) sb.AppendLine(Ar.T("The drawing-unit step above was separate and was not undone by the display step."));
                }
                else if (CivilBridge.Present) sb.AppendLine(Ar.T("Civil 3D display defaults are separate. Use Civil 3D display units only for distance, dimension and coordinate labels."));
                sb.AppendLine(Ar.T("Check geometry and settings separately, especially if a setting failed."));
                MessageBox.Show(sb.ToString(), Ar.T("B+ CAD Tools - Units to meters"));
            }
        }
    }
}
