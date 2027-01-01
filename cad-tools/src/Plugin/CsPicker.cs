using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Autodesk.AutoCAD.EditorInput;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>Searchable list of coordinate systems. Returns the EPSG code, or 0 when cancelled.</summary>
    static class CsPicker
    {
        public static int Ask()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            int current = 0; string where = null; bool fromTool = false;
            if (doc != null) { try { current = DrawingCs.CurrentFor(doc.Database, out where, out fromTool); } catch (Exception e) { Log.Write("Reading the drawing's coordinate system for the dialog: " + e.Message); } }
            double unit = doc == null ? 1.0 : DrawingCs.UnitToMetre(doc.Database);
            var all = CoordSys.Catalog(); string group = "Saudi Arabia"; HashSet<int> only = null; double[] picked = null; var inv = CultureInfo.InvariantCulture;
            // The system the drawing already has has to be visible the moment the dialog opens, whatever tab it would fall under.
            if (current > 0) { var hit = all.FirstOrDefault(c => c.Epsg == current); if (hit != null && !hit.Groups.Contains(group)) group = "All"; }
            using (var f = Theme.Base("B+ CAD Tools - Coordinate system", 660, 760))
            {
                // The rows live in a scrolling body and Apply and Cancel sit in a bar that never scrolls, so a large Windows
                // text scale on a small screen can never clip a row or put the buttons out of reach.
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
                var wa = Screen.FromControl(f).WorkingArea; f.StartPosition = FormStartPosition.Manual;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Theme.Bar };
                var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bar };
                f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();

                // What the drawing says, as the first thing on the screen: the system and the place it was read from, or a plain
                // line that the drawing names none. Without it he could not tell what was set at all.
                var head = Theme.Lbl(HeaderLine(current, fromTool), 16, 10, 628, false); head.Height = 34; head.Font = new Font(f.Font, FontStyle.Bold);
                var headSrc = Theme.Lbl(SourceLine(current, where, fromTool), 16, 46, 628, true); headSrc.Height = 20;
                body.Controls.AddRange(new Control[] { head, headSrc });

                body.Controls.Add(Theme.Lbl("Search  (name, EPSG number, country or zone)", 16, 76, 400, true));
                var q = new TextBox { Left = 16, Top = 98, Width = 628, BorderStyle = BorderStyle.FixedSingle }; Theme.Style(q);
                var tabs = new[] { "All", "Saudi Arabia", "Egypt", "Gulf", "UTM zones", "Lat / long" }; var tabBtns = new List<Label>(); int tx = 16;
                var lv = new ListView { Left = 16, Top = 164, Width = 628, Height = 268, View = View.Details, FullRowSelect = true, BorderStyle = BorderStyle.None, MultiSelect = false, HideSelection = false }; Theme.Style(lv); Theme.DarkList(lv);
                lv.Columns.Add("EPSG", 70); lv.Columns.Add("Name", 270); lv.Columns.Add("Where", 270);
                var count = Theme.Lbl("", 16, 438, 400, true); var sel = Theme.Lbl("", 16, 464, 628, false); var det = Theme.Lbl("", 16, 490, 628, true);
                var pickLbl = Theme.Lbl("", 190, 558, 460, false); var pickBtn = Theme.Btn("Pick a point", 16, 552, 160); var sugBtn = Theme.Btn("Suggest", 16, 594, 160);
                var sugLbl = Theme.Lbl("Suggest tries every zone on the picked point and keeps those that land in Saudi Arabia or Egypt.", 190, 600, 460, true);
                Action refresh = () =>
                {
                    string t = q.Text.Trim().ToLowerInvariant(); lv.Items.Clear(); int n = 0; ListViewItem chosen = null;
                    foreach (var c in all)
                    {
                        if (only != null) { if (!only.Contains(c.Epsg)) continue; }
                        else if (group != "All" && !c.Groups.Contains(group)) continue;
                        string text = (c.Epsg + " " + c.Name + " " + c.Region + " " + string.Join(" ", c.Groups)).ToLowerInvariant();
                        if (t.Length > 0 && !t.Split(' ').All(w => text.Contains(w))) continue;
                        var it = new ListViewItem(new[] { c.Epsg.ToString(), c.Name + (c.Unverified ? "   (unverified)" : ""), c.Region }) { Tag = c }; lv.Items.Add(it); n++;
                        if (c.Epsg == current && chosen == null) chosen = it;
                    }
                    if (chosen != null) { chosen.Selected = true; chosen.Focused = true; lv.EnsureVisible(chosen.Index); }
                    count.Text = n + " of " + all.Count + " systems shown";
                };
                Action<CoordSys> show = c =>
                {
                    if (c == null) { sel.Text = "Select a system in the list."; det.Text = ""; pickLbl.Text = ""; return; }
                    sel.Text = "Selected:  EPSG " + c.Epsg + "  " + c.Name;
                    det.Text = c.IsGeographic ? "Degrees (longitude, latitude)." : c.Unverified ? "Metres. UNVERIFIED: checked against PROJ on test points, not on a known point of yours. Datum shift is about 5 m from the best published one." : "Metres.";
                    if (picked != null)
                    {
                        c.UnitToMetre = unit; try { double lo, la; c.ToLonLat(picked[0], picked[1], out lo, out la); pickLbl.Text = "E " + picked[0].ToString("F3", inv) + "  N " + picked[1].ToString("F3", inv) + "   ->   " + la.ToString("F5", inv) + " N  " + lo.ToString("F5", inv) + " E"; } catch { pickLbl.Text = "This point does not fit this system."; }
                    }
                };
                foreach (var name in tabs)
                {
                    string nm = name; var lb = new Label { Text = nm, Left = tx, Top = 134, Width = nm.Length * 8 + 18, Height = 22, ForeColor = nm == group ? Theme.Accent : Theme.Dim, BackColor = Color.Transparent, Cursor = Cursors.Hand, Font = new Font(f.Font, nm == group ? FontStyle.Bold : FontStyle.Regular) };
                    tx += lb.Width + 6; tabBtns.Add(lb); body.Controls.Add(lb);
                    lb.Click += (s, e) => { group = nm; only = null; foreach (var t2 in tabBtns) { bool on = t2.Text == group; t2.ForeColor = on ? Theme.Accent : Theme.Dim; t2.Font = new Font(f.Font, on ? FontStyle.Bold : FontStyle.Regular); } refresh(); };
                }
                q.TextChanged += (s, e) => refresh();
                lv.SelectedIndexChanged += (s, e) => show(lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as CoordSys : null);
                pickBtn.Click += (s, e) =>
                {
                    f.Hide(); try { var ed = doc.Editor; var r = ed.GetPoint(Ar.T("\nPick a point of your drawing: ")); if (r.Status == PromptStatus.OK) picked = new[] { r.Value.X, r.Value.Y }; } catch { }
                    f.Show(); f.Activate(); show(lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as CoordSys : null);
                };
                sugBtn.Click += (s, e) =>
                {
                    if (picked == null) { MessageBox.Show(f, Ar.T("Pick a point first."), Ar.T("B+ CAD Tools")); return; }
                    var g = CsSuggest.Suggest(picked[0], picked[1], unit);
                    if (g.Count == 0) { MessageBox.Show(f, Ar.T("No system puts this point in Saudi Arabia or Egypt. Check the drawing units and the numbers."), Ar.T("B+ CAD Tools")); return; }
                    only = new HashSet<int>(g.Select(x => x.Cs.Epsg)); q.Text = ""; refresh();
                    sugLbl.Text = g.Count + " system(s) fit. Check one against the live map before you trust it.";
                };
                body.Controls.AddRange(new Control[] { q, lv, count, sel, det, pickLbl, pickBtn, sugBtn, sugLbl });
                body.Controls.Add(Theme.Lbl("The choice is saved inside this drawing. The live map, KML import / export and", 16, 646, 628, true));
                body.Controls.Add(Theme.Lbl("Pick coordinates all use it. Change it later with BPGMAPCS.", 16, 668, 628, true));
                var ok = Theme.Btn("Apply", 0, 10, 110, true); var cancel = Theme.Btn("Cancel", 0, 10, 84); int result = 0;
                ok.Click += (s, e) => { if (lv.SelectedItems.Count == 0) { MessageBox.Show(f, Ar.T("Select a system in the list first."), Ar.T("B+ CAD Tools")); return; } result = ((CoordSys)lv.SelectedItems[0].Tag).Epsg; f.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                bar.Controls.AddRange(new Control[] { ok, cancel });
                Action place = () => { cancel.Left = bar.ClientSize.Width - cancel.Width - 16; ok.Left = cancel.Left - ok.Width - 10; };
                bar.Resize += (s, e) => place();
                Theme.Fit(f, body, bar, wa, 660, 692);
                f.Load += (s, e) => place();
                f.AcceptButton = ok; f.CancelButton = cancel;
                refresh(); show(lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as CoordSys : null);
                return AcApp.ShowModalDialog(f) == DialogResult.OK ? result : 0;
            }
        }

        /// <summary>The first line: what the drawing says it is, in plain words.</summary>
        static string HeaderLine(int epsg, bool fromTool)
        {
            if (epsg <= 0) return Ar.T("No coordinate system was found in this drawing: not in its GIS setting, not in the Civil 3D drawing settings, and not in its geographic data. Choose one below and press Apply.");
            var cs = CoordSys.FromEpsg(epsg);
            if (cs == null)
                return Ar.T("The drawing is set to EPSG:") + epsg + Ar.T(", which this tool cannot convert yet. Pick the system that matches it, or send me the code so I can add it.");
            string name = "EPSG:" + cs.Epsg + "  " + cs.Name;
            return fromTool
                ? Ar.T("The drawing names no coordinate system of its own. This tool is using ") + name + Ar.T(", chosen here earlier.")
                : Ar.T("This drawing is set to ") + name + Ar.T(".");
        }

        /// <summary>The second line: where that answer came from, so it can be checked against what Civil 3D shows.</summary>
        static string SourceLine(int epsg, string where, bool fromTool)
        {
            if (epsg <= 0) return "";
            return Ar.T("Read from: ") + (where ?? Ar.T("this drawing"));
        }
    }
}
