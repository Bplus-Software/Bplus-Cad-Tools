using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows.Forms;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap.Setup
{
    /// <summary>The window the desktop icon opens, outside AutoCAD: what is installed and whether AutoCAD has it, a way to add or
    /// repair it, to update it, to choose which tools appear in AutoCAD, to change the settings the tool uses, and the pages he
    /// shares. Settings are written to the same file the tool reads, so a change here is what the tool uses.</summary>
    static class Manager
    {
        static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        static string SettingsPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BPlus", "LiveMap", "settings.txt"); } }
        static string ToolsPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BPlus", "LiveMap", "tools.txt"); } }

        static readonly Color Bar = Color.FromArgb(24, 29, 37), Card = Color.FromArgb(34, 41, 51), Field = Color.FromArgb(28, 34, 42),
            Text = Color.FromArgb(236, 239, 244), Dim = Color.FromArgb(150, 162, 178), Accent = Color.FromArgb(0, 122, 204),
            Accent2 = Color.FromArgb(38, 50, 64), LinkColor = Color.FromArgb(96, 174, 255);
        static readonly Font Head = new Font("Segoe UI Semibold", 15f), Sub = new Font("Segoe UI", 9f), Body = new Font("Segoe UI", 9.5f), Bold = new Font("Segoe UI Semibold", 10f);

        const string Org = "https://github.com/Bplus-Software", Releases = Org + "/Bplus-Cad-Tools/releases",
            Facebook = "https://www.facebook.com/share/1Dc1WUNHUF/", YouTube = "https://youtube.com/@basem.sadoun",
            Mail = "mailto:basem.sadoun@gmail.com";

        static void Open(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

        static Label L(string t, int x, int y, int w, Font f = null, Color? c = null)
        {
            return new Label { Text = t, Left = x, Top = y, Width = w, Height = 20, AutoSize = false, Font = f ?? Body, ForeColor = c ?? Text, BackColor = Color.Transparent };
        }

        static Label Link(string t, string url, int x, int y, int w)
        {
            var l = L(t, x, y, w, Sub, LinkColor); l.Cursor = Cursors.Hand;
            l.Click += (s, e) => Open(url);
            l.MouseEnter += (s, e) => l.ForeColor = Color.White; l.MouseLeave += (s, e) => l.ForeColor = LinkColor;
            return l;
        }

        static Button B(string t, int x, int y, int w, bool primary = false, int h = 32)
        {
            var b = new Button { Text = t, Left = x, Top = y, Width = w, Height = h, FlatStyle = FlatStyle.Flat, Font = Bold, ForeColor = primary ? Color.White : Text, BackColor = primary ? Accent : Accent2, UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0; return b;
        }

        static Panel Pane(int x, int y, int w, int h)
        {
            return new Panel { Left = x, Top = y, Width = w, Height = h, BackColor = Card };
        }

        static bool CadRunning() { try { return System.Diagnostics.Process.GetProcessesByName("acad").Length > 0; } catch { return false; } }

        static bool Added(string bundleTarget) { try { return File.Exists(Path.Combine(bundleTarget, "Contents", "net48", "BPlus.CadTools.dll")); } catch { return false; } }

        /// <summary>The tools exactly as the ribbon has them, written by the tool when it builds its ribbon.</summary>
        static List<string[]> ReadTools()
        {
            var list = new List<string[]>();
            try
            {
                if (!File.Exists(ToolsPath)) return list;
                foreach (var line in File.ReadAllLines(ToolsPath))
                {
                    var parts = line.Split('|');
                    if (parts.Length >= 4) list.Add(parts);
                }
            }
            catch { }
            return list;
        }

        public static void Show()
        {
            Application.EnableVisualStyles();
            string target = InstallLogic.DefaultTarget();
            using (var f = new Form
            {
                Text = "B+ CAD Tools", BackColor = Bar, ForeColor = Text, Font = Body,
                FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(660, 786), ShowInTaskbar = true
            })
            {
                // ---- header
                try
                {
                    string ico = Path.Combine(target, "Contents", "BPlusCadTools.ico");
                    if (File.Exists(ico))
                        f.Controls.Add(new PictureBox { Left = 24, Top = 26, Width = 52, Height = 52, SizeMode = PictureBoxSizeMode.Zoom, Image = new Icon(ico).ToBitmap(), BackColor = Color.Transparent });
                }
                catch { }
                var title = L("B+ CAD Tools", 92, 26, 300, Head); title.Height = 30;
                var sub = L("Version " + Version + "  -  for AutoCAD and Civil 3D 2021 to 2026, for this Windows user", 93, 60, 540, Sub, Dim);
                f.Controls.AddRange(new Control[] { title, sub });

                // ---- state card
                var state = Pane(20, 100, 620, 132);
                var found = L("", 18, 14, 560, Bold);
                var addedLbl = L("", 18, 40, 560, Body, Dim);
                var hint = L("", 18, 64, 570, Sub, Dim); hint.Height = 34;
                var addBtn = B("Add to AutoCAD", 18, 90, 160, true);
                var updBtn = B("Check for updates", 190, 90, 160);
                var setBtn = B("Settings...", 362, 90, 110);
                state.Controls.AddRange(new Control[] { found, addedLbl, hint, addBtn, updBtn, setBtn });
                f.Controls.Add(state);

                Action refresh = () =>
                {
                    var best = ShortcutChoice.Best(Shortcut.FindProducts(null));
                    bool added = Added(target);
                    found.Text = best == null ? "No AutoCAD or Civil 3D found on this computer" : "AutoCAD found: " + best.Name;
                    addedLbl.Text = added ? "Added to AutoCAD. The B+ CAD Tools tab appears when AutoCAD starts." : "Not added to AutoCAD yet.";
                    hint.Text = added
                        ? "Nothing else is needed. Update it here whenever a newer version is out."
                        : "Press Add to AutoCAD and the tab appears the next time AutoCAD or Civil 3D starts.";
                    addBtn.Enabled = !added && best != null;
                    addBtn.Text = added ? "Added" : "Add to AutoCAD";
                };
                refresh();

                // ---- tools card
                var toolsCard = Pane(20, 244, 620, 306);
                toolsCard.Controls.Add(L("Tools in AutoCAD", 18, 12, 300, Bold));
                toolsCard.Controls.Add(L("Untick a tool to take it off the ribbon. Tick it again to bring it back: nothing is removed or lost.", 18, 36, 580, Sub, Dim));
                var list = new CheckedListBox
                {
                    Left = 18, Top = 62, Width = 584, Height = 156, BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.None,
                    CheckOnClick = true, Font = Body, IntegralHeight = false
                };
                // The row carries the tool's name only: a long description used to run past the edge of the list. The full sentence
                // for the tool he is looking at sits just under the list, on two lines, and wraps.
                var detail = L("", 18, 224, 584, Sub, Dim); detail.Height = 34;
                var tools = ReadTools();
                var hiddenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (var c in (new KvFile(SettingsPath).Get("hiddenTools", "") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)) hiddenNow.Add(c.Trim()); } catch { }
                foreach (var t in tools)
                {
                    string command = t[1], label = t[2], tip = t[3], panel = t[0];
                    int i = list.Items.Add(label);
                    list.SetItemChecked(i, !hiddenNow.Contains(command));
                }
                if (tools.Count == 0) list.Items.Add("Start AutoCAD or Civil 3D once, then open this window again to see the tool list.");
                list.SelectedIndexChanged += (s2, e2) =>
                {
                    int i = list.SelectedIndex;
                    detail.Text = (i >= 0 && i < tools.Count) ? tools[i][0] + "   -   " + tools[i][3] : "";
                };
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                var saveTools = B("Save the tool list", 18, 264, 160, true, 30);
                var toolsNote = L("", 190, 270, 410, Sub, Dim);
                toolsCard.Controls.AddRange(new Control[] { list, detail, saveTools, toolsNote });
                f.Controls.Add(toolsCard);
                saveTools.Click += (s, e) =>
                {
                    var hide = new List<string>();
                    for (int i = 0; i < tools.Count && i < list.Items.Count; i++) if (!list.GetItemChecked(i)) hide.Add(tools[i][1]);
                    var kv = new KvFile(SettingsPath); kv.Set("hiddenTools", string.Join(",", hide.ToArray())); kv.Save();
                    toolsNote.Text = hide.Count == 0 ? "Everything will show. Takes effect the next time AutoCAD starts." : hide.Count + " tool(s) hidden. Takes effect the next time AutoCAD starts.";
                };

                // ---- about card
                var about = Pane(20, 562, 620, 150);
                about.Controls.Add(L("B+ CAD Tools " + Version, 18, 12, 300, Bold));
                about.Controls.Add(L("Early experimental version for AutoCAD and Civil 3D 2021 to 2026.", 18, 34, 560, Sub, Dim));
                about.Controls.Add(Link("Updates: github.com/Bplus-Software/Bplus-Cad-Tools", Releases, 18, 58, 560));
                about.Controls.Add(Link("GitHub page", Org, 18, 84, 110));
                about.Controls.Add(Link("Facebook page", Facebook, 130, 84, 130));
                about.Controls.Add(Link("YouTube channel", YouTube, 262, 84, 140));
                about.Controls.Add(Link("Mail me", Mail, 404, 84, 110));
                var prayer = L("Please pray for my father (Helmi Saadoun): mercy and forgiveness.", 18, 114, 560, Sub, Dim);
                about.Controls.Add(prayer);
                f.Controls.Add(about);

                var status = L("", 20, 720, 460, Sub, Dim);
                var close = B("Close", 560, 716, 80);
                f.Controls.AddRange(new Control[] { status, close });
                close.Click += (s, e) => f.Close();
                f.CancelButton = close;

                addBtn.Click += (s, e) =>
                {
                    if (CadRunning()) { MessageBox.Show(f, "AutoCAD or Civil 3D is open. Close it completely, then press Add to AutoCAD again.\n\nNothing was changed.", "B+ CAD Tools"); return; }
                    try
                    {
                        using (var bundle = Assembly.GetExecutingAssembly().GetManifestResourceStream("bundle.zip"))
                        {
                            if (bundle == null) throw new InvalidOperationException("The program is damaged: its package is missing. Download the setup again from the releases page.");
                            InstallLogic.Install(bundle, target, null);
                        }
                        MessageBox.Show(f, "B+ CAD Tools is added. Start AutoCAD or Civil 3D: the B+ CAD Tools tab appears, and BPCHECK checks the install.", "B+ CAD Tools");
                    }
                    catch (Exception ex) { MessageBox.Show(f, "Could not add it:\n" + ex.Message, "B+ CAD Tools"); }
                    refresh();
                };

                updBtn.Click += (s, e) =>
                {
                    updBtn.Enabled = false; status.Text = "Checking GitHub for a newer version..."; Application.DoEvents();
                    try
                    {
                        using (var http = new HttpClient())
                        {
                            http.Timeout = TimeSpan.FromSeconds(25);
                            http.DefaultRequestHeaders.Add("User-Agent", "BPlusCadTools-Manager");
                            var newest = Updater.Newest(http.GetStringAsync(Updater.ReleasesUrl).GetAwaiter().GetResult());
                            if (newest == null) { status.Text = "No release could be read from GitHub."; return; }
                            if (!Updater.IsNewer(newest, Version)) { status.Text = "You have the newest version (" + Version + ")."; return; }
                            if (MessageBox.Show(f, "Version " + newest.Version + " is available; you have " + Version + ".\n\nDownload and run its setup now? AutoCAD is asked to close the usual way first, so you can save your drawings there.", "B+ CAD Tools", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes) { status.Text = "Update cancelled."; return; }
                            status.Text = "Downloading " + newest.Version + "..."; Application.DoEvents();
                            byte[] sums = http.GetByteArrayAsync(newest.SumsUrl).GetAwaiter().GetResult();
                            byte[] setup = http.GetByteArrayAsync(newest.InstallerUrl).GetAwaiter().GetResult();
                            string want = Updater.HashFor(System.Text.Encoding.UTF8.GetString(sums), Updater.InstallerAsset), got;
                            using (var ms = new MemoryStream(setup)) got = Updater.Sha256Hex(ms);
                            if (!string.Equals(want, got, StringComparison.OrdinalIgnoreCase))
                            {
                                status.Text = "The download did not match its checksum, so nothing was run.";
                                MessageBox.Show(f, "The downloaded setup does not match the checksum published with it, so it was not run. Try again later.", "B+ CAD Tools");
                                return;
                            }
                            string file = Path.Combine(Path.GetTempPath(), "BPlusCadTools-Setup-" + newest.Version + ".exe");
                            File.WriteAllBytes(file, setup);
                            status.Text = "Starting the setup for " + newest.Version + "...";
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
                            status.Text = "The setup window is open: finish the update there.";
                        }
                    }
                    catch (Exception ex) { status.Text = "Could not update: " + ex.Message; }
                    finally { updBtn.Enabled = true; }
                };

                setBtn.Click += (s, e) => { ShowSettings(f); };
                Application.Run(f);
            }
        }

        static string Shorten(string s, int n) { if (string.IsNullOrEmpty(s)) return ""; return s.Length <= n ? s : s.Substring(0, n - 1).TrimEnd() + "…"; }

        /// <summary>The settings the tool reads from this same file. Only what makes sense without a drawing is offered.</summary>
        static void ShowSettings(Form owner)
        {
            var kv = new KvFile(SettingsPath);
            using (var f = new Form
            {
                Text = "B+ CAD Tools - settings", BackColor = Bar, ForeColor = Text, Font = Body,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(540, 420), ShowInTaskbar = false
            })
            {
                f.Controls.Add(L("These are the tool's own settings. A change here is used by the tool, in a running AutoCAD too.", 18, 14, 500, Sub, Dim));
                f.Controls.Add(L("Map data allowed per month (MB)", 18, 50, 320));
                var cap = new TextBox { Left = 350, Top = 47, Width = 90, Text = kv.GetInt("capMb", 100).ToString(), BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(L("Map type", 18, 84, 320));
                var kind = new ComboBox { Left = 350, Top = 81, Width = 160, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Field, ForeColor = Text, FlatStyle = FlatStyle.Flat };
                kind.Items.AddRange(new object[] { "satellite", "roadmap", "hybrid" }); kind.SelectedItem = kv.Get("kind", "satellite"); if (kind.SelectedIndex < 0) kind.SelectedIndex = 0;
                f.Controls.Add(L("Text height for labels (metres)", 18, 118, 320));
                var th = new TextBox { Left = 350, Top = 115, Width = 90, Text = kv.Get("textHeight", "1"), BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle };
                var autoT = new CheckBox { Left = 18, Top = 148, Width = 500, Text = "Text height automatic from the drawing scale", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("autoText", 1) == 1 };
                f.Controls.Add(L("Point file order", 18, 184, 320));
                var ord = new ComboBox { Left = 350, Top = 181, Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Field, ForeColor = Text, FlatStyle = FlatStyle.Flat };
                ord.Items.AddRange(new object[] { "PENZD", "PNEZD", "PENZ", "PNEZ", "PEN" }); ord.SelectedItem = kv.Get("pointOrder", "PENZD"); if (ord.SelectedIndex < 0) ord.SelectedIndex = 0;
                f.Controls.Add(L("Decimals in exports", 18, 218, 320));
                var dec = new NumericUpDown { Left = 350, Top = 215, Width = 70, Minimum = 0, Maximum = 8, Value = Math.Max(0, Math.Min(8, kv.GetInt("decimals", 3))), BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(L("Language", 18, 252, 320));
                var lang = new ComboBox { Left = 350, Top = 249, Width = 160, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Field, ForeColor = Text, FlatStyle = FlatStyle.Flat };
                lang.Items.AddRange(new object[] { "auto", "ar", "en" }); lang.SelectedItem = kv.Get("language", "auto"); if (lang.SelectedIndex < 0) lang.SelectedIndex = 0;
                var autoUpd = new CheckBox { Left = 18, Top = 284, Width = 500, Text = "Check for updates when AutoCAD starts (at most once a day)", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("autoUpdate", 1) == 1 };
                f.Controls.AddRange(new Control[] { cap, kind, th, autoT, ord, dec, lang, autoUpd });
                var ok = B("Save", 18, 350, 110, true); var cancel = B("Cancel", 138, 350, 110);
                f.Controls.AddRange(new Control[] { ok, cancel });
                ok.Click += (s, e) =>
                {
                    double h; int capMb;
                    if (!double.TryParse(th.Text, out h) || h <= 0 || h > 50) { MessageBox.Show(f, "Text height must be a number above zero and not more than 50.", "B+ CAD Tools"); return; }
                    if (!int.TryParse(cap.Text, out capMb) || capMb < 1 || capMb > 5000) { MessageBox.Show(f, "Map data must be a whole number of MB from 1 to 5000.", "B+ CAD Tools"); return; }
                    kv.Set("capMb", capMb); kv.Set("kind", Convert.ToString(kind.SelectedItem)); kv.Set("textHeight", th.Text.Trim());
                    kv.Set("autoText", autoT.Checked ? 1 : 0); kv.Set("pointOrder", Convert.ToString(ord.SelectedItem));
                    kv.Set("decimals", (int)dec.Value); kv.Set("language", Convert.ToString(lang.SelectedItem)); kv.Set("autoUpdate", autoUpd.Checked ? 1 : 0);
                    kv.Save();
                    MessageBox.Show(f, "Saved. The tool uses these the next time it reads them, in a running AutoCAD too.", "B+ CAD Tools");
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                f.AcceptButton = ok; f.CancelButton = cancel;
                f.ShowDialog(owner);
            }
        }
    }
}
