using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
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

        /// <summary>The window, built but not shown, so it can also be rendered on a test machine without AutoCAD. It sizes itself
        /// from the real DPI, caps itself to the screen's work area, and scrolls its rows when they do not fit: a large text scale
        /// or a small screen must never cut a button label or hide the bottom of the window behind the taskbar.</summary>
        /// <summary>Set by the preview harness to test the layout at a text scale and a screen size other than the real one.</summary>
        public static float PreviewScale = 0f;
        public static Size PreviewWorkArea = Size.Empty;

        public static Form Build(string target) { return Build(target, PreviewScale); }

        /// <summary>scale: 0 uses the screen's own DPI; anything else is the factor the preview harness asks for.</summary>
        public static Form Build(string target, float scale)
        {
            var f = new Form
            {
                Text = "B+ CAD Tools", BackColor = Bar, ForeColor = Text, Font = Body,
                FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(660, 786), ShowInTaskbar = true, ShowIcon = true,
                // The window scales itself once, from the real DPI, below. Windows' own scaling is off so nothing is scaled twice.
                AutoScaleMode = AutoScaleMode.None
            };
            try { var ic = AppIcon(target); if (ic != null) f.Icon = ic; } catch { }
            DarkTitleBar(f);
            f.Shown += (s0, e0) => DarkChrome(f);

            var bar = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Bar };
            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = false, BackColor = Bar };
            // The rows live in their own panel that we slide, so the window scrolls with our own thin scrollbar: Windows' own
            // scrollbar draws its arrow buttons in its grey whatever the theme, and that showed as a stray square.
            var content = new Panel { Left = 0, Top = 0, Width = 640, Height = 716, BackColor = Bar };
            body.Controls.Add(content);
            f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();

            // header
            var logo = new PictureBox { Left = 24, Top = 24, Width = 52, Height = 52, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
            try { var big = Logo(target); if (big != null) { logo.Image = big; DrawSharp(logo, big); } } catch { }
            var title = L("B+ CAD Tools", 92, 24, 300, Head); title.Height = 30;
            var sub = L("Version " + Version + "  -  for AutoCAD and Civil 3D 2021 to 2026, for this Windows user", 93, 58, 540, Sub, Dim);
            content.Controls.AddRange(new Control[] { logo, title, sub });

            var state = Pane(20, 98, 620, 132);
            var found = L("", 18, 14, 560, Bold);   // 18 side, 14 top: the card keeps the same padding all round
            var addedLbl = L("", 18, 40, 560, Body, Dim);
            var hint = L("", 18, 64, 570, Sub, Dim); hint.Height = 34;
            var addBtn = B("Add to AutoCAD", 18, 90, 0, true);
            var updBtn = B("Check for updates", 190, 90, 0);
            var setBtn = B("Settings...", 362, 90, 0);
            // The answer to a press takes the hint's own line and only when it has something to say, so the card keeps even
            // padding and never shows a hole.
            var answer = L("", 18, 64, 570, Sub, Dim); answer.Height = 26; answer.Visible = false;
            state.Controls.AddRange(new Control[] { found, addedLbl, hint, addBtn, updBtn, setBtn, answer });
            content.Controls.Add(state);

            Action<Button> fit = b =>
            {
                var size = TextRenderer.MeasureText(b.Text, b.Font);
                b.Width = Math.Max(90, size.Width + 34);
                // Windows draws the text bigger than the design numbers expect on a scaled screen; the button grows with it, so the
                // text can never sit against the top edge or be cut at the bottom.
                b.Height = Math.Max(b.Height, size.Height + 12);
                b.TextAlign = ContentAlignment.MiddleCenter;
            };
            fit(addBtn); fit(updBtn); fit(setBtn);
            updBtn.Left = addBtn.Right + 12; setBtn.Left = updBtn.Right + 12;

            Action refresh = () =>
            {
                var best = ShortcutChoice.Best(Shortcut.FindProducts(null));
                string name = PreviewFound ?? (best == null ? null : best.Name);
                bool added = Added(target);
                found.Text = name == null ? "No AutoCAD or Civil 3D found on this computer" : "AutoCAD found: " + name;
                addedLbl.Text = added ? "Added to AutoCAD. The B+ CAD Tools tab appears when AutoCAD starts." : "Not added to AutoCAD yet.";
                hint.Text = added ? "Nothing else is needed. Update it here whenever a newer version is out."
                                  : "Press Add to AutoCAD and the tab appears the next time AutoCAD or Civil 3D starts.";
                // The button stays readable in every state: blue while there is something to do, a calm dark card with a tick
                // once it is done. A disabled button is drawn by Windows in grey, which on the blue read as broken text.
                addBtn.BackColor = added || name == null ? Accent2 : Accent;
                addBtn.ForeColor = added || name == null ? Color.FromArgb(196, 206, 218) : Color.White;
                addBtn.Text = added ? "\u2713  Added" : "Add to AutoCAD"; fit(addBtn);
            };
            refresh();

            var toolsCard = Pane(20, 242, 620, 306);
            toolsCard.Controls.Add(L("Tools in AutoCAD", 18, 12, 300, Bold));
            toolsCard.Controls.Add(L("Untick a tool to take it off the ribbon. Tick it again to bring it back: nothing is removed or lost.", 18, 36, 580, Sub, Dim));
            var list = new CheckedListBox
            {
                Left = 18, Top = 62, Width = 584, Height = 156, BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.None,
                CheckOnClick = true, Font = Body, IntegralHeight = false
            };
            var detail = L("", 18, 224, 584, Sub, Dim); detail.Height = 34;
            var tools = ReadTools();
            var hiddenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var c in (new KvFile(SettingsPath).Get("hiddenTools", "") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)) hiddenNow.Add(c.Trim()); } catch { }
            // Settings, Check updates and About are always in the ribbon, so they are not offered here at all.
            var listed = new List<string[]>();
            foreach (var t in tools) if (!AlwaysOn.Has(t[1])) listed.Add(t);
            tools = listed;
            list.BeginUpdate();
            try
            {
                foreach (var t in tools)
                {
                    int i = list.Items.Add(t[2]);
                    list.SetItemChecked(i, !hiddenNow.Contains(t[1]));
                }
            }
            finally { list.EndUpdate(); }
            var emptyNote = L("Start AutoCAD or Civil 3D once, then open this window again to see the tool list.", 20, 66, 580, Sub, Dim);
            emptyNote.Height = 40;
            if (tools.Count == 0) list.Visible = false; else emptyNote.Visible = false;
            // The list paints itself, so a tick or a scroll does not redraw the whole card behind it.
            try
            {
                typeof(Control).GetMethod("SetStyle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(list, new object[] { ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true });
            }
            catch { }
            list.SelectedIndexChanged += (s2, e2) =>
            {
                int i = list.SelectedIndex;
                string want = (i >= 0 && i < tools.Count) ? tools[i][0] + "   -   " + tools[i][3] : "";
                if (detail.Text != want) detail.Text = want;   // only when it changes, so a scroll costs nothing
            };
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            var saveTools = B("Save the tool list", 18, 264, 0, true, 30); fit(saveTools);
            var toolsNote = L("", saveTools.Right + 12, 270, 410, Sub, Dim);
            // Save the ticks into the same file the tool reads, leaving the always-on buttons out of the hidden list.
            saveTools.Click += (s3, e3) =>
            {
                var hidden = new List<string>();
                for (int i = 0; i < list.Items.Count && i < tools.Count; i++)
                    if (!list.GetItemChecked(i) && !AlwaysOn.Has(tools[i][1])) hidden.Add(tools[i][1]);
                try
                {
                    var kv = new KvFile(SettingsPath);
                    kv.Set("hiddenTools", string.Join(",", hidden.ToArray()));
                    kv.Save();
                    toolsNote.Text = hidden.Count == 0 ? "Saved. Every tool is in the ribbon." : "Saved. " + hidden.Count + " tool(s) leave the ribbon the next time AutoCAD starts.";
                }
                catch (Exception ex) { toolsNote.Text = "Could not save: " + ex.Message; }
            };
            toolsCard.Controls.AddRange(new Control[] { list, emptyNote, detail, saveTools, toolsNote });
            content.Controls.Add(toolsCard);

            var about = Pane(20, 560, 620, 150);
            about.Controls.Add(L("B+ CAD Tools " + Version, 18, 12, 300, Bold));
            about.Controls.Add(L("Early experimental version for AutoCAD and Civil 3D 2021 to 2026.", 18, 34, 560, Sub, Dim));
            about.Controls.Add(Link("Updates: github.com/Bplus-Software/Bplus-Cad-Tools", Releases, 18, 58, 560));
            about.Controls.Add(Link("GitHub page", Org, 18, 84, 110));
            about.Controls.Add(Link("Facebook page", Facebook, 130, 84, 130));
            about.Controls.Add(Link("YouTube channel", YouTube, 262, 84, 140));
            about.Controls.Add(Link("Mail me", Mail, 404, 84, 110));
            about.Controls.Add(L("Please pray for my father (Helmi Saadoun): mercy and forgiveness.", 18, 114, 560, Sub, Dim));
            content.Controls.Add(about);
            body.AutoScrollMinSize = new Size(0, 716);

            // The scrollbar we draw: a track in the window's colour and a thumb in the accent colour, with the wheel and dragging.
            const int SbWidth = 12;
            int scroll = 0;
            Action scrollTo = () =>
            {
                int max = Math.Max(0, content.Height - body.ClientSize.Height);
                if (scroll > max) scroll = max;
                if (scroll < 0) scroll = 0;
                content.Top = -scroll;
                sb.Bounds = new Rectangle(Math.Max(0, body.ClientSize.Width - SbWidth), 0, SbWidth, body.ClientSize.Height);
                sb.BringToFront();
                sb.Invalidate();
            };
            var sb = new Panel { Width = SbWidth, BackColor = Color.FromArgb(18, 22, 28) };
            body.Controls.Add(sb); sb.BringToFront();
            sb.Paint += (s2, e2) =>
            {
                int max = Math.Max(0, content.Height - body.ClientSize.Height);
                if (max <= 0) return;
                int h = sb.ClientSize.Height;
                int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                int top = (int)((double)(h - thumb) * scroll / max);
                using (var th = new SolidBrush(Color.FromArgb(96, 112, 130))) e2.Graphics.FillRectangle(th, 3, top + 2, SbWidth - 6, thumb - 4);
            };
            Action<Control> wheel = null;
            wheel = c =>
            {
                c.MouseWheel += (s2, e2) => { scroll -= e2.Delta; scrollTo(); };
                foreach (Control k in c.Controls) wheel(k);
            };
            wheel(body);
            sb.MouseDown += (s2, e2) => body.Focus();
            bool dragging = false; int dragY = 0, dragStart = 0;
            body.MouseDown += (s2, e2) =>
            {
                if (e2.X < body.ClientSize.Width - SbWidth) return;
                int max = Math.Max(0, content.Height - body.ClientSize.Height);
                if (max <= 0) return;
                int h = body.ClientSize.Height;
                int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                int top = (int)((double)(h - thumb) * scroll / max);
                if (e2.Y >= top && e2.Y <= top + thumb) { dragging = true; dragY = e2.Y; dragStart = scroll; }
                else { scroll = (int)((double)(e2.Y - thumb / 2) * max / Math.Max(1, h - thumb)); scrollTo(); }
            };
            body.MouseMove += (s2, e2) =>
            {
                if (!dragging) return;
                int max = Math.Max(0, content.Height - body.ClientSize.Height);
                int h = body.ClientSize.Height;
                int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                scroll = dragStart + (int)((double)(e2.Y - dragY) * max / Math.Max(1, h - thumb));
                scrollTo();
            };
            body.MouseUp += (s2, e2) => { dragging = false; };
            body.Resize += (s2, e2) => scrollTo();

            // Tabbing to a button that is below the fold brings it into view.
            bool shownOnce = false;
            f.Shown += (s2, e2) => { shownOnce = true; scrollTo(); };
            Action<Control> focusScroll = null;
            focusScroll = c =>
            {
                c.Enter += (s2, e2) =>
                {
                    if (!shownOnce) return;
                    try
                    {
                        var r = c.RectangleToScreen(c.ClientRectangle);
                        var b2 = body.RectangleToScreen(body.ClientRectangle);
                        if (r.Bottom > b2.Bottom) { scroll += r.Bottom - b2.Bottom + 8; scrollTo(); }
                        else if (r.Top < b2.Top) { scroll -= b2.Top - r.Top + 8; scrollTo(); }
                    }
                    catch { }
                };
                foreach (Control k in c.Controls) focusScroll(k);
            };
            focusScroll(content);

            var status = L("", 18, 14, 470, Sub, Dim);
            var close = B("Close", 0, 8, 0); fit(close);
            bar.Controls.AddRange(new Control[] { status, close });
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Action place = () => { close.Left = bar.ClientSize.Width - close.Width - 18; };
            bar.Resize += (s, e) => place();

            var design = DesignOf(f);
            var fonts = FontsOf(f);

            // The window's own size follows the real DPI, then is capped to the work area; the body scrolls if the rows are taller.
            Action sizeUp = () =>
            {
                var wa0 = WorkArea(f);
                float dpiSc = DpiScale(f, scale);
                float fontK = SimulateText && scale > 0 ? dpiSc : 1f;
                // A window wider than the screen would have to be dragged sideways to read; it is brought down to fit instead,
                // text included, and only the height is left to scroll.
                float widthFit = Math.Min(1f, Math.Max(0.75f, (wa0.Width - 20) / (660f * dpiSc)));
                float sc = dpiSc * widthFit; fontK *= widthFit;
                PlaceFromDesign(f, design, sc);
                ApplyFonts(f, fonts, fontK);
                // The buttons are as wide as their own text, measured after the scale, so no label can be cut off.
                fit(addBtn); fit(updBtn); fit(setBtn); fit(saveTools); fit(close);
                updBtn.Left = addBtn.Right + (int)Math.Round(12 * sc); setBtn.Left = updBtn.Right + (int)Math.Round(12 * sc);
                toolsNote.Left = saveTools.Right + (int)Math.Round(12 * sc);
                var wa = wa0;
                int w = Math.Min((int)Math.Ceiling(660 * sc), wa.Width - 20), h = Math.Min((int)Math.Ceiling(786 * sc), wa.Height - 40);
                f.Size = new Size(w + (f.Width - f.ClientSize.Width), h + (f.Height - f.ClientSize.Height));
                f.Location = new Point(wa.Left + (wa.Width - f.Width) / 2, wa.Top + Math.Max(0, (wa.Height - f.Height) / 2));
                content.Height = (int)Math.Ceiling(716 * sc);
                scrollTo();
                place();
            };
            f.Load += (s, e) => sizeUp();
            f.Shown += (s, e) => sizeUp();
            close.Click += (s, e) => f.Close();
            f.CancelButton = close;

            addBtn.Click += (s, e) =>
            {
                if (Added(target)) { MessageBox.Show(f, "B+ CAD Tools is already added to AutoCAD. Use Check for updates when a newer version is out.", "B+ CAD Tools"); return; }
                if (ShortcutChoice.Best(Shortcut.FindProducts(null)) == null && PreviewFound == null)
                { MessageBox.Show(f, "No AutoCAD or Civil 3D was found on this computer, so there is nothing to add it to.", "B+ CAD Tools"); return; }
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

            Action<string> say = t => { status.Text = t; answer.Text = t; answer.Visible = t.Length > 0; hint.Visible = t.Length == 0; };
            updBtn.Click += (s, e) =>
            {
                updBtn.Enabled = false; say("Checking GitHub for a newer version..."); Application.DoEvents();
                try
                {
                    using (var http = new HttpClient())
                    {
                        http.Timeout = TimeSpan.FromSeconds(25);
                        http.DefaultRequestHeaders.Add("User-Agent", "BPlusCadTools-Manager");
                        var newest = Updater.Newest(http.GetStringAsync(Updater.ReleasesUrl).GetAwaiter().GetResult());
                        if (newest == null) { say("No release could be read from GitHub. Check the internet connection and try again."); return; }
                        if (!Updater.IsNewer(newest, Version)) { say("You have the newest version (" + Version + ")."); return; }
                        if (MessageBox.Show(f, "Version " + newest.Version + " is available; you have " + Version + ".\n\nDownload and run its setup now? AutoCAD is asked to close the usual way first, so you can save your drawings there.", "B+ CAD Tools", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes) { status.Text = "Update cancelled."; return; }
                        say("Downloading " + newest.Version + "..."); Application.DoEvents();
                        byte[] sums = http.GetByteArrayAsync(newest.SumsUrl).GetAwaiter().GetResult();
                        byte[] setup = http.GetByteArrayAsync(newest.InstallerUrl).GetAwaiter().GetResult();
                        string want = Updater.HashFor(System.Text.Encoding.UTF8.GetString(sums), Updater.InstallerAsset), got;
                        using (var ms = new MemoryStream(setup)) got = Updater.Sha256Hex(ms);
                        if (!string.Equals(want, got, StringComparison.OrdinalIgnoreCase))
                        {
                            say("The download did not match its checksum, so nothing was run.");
                            MessageBox.Show(f, "The downloaded setup does not match the checksum published with it, so it was not run. Try again later.", "B+ CAD Tools");
                            return;
                        }
                        string file = Path.Combine(Path.GetTempPath(), "BPlusCadTools-Setup-" + newest.Version + ".exe");
                        File.WriteAllBytes(file, setup);
                        say("Starting the setup for " + newest.Version + "...");
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
                        say("The setup window is open: finish the update there.");
                    }
                }
                catch (Exception ex) { say("Could not update: " + ex.Message); }
                finally { updBtn.Enabled = true; }
            };

            setBtn.Click += (s, e) => { ShowSettings(f); };
            return f;
        }

        public static void Show()
        {
            Application.EnableVisualStyles();
            DarkApp();
            var f = Build(InstallLogic.DefaultTarget());
            Application.Run(f);
        }

        /// <summary>The position and size every control had when it was built, so one factor can be applied to them as often
        /// as the window is laid out without the layout ever compounding.</summary>
        static Dictionary<Control, Rectangle> DesignOf(Control root)
        {
            var d = new Dictionary<Control, Rectangle>();
            Action<Control> walk = null;
            walk = r => { foreach (Control c in r.Controls) { d[c] = c.Bounds; walk(c); } };
            walk(root);
            return d;
        }

        /// <summary>Puts every control where its design numbers times k say. Fonts are left alone: a point size is physical and
        /// Windows already draws it bigger on a scaled screen.</summary>
        static void PlaceFromDesign(Control root, Dictionary<Control, Rectangle> design, float k)
        {
            foreach (Control c in root.Controls)
            {
                Rectangle b;
                if (design.TryGetValue(c, out b))
                {
                    switch (c.Dock)
                    {
                        case DockStyle.None:
                            c.SetBounds((int)Math.Round(b.X * k), (int)Math.Round(b.Y * k), (int)Math.Round(b.Width * k), (int)Math.Round(b.Height * k));
                            break;
                        case DockStyle.Bottom:
                        case DockStyle.Top:
                            c.Height = (int)Math.Round(b.Height * k);
                            break;
                        case DockStyle.Left:
                        case DockStyle.Right:
                            c.Width = (int)Math.Round(b.Width * k);
                            break;
                    }
                }
                PlaceFromDesign(c, design, k);
            }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        static extern bool AllowDarkModeForWindow(IntPtr hWnd, bool allow);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>Windows draws scrollbars, dropdown lists and text boxes in its own white unless each control is told to use the
        /// dark theme. This walks the window and tells every one of them, so no white strip is left in a dark window.</summary>
        /// <summary>Tells Windows this program is a dark one, once. Without it Windows paints text boxes and dropdowns white no
        /// matter what colour they are given; with it, its own parts (fields, lists, scrollbars, menus) come out dark too.</summary>
        public static void DarkApp()
        {
            try { SetPreferredAppMode(2); } catch { }
        }

        static void DarkChrome(Control root)
        {
            try
            {
                if (root.IsHandleCreated)
                {
                    AllowDarkModeForWindow(root.Handle, true);
                    // Lists, fields and scrollbars take the dark theme. (Taking the theme off a field to force its background
                    // hung the window on the test machine, so the fields keep the theme and their own colour.)
                    SetWindowTheme(root.Handle, "DarkMode_Explorer", null);
                }
            }
            catch { }
            foreach (Control c in root.Controls) DarkChrome(c);
        }

        static void DarkTitleBar(Form f)
        {
            f.HandleCreated += (s, e) =>
            {
                try { int on = 1; if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); } catch { }
            };
        }

        /// <summary>A text field in the window's own colours: Windows paints a themed text box white whatever colour it is given,
        /// so the box sits borderless inside a frame we paint, and we draw its border.</summary>
        static TextBox DarkBox(Control parent, int x, int y, int w, bool password = false)
        {
            var frame = new Panel { Left = x, Top = y, Width = w, Height = 24, BackColor = Field };
            frame.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(74, 88, 104))) e.Graphics.DrawRectangle(p, 0, 0, frame.Width - 1, frame.Height - 1);
            };
            var box = new TextBox
            {
                Left = 4, Top = 3, Width = w - 8, BorderStyle = BorderStyle.None,
                BackColor = Field, ForeColor = Text, Font = Body, UseSystemPasswordChar = password
            };
            frame.Controls.Add(box);
            parent.Controls.Add(frame);
            return box;
        }

        /// <summary>A dropdown drawn in the window's own colours: the closed box, its arrow and its list are all ours, because
        /// Windows paints a themed combo box white whatever colour it is given.</summary>
        sealed class Picker : Panel
        {
            public string Value;
            readonly string[] _items;
            readonly Action _changed;
            public Picker(int x, int y, int w, string[] items, string selected, Action changed)
            {
                Left = x; Top = y; Width = w; Height = 24; BackColor = Manager.Field; Cursor = Cursors.Hand;
                _items = items; Value = selected; _changed = changed;
                if (Array.IndexOf(_items, Value) < 0) Value = _items.Length > 0 ? _items[0] : "";
                Paint += (s, e) =>
                {
                    using (var p2 = new Pen(Color.FromArgb(74, 88, 104))) e.Graphics.DrawRectangle(p2, 0, 0, Width - 1, Height - 1);
                    TextRenderer.DrawText(e.Graphics, Value, Font, new Rectangle(6, 0, Width - 28, Height), Manager.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    int cx = Width - 14, cy = Height / 2 - 2;
                    using (var b2 = new SolidBrush(Manager.Text)) e.Graphics.FillPolygon(b2, new[] { new Point(cx - 4, cy), new Point(cx + 4, cy), new Point(cx, cy + 5) });
                };
                Click += (s, e) =>
                {
                    var m = new ContextMenuStrip { BackColor = Manager.Field, ForeColor = Manager.Text, Renderer = new ToolStripProfessionalRenderer() };
                    foreach (var it in _items)
                    {
                        var mi = new ToolStripMenuItem(it) { BackColor = Manager.Field, ForeColor = Manager.Text };
                        var chosen = it;
                        mi.Click += (a2, b2) => { Value = chosen; Invalidate(); if (_changed != null) _changed(); };
                        m.Items.Add(mi);
                    }
                    m.Show(this, new Point(0, Height));
                };
            }
        }

        /// <summary>A dropdown in the window's own colours: Windows' own drawing ignores a dark background.</summary>
        static ComboBox Combo(int x, int y, int w, object[] items, string selected)
        {
            var cb = new ComboBox { Left = x, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Field, ForeColor = Text, FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed, Font = Body };
            cb.Items.AddRange(items);
            cb.SelectedItem = selected; if (cb.SelectedIndex < 0) cb.SelectedIndex = 0;
            cb.DrawItem += (s, e) =>
            {
                using (var b = new SolidBrush(Field)) e.Graphics.FillRectangle(b, e.Bounds);
                string t = e.Index >= 0 && e.Index < cb.Items.Count ? Convert.ToString(cb.Items[e.Index]) : cb.Text;
                TextRenderer.DrawText(e.Graphics, t, cb.Font, new Rectangle(e.Bounds.X + 3, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height), Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            return cb;
        }

        /// <summary>The font size every control was built with.</summary>
        static Dictionary<Control, float> FontsOf(Control root)
        {
            var d = new Dictionary<Control, float>();
            Action<Control> walk = null;
            walk = r => { foreach (Control c in r.Controls) { try { if (c.Font != null) d[c] = c.Font.Size; } catch { } walk(c); } };
            walk(root);
            return d;
        }

        /// <summary>Sets every font to its design size times k. k of 1 leaves them alone: a point size is physical, so Windows
        /// already draws it bigger on a scaled screen. It is only used when a window had to be made smaller than the screen's own
        /// scale to fit the screen, so the text shrinks with the boxes instead of being cut off.</summary>
        static void ApplyFonts(Control root, Dictionary<Control, float> design, float k)
        {
            if (Math.Abs(k - 1f) < 0.01f) return;
            foreach (Control c in root.Controls)
            {
                float fs;
                if (design.TryGetValue(c, out fs)) { try { c.Font = new Font(c.Font.FontFamily, Math.Max(6f, fs * k), c.Font.Style); } catch { } }
                ApplyFonts(c, design, k);
            }
        }

        /// <summary>The screen's own scale, or the one the preview harness asks for.</summary>
        static float DpiScale(Control c, float scale)
        {
            if (scale > 0) return scale;
            try { using (var g = c.CreateGraphics()) return Math.Max(1f, g.DpiY / 96f); } catch { return 1f; }
        }

        static Rectangle WorkArea(Form f)
        {
            return PreviewWorkArea.IsEmpty ? Screen.FromControl(f).WorkingArea : new Rectangle(0, 0, PreviewWorkArea.Width, PreviewWorkArea.Height);
        }

        /// <summary>Only the preview harness sets this: the test machine's screen is at 100 per cent, so the text is scaled here
        /// to be as big as it would be on a screen at the scale being tested.</summary>
        public static bool SimulateText = false;
        /// <summary>Only the preview harness sets this: the name to show as found, for a test machine with no AutoCAD on it.</summary>
        public static string PreviewFound = null;

        /// <summary>The logo at its highest resolution: the largest frame in the icon file, not the 32 pixel one Windows hands
        /// back by default, which is what made the big logo look blurred.</summary>
        public static Bitmap Logo(string target)
        {
            try
            {
                string ico = Path.Combine(target, "Contents", "BPlusCadTools.ico");
                if (File.Exists(ico)) { using (var ic = new Icon(ico, new Size(256, 256))) return ic.ToBitmap(); }
                using (var s2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    if (s2 != null) { using (var ic = new Icon(s2, new Size(256, 256))) return ic.ToBitmap(); }
            }
            catch { }
            return null;
        }

        /// <summary>Draws an image into a box at the box's exact size with high-quality smoothing, for every scale.</summary>
        static void DrawSharp(PictureBox box, Image img)
        {
            if (img == null) return;
            box.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.DrawImage(img, new Rectangle(0, 0, box.ClientSize.Width, box.ClientSize.Height));
            };
            box.Invalidate();
        }

        /// <summary>The tool's own icon: the copy in the installed bundle, or the one inside this program.</summary>
        static Icon AppIcon(string target)
        {
            try
            {
                string ico = Path.Combine(target, "Contents", "BPlusCadTools.ico");
                if (File.Exists(ico)) return new Icon(ico);
            }
            catch { }
            try
            {
                using (var s2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    if (s2 != null) return new Icon(s2);
            }
            catch { }
            return null;
        }

        static string Shorten(string s, int n) { if (string.IsNullOrEmpty(s)) return ""; return s.Length <= n ? s : s.Substring(0, n - 1).TrimEnd() + "…"; }

        /// <summary>The settings the tool reads from this same file. Only what makes sense without a drawing is offered.</summary>
        static void ShowSettings(Form owner)
        {
            using (var f = BuildSettings()) { f.ShowDialog(owner); }
        }

        /// <summary>The settings window, built but not shown, laid out from its design numbers at the real screen scale and
        /// capped to the work area, so no field or button is cut off on a large text scale or a small screen.</summary>
        public static Form BuildSettings()
        {
            var kv = new KvFile(SettingsPath);
            var f = new Form
            {
                Text = "B+ CAD Tools - settings", BackColor = Bar, ForeColor = Text, Font = Body,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(540, 740), ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.None, ShowIcon = true
            };
            try { var ic = AppIcon(InstallLogic.DefaultTarget()); if (ic != null) f.Icon = ic; } catch { }
            DarkTitleBar(f);
            f.Shown += (s0, e0) => DarkChrome(f);
            var bar = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Bar };
            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = false, BackColor = Bar };
            var content = new Panel { Left = 0, Top = 0, Width = 520, Height = 700, BackColor = Bar };
            body.Controls.Add(content);
            f.Controls.Add(body); f.Controls.Add(bar); bar.BringToFront(); body.BringToFront();
            {
                // One line that fits the dialog at 100 per cent, so it is not cut off at the right on any scale.
                content.Controls.Add(L("A change here is used by the tool, in a running AutoCAD too.", 18, 14, 500, Sub, Dim));
                content.Controls.Add(L("Map data allowed per month (MB)", 18, 50, 320));
                var cap = DarkBox(body, 350, 47, 90); cap.Text = kv.GetInt("capMb", 100).ToString();
                content.Controls.Add(L("Map type", 18, 84, 320));
                var kind = new Picker(350, 81, 160, new[] { "satellite", "roadmap", "hybrid" }, kv.Get("kind", "satellite"), null);
                content.Controls.Add(L("Text height for labels (metres)", 18, 118, 320));
                var th = DarkBox(body, 350, 115, 90); th.Text = kv.Get("textHeight", "1");
                var autoT = new CheckBox { Left = 18, Top = 148, Width = 500, Text = "Text height automatic from the drawing scale", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("autoText", 1) == 1 };
                content.Controls.Add(L("Point file order", 18, 184, 320));
                var ord = new Picker(350, 181, 120, new[] { "PENZD", "PNEZD", "PENZ", "PNEZ", "PEN" }, kv.Get("pointOrder", "PENZD"), null);
                content.Controls.Add(L("Decimals in exports", 18, 218, 320));
                var dec = DarkBox(body, 350, 215, 70); dec.Text = Math.Max(0, Math.Min(8, kv.GetInt("decimals", 3))).ToString();
                content.Controls.Add(L("Language", 18, 252, 320));
                var lang = new Picker(350, 249, 160, new[] { "auto", "ar", "en" }, kv.Get("language", "auto"), null);
                var autoUpd = new CheckBox { Left = 18, Top = 284, Width = 500, Text = "Check for updates when AutoCAD starts (at most once a day)", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("autoUpdate", 1) == 1 };
                // the text fields bring their own frame, so only the others are added here
                content.Controls.AddRange(new Control[] { kind, autoT, ord, lang, autoUpd });

                // The live map key, entered here as well as inside AutoCAD. It goes through the same KeyStore, so the tool reads
                // exactly what is saved here; the box is masked, the key is never written to a log or shown again, and an empty
                // box leaves a saved key alone.
                content.Controls.Add(L("Live map key (Esri)", 18, 322, 300, Bold));
                var keyState = L("", 18, 348, 500, Sub, Dim);
                content.Controls.Add(keyState);
                var keyBox = DarkBox(body, 18, 372, 300, true);
                var saveKey = B("Save key", 326, 370, 0, true, 30);
                var delKey = B("Remove key", 18, 406, 0, false, 30);
                var openKey = B("Get a key...", 128, 406, 0, false, 30);
                content.Controls.AddRange(new Control[] { saveKey, delKey, openKey });
                var keyNote = L("", 18, 440, 500, Sub, Dim); keyNote.Height = 26;
                var guide = L("1. Sign up free at location.arcgis.com, then in the portal: New item > Developer credentials > API key credentials.\n2. Choose Public application, tick both Basemaps privileges (Static basemap tiles and Basemap styles service), set the expiry to a year, and copy the key (Esri shows it once).\n3. Paste it above and press Save key.", 18, 470, 500, Sub, Dim);
                guide.Height = 84;
                var terms = new CheckBox { Left = 18, Top = 560, Width = 500, Height = 34, Text = "I accept the map terms: the imagery is for viewing only, I will not trace or digitize from it, and I keep the Esri credit line.", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("terms", 0) == 1 };
                var flip = new CheckBox { Left = 18, Top = 600, Width = 500, Text = "Flip the image rows (only if a map ever looks upside down)", ForeColor = Text, BackColor = Color.Transparent, Checked = kv.GetInt("flipRows", 1) == 1 };
                content.Controls.AddRange(new Control[] { keyNote, guide, terms, flip });
                content.Controls.Add(L("Map opacity under the drawing (per cent)", 18, 640, 320));
                var opac = DarkBox(body, 350, 640, 70); opac.Text = Math.Max(10, Math.Min(100, kv.GetInt("opacity", 100))).ToString();
                Action showKeyState = () =>
                {
                    bool has = false; try { has = KeyStore.HasEsriKey; } catch { }
                    keyState.Text = has ? "A map key is saved on this computer." : "No map key is saved yet.";
                    keyState.ForeColor = has ? Text : Color.FromArgb(255, 200, 90);
                    delKey.BackColor = has ? Accent2 : Card;   // never greyed: a greyed button on dark is unreadable
                };
                showKeyState();
                saveKey.Click += (s2, e2) =>
                {
                    string typed = (keyBox.Text ?? "").Trim();
                    if (typed.Length == 0) { keyNote.ForeColor = Color.FromArgb(255, 200, 90); keyNote.Text = "Paste the key in the box first."; return; }
                    try
                    {
                        KeyStore.SetEsri(typed);   // the same store the tool reads, never logged, never shown again
                        keyBox.Text = ""; keyNote.ForeColor = Dim; keyNote.Text = "Saved. The tool uses it straight away.";
                        showKeyState();
                    }
                    catch (Exception ex) { keyNote.ForeColor = Color.FromArgb(255, 140, 140); keyNote.Text = "Could not save the key: " + ex.Message; }
                };
                delKey.Click += (s2, e2) =>
                {
                    if (!KeyStore.HasEsriKey) { keyNote.ForeColor = Color.FromArgb(255, 200, 90); keyNote.Text = "There is no saved key to remove."; return; }
                    try { KeyStore.SetEsri(""); keyNote.ForeColor = Dim; keyNote.Text = "The saved key was removed."; showKeyState(); }
                    catch (Exception ex) { keyNote.Text = "Could not remove the key: " + ex.Message; }
                };
                openKey.Click += (s2, e2) => Open("https://location.arcgis.com/");
                // the dialog scrolls with the same scrollbar the window uses
                const int SbWidth2 = 12;
                int sscroll = 0;
                Action scrollTo2 = () =>
                {
                    int max = Math.Max(0, content.Height - body.ClientSize.Height);
                    if (sscroll > max) sscroll = max;
                    if (sscroll < 0) sscroll = 0;
                    content.Top = -sscroll;
                    body.Invalidate();
                };
                body.Paint += (s2, e2) =>
                {
                    int max = Math.Max(0, content.Height - body.ClientSize.Height);
                    if (max <= 0) return;
                    int h = body.ClientSize.Height, w = body.ClientSize.Width;
                    int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                    int top = (int)((double)(h - thumb) * sscroll / max);
                    using (var track = new SolidBrush(Color.FromArgb(18, 22, 28))) e2.Graphics.FillRectangle(track, w - SbWidth2, 0, SbWidth2, h);
                    using (var th = new SolidBrush(Color.FromArgb(96, 112, 130))) e2.Graphics.FillRectangle(th, w - SbWidth2 + 3, top + 2, SbWidth2 - 6, thumb - 4);
                };
                Action<Control> wheel2 = null;
                wheel2 = c => { c.MouseWheel += (s2, e2) => { sscroll -= e2.Delta; scrollTo2(); }; foreach (Control k in c.Controls) wheel2(k); };
                wheel2(body);
                bool drag2 = false; int dragY2 = 0, dragStart2 = 0;
                body.MouseDown += (s2, e2) =>
                {
                    if (e2.X < body.ClientSize.Width - SbWidth2) return;
                    int max = Math.Max(0, content.Height - body.ClientSize.Height);
                    if (max <= 0) return;
                    int h = body.ClientSize.Height;
                    int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                    int top = (int)((double)(h - thumb) * sscroll / max);
                    if (e2.Y >= top && e2.Y <= top + thumb) { drag2 = true; dragY2 = e2.Y; dragStart2 = sscroll; }
                    else { sscroll = (int)((double)(e2.Y - thumb / 2) * max / Math.Max(1, h - thumb)); scrollTo2(); }
                };
                body.MouseMove += (s2, e2) =>
                {
                    if (!drag2) return;
                    int max = Math.Max(0, content.Height - body.ClientSize.Height);
                    int h = body.ClientSize.Height;
                    int thumb = Math.Max(36, (int)((double)h * h / content.Height));
                    sscroll = dragStart2 + (int)((double)(e2.Y - dragY2) * max / Math.Max(1, h - thumb));
                    scrollTo2();
                };
                body.MouseUp += (s2, e2) => { drag2 = false; };
                body.Resize += (s2, e2) => scrollTo2();
                Action<Control> focusScroll2 = null;
                focusScroll2 = c =>
                {
                    c.Enter += (s2, e2) =>
                    {
                        try
                        {
                            var r = c.RectangleToScreen(c.ClientRectangle);
                            var b2 = body.RectangleToScreen(body.ClientRectangle);
                            if (r.Bottom > b2.Bottom) { sscroll += r.Bottom - b2.Bottom + 8; scrollTo2(); }
                            else if (r.Top < b2.Top) { sscroll -= b2.Top - r.Top + 8; scrollTo2(); }
                        }
                        catch { }
                    };
                    foreach (Control k in c.Controls) focusScroll2(k);
                };
                focusScroll2(content);

                var ok = B("Save", 18, 8, 110, true); var cancel = B("Cancel", 138, 8, 110);
                body.Controls.AddRange(new Control[] { ok, cancel });
                ok.Click += (s, e) =>
                {
                    double h; int capMb;
                    if (!double.TryParse(th.Text, out h) || h <= 0 || h > 50) { MessageBox.Show(f, "Text height must be a number above zero and not more than 50.", "B+ CAD Tools"); return; }
                    if (!int.TryParse(cap.Text, out capMb) || capMb < 1 || capMb > 5000) { MessageBox.Show(f, "Map data must be a whole number of MB from 1 to 5000.", "B+ CAD Tools"); return; }
                    kv.Set("capMb", capMb); kv.Set("kind", kind.Value); kv.Set("textHeight", th.Text.Trim());
                    kv.Set("autoText", autoT.Checked ? 1 : 0); kv.Set("pointOrder", ord.Value);
                    int decimals, opacity;
                    if (!int.TryParse(dec.Text.Trim(), out decimals) || decimals < 0 || decimals > 8) { MessageBox.Show(f, "Decimals must be a whole number from 0 to 8.", "B+ CAD Tools"); return; }
                    if (!int.TryParse(opac.Text.Trim(), out opacity) || opacity < 10 || opacity > 100) { MessageBox.Show(f, "Opacity must be a whole number from 10 to 100.", "B+ CAD Tools"); return; }
                    kv.Set("decimals", decimals); kv.Set("language", lang.Value); kv.Set("autoUpdate", autoUpd.Checked ? 1 : 0);
                    kv.Set("terms", terms.Checked ? 1 : 0); kv.Set("flipRows", flip.Checked ? 1 : 0); kv.Set("opacity", opacity);
                    kv.Save();
                    MessageBox.Show(f, "Saved. The tool uses these the next time it reads them, in a running AutoCAD too.", "B+ CAD Tools");
                    f.DialogResult = DialogResult.OK;
                };
                cancel.Click += (s, e) => f.DialogResult = DialogResult.Cancel;
                foreach (var b in new[] { saveKey, delKey, openKey }) b.Width = Math.Max(90, TextRenderer.MeasureText(b.Text, b.Font).Width + 30);
                openKey.Left = delKey.Right + 10;
                bar.Controls.AddRange(new Control[] { ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;

                var design = DesignOf(f);
                var fonts = FontsOf(f);
                Action sizeUp = () =>
                {
                    var wa = WorkArea(f);
                    float dpiSc = DpiScale(f, PreviewScale);
                    float fontK = SimulateText && PreviewScale > 0 ? dpiSc : 1f;
                    float widthFit = Math.Min(1f, Math.Max(0.75f, (wa.Width - 20) / (540f * dpiSc)));
                    float sc = dpiSc * widthFit; fontK *= widthFit;
                    PlaceFromDesign(f, design, sc);
                    ApplyFonts(f, fonts, fontK);
                    int w = Math.Min((int)Math.Ceiling(540 * sc), wa.Width - 20), h = Math.Min((int)Math.Ceiling(740 * sc), wa.Height - 40);
                    f.ClientSize = new Size(w, h);
                    // the body scrolls down only with our own scrollbar; the Save and Cancel bar is always in view
                    content.Height = (int)Math.Ceiling(700 * sc);
                    scrollTo2();
                    f.Location = new Point(wa.Left + (wa.Width - f.Width) / 2, wa.Top + Math.Max(0, (wa.Height - f.Height) / 2));
                };
                f.Load += (s0, e0) => sizeUp();
                f.Shown += (s0, e0) => sizeUp();
            }
            return f;
        }
    }
}
