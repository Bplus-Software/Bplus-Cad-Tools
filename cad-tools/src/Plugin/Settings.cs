using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    static class UpdateCheck
    {
        public static string Pending = "";
        static readonly HttpClient Http = Make();
        static HttpClient Make()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("BPlusCadTools/" + App.Version);
            h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return h;
        }
        public static string Current { get { int d = App.Version.IndexOf('-'); return d > 0 ? App.Version.Substring(0, d) : App.Version; } }

        public static async Task<UpdateInfo> FetchAsync()
        {
            string json = await Http.GetStringAsync(Updater.ReleasesUrl).ConfigureAwait(false);
            return Updater.Newest(json);
        }

        // Quiet check at startup, at most once a day. Never downloads anything; it only leaves a note for the command line.
        public static void StartupCheck()
        {
            if (!Config.AutoUpdate) return;
            DateTime last; if (DateTime.TryParse(Config.LastUpdateCheck, null, System.Globalization.DateTimeStyles.RoundtripKind, out last) && (DateTime.UtcNow - last).TotalHours < 20) return;
            _done = false; AcApp.Idle += OnIdle;   // subscribed here, on the UI thread
            Task.Run(async () =>
            {
                try
                {
                    var u = await FetchAsync().ConfigureAwait(false);
                    Config.LastUpdateCheck = DateTime.UtcNow.ToString("o");
                    if (Updater.IsNewer(u, Current)) { Pending = "Update available: B+ CAD Tools " + u.Version + " (you have " + Current + "). Type BPUPDATE to install it."; }
                }
                catch (Exception e) { Log.Write("Update check: " + e.Message); }
                finally { _done = true; }
            });
        }
        static volatile bool _done;
        static void OnIdle(object s, EventArgs e)
        {
            if (!_done) return;
            AcApp.Idle -= OnIdle;
            try { var d = AcApp.DocumentManager.MdiActiveDocument; if (d != null && Pending.Length > 0) d.Editor.WriteMessage("\n[B+] " + Pending + "\n"); } catch { }
        }

        // Unsaved drawings (DBMOD) and the saved drawings to open again. Needs the Session flag to switch documents.
        static bool CheckDrawings(out List<string> unsaved, out List<string> saved)
        {
            unsaved = new List<string>(); saved = new List<string>();
            var dm = AcApp.DocumentManager; var cur = dm.MdiActiveDocument;
            var docs = new List<Document>(); foreach (Document d in dm) docs.Add(d);
            foreach (var d in docs)
            {
                string name = d.Name; bool known = false; long mod = 0;
                try { if (dm.MdiActiveDocument != d) dm.MdiActiveDocument = d; if (dm.MdiActiveDocument == d) { mod = Convert.ToInt64(AcApp.GetSystemVariable("DBMOD")); known = true; } } catch (Exception e) { Log.Write("DBMOD check: " + e.Message); }
                bool onDisk = Path.IsPathRooted(name) && File.Exists(name);
                if (!known) unsaved.Add(Path.GetFileName(name) + " (could not check: save it to be safe)");
                else if (mod != 0) unsaved.Add(Path.GetFileName(name));
                if (onDisk && name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) saved.Add(name);
            }
            try { if (cur != null && dm.MdiActiveDocument != cur) dm.MdiActiveDocument = cur; } catch { }
            return unsaved.Count == 0;
        }

        /// <summary>The drawings that have changes not on disk.</summary>
        static List<Document> ChangedDocuments()
        {
            var list = new List<Document>();
            var dm = AcApp.DocumentManager; var cur = dm.MdiActiveDocument;
            var all = new List<Document>(); foreach (Document d in dm) all.Add(d);
            foreach (var d in all)
            {
                try
                {
                    if (dm.MdiActiveDocument != d) dm.MdiActiveDocument = d;
                    if (Convert.ToInt64(AcApp.GetSystemVariable("DBMOD")) != 0) list.Add(d);
                }
                catch (Exception e) { Log.Write("DBMOD check: " + e.Message); }
            }
            try { if (cur != null) dm.MdiActiveDocument = cur; } catch { }
            return list;
        }

        public static void Manual()
        {
            UpdateInfo u;
            try { u = Task.Run(FetchAsync).GetAwaiter().GetResult(); Config.LastUpdateCheck = DateTime.UtcNow.ToString("o"); }
            catch (Exception e) { Log.Write("Update check: " + e); MessageBox.Show(Ar.T("Could not check for updates (") + Short(e) + Ar.T("). Check the internet connection."), Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (u == null) { MessageBox.Show(Ar.T("No release was found on GitHub."), Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (!Updater.IsNewer(u, Current)) { MessageBox.Show(Ar.T("You have the newest version (") + Current + ").", Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var r = MessageBox.Show(Ar.T("Version ") + u.Version + (u.Prerelease ? Ar.T(" (experimental pre-release)") : "") + Ar.T(" is available. You have ") + Current + Ar.T(".\n\nDownload it now? The installer's SHA-256 is checked against the release's SHA256SUMS.txt before it starts. You must close AutoCAD and Civil 3D to finish the update.\n\n") + u.Page, Ar.T("B+ CAD Tools update"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            string dir = Path.Combine(Path.GetTempPath(), "BPlusCadTools"); Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, "BPlusCadTools-Setup-" + u.Version + ".exe");
            try
            {
                string sums = Task.Run(() => Http.GetStringAsync(u.SumsUrl)).GetAwaiter().GetResult();
                string want = Updater.HashFor(sums, Updater.InstallerAsset);
                if (want == null) throw new InvalidOperationException("The release has no checksum for the installer.");
                Task.Run(async () => { using (var resp = await Http.GetAsync(u.InstallerUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false)) { resp.EnsureSuccessStatusCode(); using (var fs = File.Create(exe)) await resp.Content.CopyToAsync(fs).ConfigureAwait(false); } }).GetAwaiter().GetResult();
                string got; using (var fs = File.OpenRead(exe)) got = Updater.Sha256Hex(fs);
                if (!string.Equals(got, want, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(exe); } catch { } throw new InvalidOperationException("The downloaded file does not match its SHA-256. It was deleted."); }
            }
            catch (Exception e) { Log.Write("Update download: " + e); MessageBox.Show(Ar.T("Update failed: ") + Short(e), Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
            Log.Write("Update " + u.Version + " downloaded and verified: " + exe);
            var go = MessageBox.Show(Ar.T("Version ") + u.Version + Ar.T(" is downloaded and its SHA-256 matches.\n\nInstall now? AutoCAD closes by itself and the installer finishes on its own, then offers to open AutoCAD again.\n\nWindows SmartScreen may warn because the installer is not code-signed."), Ar.T("B+ CAD Tools update"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (go != DialogResult.Yes) { Log.Write("Update installer kept for later: " + exe); return; }

            // Nothing is closed, saved or thrown away until the installer handoff is certain. The only step that may happen
            // before it is saving, because a save cannot lose work.
            List<string> unsaved, saved;
            bool allSaved = CheckDrawings(out unsaved, out saved);
            bool discard = false;
            if (!allSaved)
            {
                var q = MessageBox.Show(
                    Ar.T("These drawings have unsaved changes:\n\n  ") + string.Join("\n  ", unsaved) +
                    Ar.T("\n\nYes: save them, then update.\nNo: update without saving them, and the changes in them are lost.\nCancel: stop here, nothing is changed."),
                    Ar.T("B+ CAD Tools update"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
                if (q == DialogResult.Cancel) { Log.Write("Update cancelled at the unsaved-drawings question; nothing was changed."); return; }
                discard = q == DialogResult.No;
                Log.Write(discard ? "Update: the user chose to update without saving." : "Update: saving the open drawings first, then updating.");
                if (!discard)
                {
                    string why = SaveAll(ChangedDocuments());
                    if (why != null)
                    {
                        Log.Write("Update stopped before the installer, nothing was closed: " + why);
                        MessageBox.Show(Ar.T("The update was not started. Nothing was closed, nothing was saved and nothing was lost.\n\n") + why +
                            Ar.T("\n\nSave the drawing yourself (QSAVE), then run Check for updates again."), Ar.T("B+ CAD Tools update"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Log.Write("Every open drawing with changes was saved and checked on disk.");
                }
            }

            string args = "/CONFIRMED";
            try
            {
                var lines = new List<string>(); try { lines.Add(Process.GetCurrentProcess().MainModule.FileName); } catch { lines.Add(""); }
                lines.AddRange(saved); string lf = Path.Combine(dir, "reopen.txt"); File.WriteAllLines(lf, lines.ToArray()); args += " /DRAWINGS \"" + lf + "\"";
                Log.Write("Reopen list written with " + saved.Count + " drawing(s).");
            }
            catch (Exception e) { Log.Write("Reopen list failed: " + e.Message); }

            // Start the installer and make sure it really took over. Until this succeeds nothing has been closed or discarded.
            Process inst = null;
            try { inst = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); }
            catch (Exception e)
            {
                Log.Write("The installer could not be started: " + e.Message);
                MessageBox.Show(Ar.T("Could not start the installer: ") + e.Message + Ar.T("\nIt is saved at ") + exe + Ar.T("\n\nNothing was closed and nothing was lost."), Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (inst == null)
            {
                Log.Write("The installer did not start (no process).");
                MessageBox.Show(Ar.T("The installer did not start, so nothing was closed and nothing was lost.\n\nIt is saved at ") + exe, Ar.T("B+ CAD Tools"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            bool handedOver = true;
            try { System.Threading.Thread.Sleep(1500); if (inst.HasExited) handedOver = false; } catch (Exception e) { Log.Write("Installer state: " + e.Message); }
            if (!handedOver)
            {
                int code = -1; try { code = inst.ExitCode; } catch { }
                Log.Write("The installer closed at once (exit code " + code + "), so nothing was closed or discarded.");
                MessageBox.Show(Ar.T("The installer closed itself at once (exit code ") + code + Ar.T("), so AutoCAD was left open, nothing was closed and nothing was lost.\n\nIt is saved at ") + exe + Ar.T("\n\nRun it yourself when convenient, or try Check for updates again."), Ar.T("B+ CAD Tools update"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // From here the installer is running and waiting for AutoCAD to close. Only now may work be thrown away, and only
            // after the explicit "No" above. On the "Yes" path every drawing was confirmed on disk first.
            if (discard) CloseChangedWithoutSaving();
            try
            {
                var dm = AcApp.DocumentManager; var dq = dm.MdiActiveDocument;
                if (dq != null) dq.SendStringToExecute("_.QUIT ", true, false, false);
                else AcApp.Quit();
                Log.Write("Asked AutoCAD to close for the update" + (discard ? " without saving." : ", after saving every drawing."));
            }
            catch (Exception e) { Log.Write("Could not close AutoCAD for the update: " + e.Message); }
        }

        /// <summary>Closes the drawings that have changes without saving them. Only called after the installer has certainly
        /// taken over, and only after the user chose to throw those changes away.</summary>
        static void CloseChangedWithoutSaving()
        {
            int closed = 0;
            foreach (var d in ChangedDocuments())
            {
                try { if (AcApp.DocumentManager.MdiActiveDocument != d) AcApp.DocumentManager.MdiActiveDocument = d; d.CloseAndDiscard(); closed++; }
                catch (Exception e) { Log.Write("Could not close a drawing without saving: " + e.Message); }
            }
            Log.Write("Closed " + closed + " changed drawing(s) without saving, as the user asked.");
        }

        /// <summary>Saves every drawing that has changes and confirms each file on disk. Returns null when all of them are
        /// saved, or the reason it stopped; nothing is closed and nothing is discarded on the way.</summary>
        static string SaveAll(List<Document> docs)
        {
            var dm = AcApp.DocumentManager; var cur = dm.MdiActiveDocument;
            try
            {
                foreach (var d in docs)
                {
                    if (dm.MdiActiveDocument != d) dm.MdiActiveDocument = d;
                    string path = null; try { path = d.Name; } catch { }
                    string shown = string.IsNullOrEmpty(path) ? Ar.T("(no name)") : Path.GetFileName(path);
                    // A drawing that has never been saved carries a name like "Drawing1.dwg" with no folder, which is exactly
                    // what cannot be saved without asking him for a file name.
                    if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                        return Ar.T("The drawing ") + shown + Ar.T(" has never been saved, so it has no file to save to.");
                    bool ro = false;
                    try { if (File.Exists(path)) ro = (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0; } catch { }
                    if (ro)
                        return Ar.T("The drawing ") + shown + Ar.T(" is read-only, so it cannot be saved.");
                    DateTime before = DateTime.MinValue; long lenBefore = -1;
                    try { var fi0 = new FileInfo(path); if (fi0.Exists) { before = fi0.LastWriteTimeUtc; lenBefore = fi0.Length; } } catch { }
                    try { d.Database.SaveAs(path, DwgVersion.Current); }
                    catch (Exception e) { return Ar.T("The drawing ") + shown + Ar.T(" could not be saved: ") + Short(e); }
                    string bad = ConfirmWrite(path, before, lenBefore, shown);
                    if (bad != null) return bad;
                }
                return null;
            }
            catch (Exception e) { return Short(e); }
            finally { try { if (cur != null && dm.MdiActiveDocument != cur) dm.MdiActiveDocument = cur; } catch { } }
        }

        /// <summary>Checks the drawing file really was written and is a whole drawing, not a half-written file.</summary>
        static string ConfirmWrite(string path, DateTime before, long lenBefore, string shown)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 1024) return Ar.T("The drawing ") + shown + Ar.T(" was not written to disk.");
                if (fi.LastWriteTimeUtc == before && fi.Length == lenBefore) return Ar.T("The drawing ") + shown + Ar.T(" was not written to disk.");
                using (var fs = File.OpenRead(path))
                {
                    var head = new byte[4]; int n = fs.Read(head, 0, 4);
                    if (n < 4 || head[0] != (byte)'A' || head[1] != (byte)'C' || head[2] != (byte)'1' || head[3] != (byte)'0')
                        return Ar.T("The saved file ") + shown + Ar.T(" does not look like a drawing, so the update stopped.");
                }
                return null;
            }
            catch (Exception e) { return Ar.T("The saved file ") + shown + Ar.T(" could not be checked: ") + Short(e); }
        }

        static string Short(Exception e) { while (e.InnerException != null) e = e.InnerException; return e.Message; }
    }

    static class GeneralSettings
    {
        static readonly string[] Orders = { "PENZD", "PNEZD", "PENZ", "PNEZ", "PEN" };
        public static void Show()
        {
            using (var f = Theme.Base("B+ CAD Tools - Settings", 520, 600))
            {
                // The rows live in a scrolling body and Save and Cancel sit in a bar that never scrolls, so a large Windows
                // text scale on a small screen can never put the buttons out of reach.
                f.AutoScaleDimensions = new SizeF(96f, 96f); f.AutoScaleMode = AutoScaleMode.Dpi;
                f.FormBorderStyle = FormBorderStyle.Sizable; f.MaximizeBox = false; f.MinimumSize = new Size(470, 340);
                var wa = Screen.FromControl(f).WorkingArea; f.StartPosition = FormStartPosition.Manual;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Bar };
                var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bar };
                f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();

                body.Controls.Add(Theme.Lbl("Version " + App.Version + ". Updates come from GitHub: Bplus-Software/Bplus-Cad-Tools.", 16, 12, 470, true));
                var codes = Theme.Btn("Point codes (rules for import and Connect points)...", 16, 40, 400);
                var auto = new CheckBox { Left = 16, Top = 74, Width = 470, Text = "Check for updates when AutoCAD starts (at most once a day)", Checked = Config.AutoUpdate, ForeColor = Theme.Text, BackColor = Color.Transparent };
                var ordL = Theme.Lbl("Point file order (import and export default)", 16, 106, 300);
                var ord = new ComboBox { Left = 330, Top = 103, Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat }; Theme.Style(ord); ord.Items.AddRange(Orders); ord.SelectedItem = Config.PointOrder;
                var decL = Theme.Lbl("Decimals in exports", 16, 136, 300);
                var dec = new NumericUpDown { Left = 330, Top = 133, Width = 60, Minimum = 0, Maximum = 8, Value = Config.Decimals }; Theme.Style(dec);
                var thL = Theme.Lbl("Default text height for point labels (drawing units)", 16, 166, 310);
                var th = new TextBox { Left = 330, Top = 163, Width = 80, BorderStyle = BorderStyle.FixedSingle, Text = Config.TextHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) }; Theme.Style(th);
                var langL = Theme.Lbl("Program language", 16, 196, 300);
                var lang = new ComboBox { Left = 330, Top = 193, Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat }; Theme.Style(lang);
                lang.Items.AddRange(new object[] { "Automatic", "العربية", "English" }); lang.SelectedIndex = Config.Language == "ar" ? 1 : Config.Language == "en" ? 2 : 0;
                var autoT = new CheckBox { Left = 16, Top = 226, Width = 470, Text = "Text height: automatic from the drawing scale (2.5 mm on paper)", Checked = Config.AutoText, ForeColor = Theme.Text, BackColor = Color.Transparent };
                var langN = Theme.Lbl("Automatic follows Civil 3D. Restart Civil 3D to change the ribbon.", 16, 252, 470, true);
                var units = Theme.Lbl("Lengths are shown in m and areas in m2.", 16, 276, 470, true);
                var map = Theme.Btn("Live map source and key...", 184, 302, 250);
                var upd = Theme.Btn("Check for updates now", 16, 336, 180, true); var rel = Theme.Btn("Open releases page", 204, 336, 160); var logb = Theme.Btn("Open log folder", 372, 336, 130);
                var info = Theme.Lbl("Map data this month: " + Engine.UsageLabel + ". Panning and zooming cost nothing; only a draw downloads.\nUpdate: the installer is downloaded, its SHA-256 is checked, and you confirm before it runs.", 16, 372, 470, true); info.Height = 40;
                var info2 = Theme.Lbl("Saved maps stay beside the drawing and print; the live map never prints.", 16, 428, 470, true);
                var showMap = Theme.Btn("Show / hide live map", 16, 452, 200); var mapOpt = Theme.Btn("Map type and opacity...", 224, 452, 200);
                var cropL = Theme.Lbl("Cutting a map: what to do with the rest", 16, 486, 300);
                var crop = new ComboBox { Left = 330, Top = 483, Width = 170, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat }; Theme.Style(crop);
                crop.Items.AddRange(new object[] { "Ask each time", "Keep the rest as a saved map", "Delete the rest" });
                crop.SelectedIndex = Config.CropRest == "keep" ? 1 : Config.CropRest == "delete" ? 2 : 0;
                var park = Theme.Btn("Parking sizes...", 16, 514, 130);
                var road = Theme.Btn("Road section presets...", 154, 514, 170); var asmB = Theme.Btn("Section assemblies...", 332, 514, 170);
                body.Controls.AddRange(new Control[] { auto, ordL, ord, decL, dec, thL, th, langL, lang, autoT, langN, units, codes, map, upd, rel, logb, info, info2, showMap, mapOpt, cropL, crop, park, road, asmB });

                var ok = Theme.Btn("Save", 0, 14, 85, true); var cancel = Theme.Btn("Cancel", 0, 14, 85);
                ok.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right; bar.Controls.AddRange(new Control[] { ok, cancel });
                Action place = () => { cancel.Left = bar.ClientSize.Width - cancel.Width - 16; ok.Left = cancel.Left - ok.Width - 10; };
                bar.Resize += (s, e) => place();

                park.Click += (s, e) => ParkingUi.EditPresets();
                asmB.Click += (s, e) => AsmUi.Edit(null); road.Click += (s, e) => SectionUi.EditPresets();
                showMap.Click += (s, e) => { try { var dd = AcApp.DocumentManager.MdiActiveDocument; f.DialogResult = DialogResult.Cancel; if (dd != null) dd.SendStringToExecute("BPGMAP ", true, false, false); } catch { } };
                mapOpt.Click += (s, e) => { try { var dd = AcApp.DocumentManager.MdiActiveDocument; f.DialogResult = DialogResult.Cancel; if (dd != null) dd.SendStringToExecute("BPMAPOPT ", true, false, false); } catch { } };
                codes.Click += (s, e) => { var t = SurveyUi.Codes(SurveyCad.RulesText()); if (t != null) SurveyCad.SaveRulesText(t); };
                map.Click += (s, e) => MapSourceUi.Show();
                upd.Click += (s, e) => { try { var dd = AcApp.DocumentManager.MdiActiveDocument; f.DialogResult = DialogResult.Cancel; if (dd != null) dd.SendStringToExecute("BPUPDATE ", true, false, false); } catch { } };
                rel.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://github.com/Bplus-Software/Bplus-Cad-Tools/releases") { UseShellExecute = true }); } catch { } };
                logb.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(Paths.Dir) { UseShellExecute = true }); } catch { } };
                ok.Click += (s, e) =>
                {
                    double h; if (!Theme.TryNum(th.Text, out h) || h <= 0 || h > 50) { MessageBox.Show(f, Ar.T("Text height must be a number above zero and not more than 50 (drawing units, normally metres). A very big value makes every label and point text huge."), Ar.T("B+ CAD Tools")); return; }
                    Config.AutoUpdate = auto.Checked; Config.PointOrder = (string)ord.SelectedItem; Config.Decimals = (int)dec.Value; Config.TextHeight = h;
                    Config.Language = lang.SelectedIndex == 1 ? "ar" : lang.SelectedIndex == 2 ? "en" : "auto"; Config.AutoText = autoT.Checked;
                    Config.CropRest = crop.SelectedIndex == 1 ? "keep" : crop.SelectedIndex == 2 ? "delete" : "ask";
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.CancelButton = cancel;
                Theme.Fit(f, body, bar, wa, 520, 530);
                f.Load += (s, e) => place();
                f.ShowDialog();
            }
        }
    }
}
