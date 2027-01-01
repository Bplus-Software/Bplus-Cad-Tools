using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    static class Ribbon
    {
        const string TabId = "BPLUS_CADTOOLS_TAB";
        static bool _hooked, _dupLogged;
        const string TabTitle = "B+ CAD Tools";
        static DateTime _last = DateTime.MinValue; static bool _wsHooked; static int _readded;
        public static void Install()
        {
            if (!_wsHooked)
            {   // kept for the whole session: a workspace change or a ribbon reload can drop a tab built only in code
                _wsHooked = true;
                try { AcApp.SystemVariableChanged += (s, e) => { if (string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase)) _last = DateTime.MinValue; }; } catch { }
                AcApp.Idle += OnWatch;
                try { Engine.OnChanged += SyncMapToggle; } catch { }
            }
            if (TryBuild()) return;
            if (_hooked) return; _hooked = true;
            ComponentManager.ItemInitialized += OnInit;
            AcApp.Idle += OnIdle;
        }
        static void OnInit(object s, RibbonItemEventArgs e) { if (ComponentManager.Ribbon != null && TryBuild()) Unhook(); }
        static void OnIdle(object s, EventArgs e) { if (ComponentManager.Ribbon != null && TryBuild()) Unhook(); }
        static void Unhook() { ComponentManager.ItemInitialized -= OnInit; AcApp.Idle -= OnIdle; _hooked = false; }

        /// <summary>At most every 2 seconds: if the tab is missing, add it again; if the tab from the menu file and the one built in code are both there, drop the one built in code.</summary>
        static void OnWatch(object s, EventArgs e)
        {
            if ((DateTime.UtcNow - _last).TotalSeconds < 2) return; _last = DateTime.UtcNow;
            try
            {
                var rc = ComponentManager.Ribbon; if (rc == null) return;
                int ours = 0, all = 0;
                foreach (var t in rc.Tabs)
                {
                    if (t.Id != null && (t.Id == TabId || t.Id.StartsWith(TabId + "_", StringComparison.Ordinal))) ours++;
                    if (t.Title != null && (t.Title == TabTitle || t.Title.StartsWith(TabTitle + " ", StringComparison.Ordinal))) all++;
                }
                if (ours < _expectedTabs) { if (TryBuild()) { _readded++; Log.Write("A B+ ribbon tab was missing and was added again (" + _readded + ")."); } }
                else if (all > ours) { if (!_dupLogged) { _dupLogged = true; Log.Write("Ribbon: more B+ tabs are present than this build makes. Nothing is removed while Civil 3D runs; BPRIBBONRESET removes the extra one."); } }
            }
            catch (Exception ex) { Log.Write("Ribbon watch: " + ex.Message); }
        }
        public static bool AddNow() { _last = DateTime.MinValue; try { return TryBuild(); } catch { return false; } }

        public static void SavePng(int size, string kind, string path)
        {
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(Icon(size, kind))); using (var fs = File.Create(path)) enc.Save(fs);
        }

        static int _expectedTabs = 1, _widthTries;
        /// <summary>How many B+ tabs this screen needs. More than one means the ribbon is too narrow for a single tab.</summary>
        public static int TabsNeeded { get { return _expectedTabs < 1 ? 1 : _expectedTabs; } }

        /// <summary>Usable width of the ribbon panel strip. A window narrower than the whole tab is why panels ran off the screen:
        /// on a 1920 screen at 150% Windows scaling the ribbon is about 1280 DIP wide, and the B+ panels need more than twice that.</summary>
        static double AvailableWidth()
        {
            try
            {
                var rc = ComponentManager.Ribbon;
                double w = rc == null ? 0 : rc.ActualWidth;
                if (double.IsNaN(w) || w < 400)
                {   // the ribbon has not been laid out yet: use the screen width in DIPs
                    try
                    {
                        double scale = 1.0;
                        try { scale = System.Windows.Media.VisualTreeHelper.GetDpi(rc).DpiScaleX; } catch { }
                        if (scale < 0.5) scale = 1.0;
                        w = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Width / scale;
                    }
                    catch { }
                }
                if (double.IsNaN(w) || w < 400) w = 1280;
                return Math.Max(400, (w - 40) * 0.94);
            }
            catch { return 1280; }
        }

        /// <summary>The B+ panels, packed onto as many tabs as the ribbon width needs. Labels are never hidden and panels never collapse.</summary>
        static List<RibbonTab> MakeTabs()
        {
            var hidden = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var c in (Config.HiddenTools ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)) hidden.Add(c.Trim()); } catch { }
            // What the window outside AutoCAD lists: the same buttons, written where it can read them.
            try
            {
                var lines = new System.Collections.Generic.List<string>();
                foreach (var row in RibbonLayout.Catalog(Ar.T)) lines.Add(string.Join("|", row));
                System.IO.File.WriteAllLines(System.IO.Path.Combine(Paths.Dir, "tools.txt"), lines.ToArray());
            }
            catch (Exception e) { Log.Write("Writing the tool list: " + e.Message); }
            // A panel whose tools are all hidden is not a panel any more: it takes no width and no tab.
            var panels = new List<RibbonLayout.Panel>();
            foreach (var p in RibbonLayout.Create(Ar.T, c => hidden.Contains(c))) if (p.Buttons != null && p.Buttons.Length > 0) panels.Add(p);
            if (panels.Count == 0) panels.Add(new RibbonLayout.Panel(Ar.T("Tools"), false, new RibbonLayout.Button[0]));
            var widths = new List<double>();
            foreach (var panel in panels) widths.Add(MeasurePanel(panel));
            var counts = RibbonLayout.PackTabs(widths, AvailableWidth(), 2);   // he asked for two tabs at most
            var tabs = new List<RibbonTab>();
            int at = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                var tab = new RibbonTab { Title = i == 0 ? TabTitle : TabTitle + " " + (i + 1), Id = i == 0 ? TabId : TabId + "_" + (i + 1) };
                double total = 0; for (int k = 0; k < counts[i]; k++) total += widths[at + k];
                bool fits = total <= AvailableWidth();   // a tab that has to hold more than the ribbon can fold its panels, never run off the screen
                for (int k = 0; k < counts[i]; k++) tab.Panels.Add(MakePanel(panels[at + k], fits));
                tabs.Add(tab); at += counts[i];
            }
            return tabs;
        }

        static RibbonPanel MakePanel(RibbonLayout.Panel panel, bool fits)
        {
            var src = new RibbonPanelSource { Title = panel.Title };
            if (panel.Large) src.Items.Add(Button(panel.Buttons[0], true));
            else AddStack(src, panel.Buttons);
            var view = new RibbonPanel { Source = src };
            // Text hiding and collapsing the entire panel are different host decisions. When the tab has to hold more than the
            // ribbon is wide, the host may fold panels instead of pushing them past the screen edge.
            view.ResizeStyle |= RibbonResizeStyles.NeverHideText;
            if (fits) view.ResizeStyle |= RibbonResizeStyles.NeverCollapsePanel;
            return view;
        }

        static System.Windows.Media.FormattedText Label(string label)
        {
            var font = new System.Windows.Media.Typeface(System.Windows.SystemFonts.MessageFontFamily,
                System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal);
            var flow = Ar.On ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;
            var rc = ComponentManager.Ribbon;
            var dpi = rc == null ? 1.0 : System.Windows.Media.VisualTreeHelper.GetDpi(rc).PixelsPerDip;
            return new System.Windows.Media.FormattedText(label, System.Globalization.CultureInfo.CurrentUICulture, flow, font,
                System.Windows.SystemFonts.MessageFontSize, System.Windows.Media.Brushes.Black, dpi);
        }

        /// <summary>Rough width of one panel: its stacks plus the panel's own insets.</summary>
        static double MeasurePanel(RibbonLayout.Panel panel)
        {
            double w = 0;
            if (panel.Large) w = Label(panel.Buttons[0].Label).Width + 34;
            else foreach (var c in StackWidths(panel.Buttons)) w += c;
            return Math.Max(64, w) + 14;
        }

        /// <summary>Width of each column of small buttons: the longest label in that column plus icon, gap and insets.</summary>
        static double[] StackWidths(RibbonLayout.Button[] buttons)
        {
            const int rows = RibbonLayout.Rows;
            var widths = new double[(buttons.Length + rows - 1) / rows];
            for (int i = 0; i < buttons.Length; i++)
            {
                // The map data button carries a number rather than its own name, so its width is measured from the number.
                string shown = buttons[i].Command.Trim() == "BPMAPUSAGE" && !string.IsNullOrEmpty(Engine.UsageLabel) ? Engine.UsageLabel
                    : buttons[i].Command.Trim() == "BPMAPQUALITY" ? Engine.QualityLabel : buttons[i].Label;
                widths[i / rows] = Math.Max(widths[i / rows], RibbonLayout.StackWidth(Label(shown).Width));
            }
            return widths;
        }

        static RibbonToggleButton _mapToggle;

        /// <summary>The map button is a box that shows its own state: pressed and bright when the map is on, flat and dim when
        /// it is off. One press shows or hides the map that is already in the drawing.</summary>
        static RibbonButton MapToggle(RibbonLayout.Button b)
        {
            var t = new RibbonToggleButton
            {
                Text = b.Label, ShowText = true, ShowImage = true,
                Size = RibbonItemSize.Standard, Orientation = System.Windows.Controls.Orientation.Horizontal,
                Image = Icon(16, Engine.On ? "map" : "mapdim"), LargeImage = Icon(32, Engine.On ? "map" : "mapdim"),
                CommandHandler = new Cmd(b.Command), CommandParameter = b.Command, ToolTip = b.Tip,
                IsChecked = Engine.On
            };
            _mapToggle = t;
            SyncMapToggle(Engine.On);
            return t;
        }

        static RibbonButton _usageButton;

        /// <summary>The Maps panel carries the data figure itself, so the cost is visible without typing a command.</summary>
        static RibbonButton UsageButton(RibbonLayout.Button b)
        {
            var t = new RibbonButton
            {
                Text = Engine.UsageLabel, ShowText = true, ShowImage = true,
                Size = RibbonItemSize.Standard, Orientation = System.Windows.Controls.Orientation.Horizontal,
                Image = Icon(16, b.Icon), LargeImage = Icon(32, b.Icon),
                CommandHandler = new Cmd(b.Command), CommandParameter = b.Command, ToolTip = b.Tip
            };
            _usageButton = t;
            return t;
        }

        public static void SyncUsage()
        {
            var t = _usageButton; if (t == null) return;
            try { t.Text = Engine.UsageLabel; t.ToolTip = Engine.UsageTip; }
            catch (Exception e) { Log.Write("Map data button: " + e.Message); }
        }

        static RibbonButton _qualityButton;

        /// <summary>The quality button shows the setting itself ("Quality: High") and opens the four choices.</summary>
        static RibbonButton QualityButton(RibbonLayout.Button b)
        {
            var t = new RibbonButton
            {
                Text = Engine.QualityLabel, ShowText = true, ShowImage = true,
                Size = RibbonItemSize.Standard, Orientation = System.Windows.Controls.Orientation.Horizontal,
                Image = Icon(16, b.Icon), LargeImage = Icon(32, b.Icon),
                CommandHandler = new Cmd(b.Command), CommandParameter = b.Command, ToolTip = b.Tip
            };
            _qualityButton = t;
            return t;
        }

        /// <summary>The quality button says what is chosen, so the setting is visible without opening anything.</summary>
        public static void SyncQuality()
        {
            var t = _qualityButton; if (t == null) return;
            try { t.Text = Engine.QualityLabel; } catch (Exception e) { Log.Write("Quality button: " + e.Message); }
        }

        static void SyncMapToggle(bool on)
        {
            var t = _mapToggle;
            if (t == null) return;
            try
            {
                t.IsChecked = on;
                t.Image = Icon(16, on ? "map" : "mapdim");
                t.LargeImage = Icon(32, on ? "map" : "mapdim");
                t.ToolTip = on ? Ar.T("The map is on. Press to hide it: it stays in the drawing, so showing it again costs no data.") : Ar.T("The map is off. Press to show it again: nothing is downloaded if it is already in the drawing.");
            }
            catch (Exception e) { Log.Write("Map button: " + e.Message); }
        }

        static RibbonButton Button(RibbonLayout.Button b, bool large)
        {
            return new RibbonButton
            {
                Text = b.Label, ShowText = true, ShowImage = true,
                Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
                Orientation = large ? System.Windows.Controls.Orientation.Vertical : System.Windows.Controls.Orientation.Horizontal,
                Image = Icon(16, b.Icon), LargeImage = Icon(32, b.Icon), CommandHandler = new Cmd(b.Command),
                CommandParameter = b.Command, ToolTip = b.Tip
            };
        }

        static void AddStack(RibbonPanelSource src, RibbonLayout.Button[] buttons)
        {
            const int rows = RibbonLayout.Rows;
            var rp = new RibbonRowPanel { SubPanelResizeStyle = RibbonRowPanelResizeStyle.NeverHideText };
            var widths = StackWidths(buttons);
            for (int r = 0; r < Math.Min(rows, buttons.Length); r++)
            {
                if (r > 0) rp.Items.Add(new RibbonRowBreak());
                for (int i = r; i < buttons.Length; i += rows)
                {
                    var cmd = buttons[i].Command.Trim();
                    var button = cmd == "BPGMAP" ? MapToggle(buttons[i]) : cmd == "BPMAPUSAGE" ? UsageButton(buttons[i])
                        : cmd == "BPMAPQUALITY" ? QualityButton(buttons[i]) : Button(buttons[i], false);
                    button.Width = widths[i / rows];
                    rp.Items.Add(button);
                }
            }
            src.Items.Add(rp);
        }

        static bool TryBuild()
        {
            try
            {
                var rc = ComponentManager.Ribbon; if (rc == null) return false;
                double laidOut = rc.ActualWidth;
                if ((double.IsNaN(laidOut) || laidOut < 400) && _widthTries < 12) { _widthTries++; return false; }   // let the ribbon lay out before measuring it
                var tabs = MakeTabs(); _expectedTabs = tabs.Count;
                bool added = false;
                foreach (var tab in tabs)
                {
                    bool exists = false;
                    foreach (var t in rc.Tabs) if (t.Id == tab.Id) { exists = true; break; }
                    if (exists) continue;
                    rc.Tabs.Add(tab); added = true;
                }
                if (added) Log.Write("Ribbon: " + tabs.Count + " B+ tab(s) added, labels kept visible.");
                return true;
            }
            catch (Exception e) { Log.Write("Ribbon failed: " + e.Message); return false; }
        }

        sealed class Cmd : System.Windows.Input.ICommand
        {
            readonly string _cmd;
            public Cmd(string cmd = null) { _cmd = cmd; }
            public event EventHandler CanExecuteChanged { add { } remove { } }
            public bool CanExecute(object p) { return true; }
            public void Execute(object p)
            {
                string cmd = _cmd;
                if (cmd == null) { var b = p as RibbonButton; cmd = b != null ? b.CommandParameter as string : null; }
                if (cmd == null) { Log.Write("Ribbon click with no command."); return; }
                var d = AcApp.DocumentManager.MdiActiveDocument;
                if (d != null) { d.SendStringToExecute(cmd, true, false, false); return; }
                // no drawing open: the few commands that need none still run, the rest do nothing (they need a drawing)
                try { if (!Commands.RunWithoutDocument(cmd)) Log.Write("No drawing is open, so " + cmd.Trim() + " needs one."); }
                catch (Exception e) { Log.Write("Ribbon click with no drawing: " + e.Message); }
            }
        }

        /// <summary>Every icon is redrawn big, trimmed to its drawing, and scaled to the same box and centred, so all icons have the same size and position.</summary>
        static BitmapSource Icon(int size, string kind)
        {
            using (var big = DrawIcon(128, kind))
            {
                int x0 = big.Width, y0 = big.Height, x1 = -1, y1 = -1;
                for (int y = 0; y < big.Height; y++) for (int x = 0; x < big.Width; x++) if (big.GetPixel(x, y).A > 24) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 < 0) { x0 = 0; y0 = 0; x1 = big.Width - 1; y1 = big.Height - 1; }
                int w = x1 - x0 + 1, h = y1 - y0 + 1; float box = Math.Max(w, h), target = size - (size >= 32 ? 4 : 2), sc = target / box;
                using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    float dw = w * sc, dh = h * sc; g.DrawImage(big, new RectangleF((size - dw) / 2f, (size - dh) / 2f, dw, dh), new RectangleF(x0, y0, w, h), GraphicsUnit.Pixel);
                    var ms = new MemoryStream(); bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0;
                    var bi = new BitmapImage(); bi.BeginInit(); bi.StreamSource = ms; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze(); return bi;
                }
            }
        }

        /// <summary>The ribbon's own background decides the stroke colour: white marks on the dark theme, dark marks on the light one.</summary>
        static Color Stroke()
        {
            try { if (Convert.ToInt32(AcApp.GetSystemVariable("COLORTHEME")) == 1) return Color.FromArgb(38, 44, 52); } catch { }
            return Color.FromArgb(235, 238, 242);
        }

        static Bitmap DrawIcon(int size, string kind)
        {
            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
                float s = size / 32f; var white = new Pen(Stroke(), 2f * s);
                Func<float, float> k = v => v * s;
                if (kind == "clean")
                {
                    g.DrawRectangle(white, k(5), k(6), k(18), k(20)); g.DrawLine(white, k(9), k(12), k(19), k(12)); g.DrawLine(white, k(9), k(17), k(19), k(17)); g.DrawLine(white, k(9), k(22), k(15), k(22));
                    g.DrawLine(white, k(20), k(28), k(29), k(5)); g.DrawLine(white, k(24), k(28), k(29), k(16));
                }
                else if (kind == "traverse")
                {
                    var q = new[] { new PointF(k(5), k(24)), new PointF(k(10), k(9)), new PointF(k(21), k(6)), new PointF(k(27), k(18)), new PointF(k(16), k(26)) };
                    g.DrawLines(white, q); foreach (var pt in q) g.FillEllipse(Brushes.White, pt.X - k(2.5f), pt.Y - k(2.5f), k(5), k(5));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(16), k(26), k(5), k(24));
                }
                else if (kind == "grid")
                {
                    g.DrawRectangle(white, k(4), k(4), k(24), k(24)); g.DrawLine(white, k(12), k(4), k(12), k(28)); g.DrawLine(white, k(20), k(4), k(20), k(28)); g.DrawLine(white, k(4), k(12), k(28), k(12)); g.DrawLine(white, k(4), k(20), k(28), k(20));
                    g.FillEllipse(new SolidBrush(Color.FromArgb(0, 150, 255)), k(10), k(10), k(4), k(4)); g.FillEllipse(new SolidBrush(Color.FromArgb(0, 150, 255)), k(18), k(18), k(4), k(4));
                }
                else if (kind == "axis")
                {
                    using (var dp = new Pen(Color.FromArgb(255, 90, 90), 2f * s)) { dp.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash; g.DrawLine(dp, k(10), k(11), k(10), k(29)); g.DrawLine(dp, k(22), k(11), k(22), k(29)); g.DrawLine(dp, k(3), k(20), k(29), k(20)); }
                    g.DrawEllipse(white, k(6), k(2), k(8), k(8)); g.DrawEllipse(white, k(18), k(2), k(8), k(8));
                }
                else if (kind == "dimauto")
                {
                    g.DrawRectangle(white, k(7), k(7), k(18), k(12));
                    using (var dp = new Pen(Color.FromArgb(0, 200, 120), 2f * s)) { g.DrawLine(dp, k(7), k(25), k(25), k(25)); g.DrawLine(dp, k(7), k(22), k(7), k(28)); g.DrawLine(dp, k(25), k(22), k(25), k(28)); g.DrawLine(dp, k(29), k(7), k(29), k(19)); g.DrawLine(dp, k(26), k(7), k(32), k(7)); g.DrawLine(dp, k(26), k(19), k(32), k(19)); }
                }
                else if (kind == "units")
                {
                    g.DrawLine(white, k(4), k(10), k(28), k(10)); g.DrawLine(white, k(4), k(7), k(4), k(13)); g.DrawLine(white, k(28), k(7), k(28), k(13));
                    for (int u = 1; u < 6; u++) g.DrawLine(white, k(4 + u * 4), k(10), k(4 + u * 4), k(u % 2 == 0 ? 15 : 13));
                    using (var dp = new Pen(Color.FromArgb(0, 200, 120), 2f * s)) g.DrawString("m", new Font("Segoe UI", 11f * s, FontStyle.Bold), dp.Brush, k(11), k(16));
                }
                else if (kind == "scalef")
                {
                    g.DrawLine(white, k(4), k(8), k(28), k(8)); g.DrawLine(white, k(4), k(5), k(4), k(11)); g.DrawLine(white, k(28), k(5), k(28), k(11));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(4), k(24), k(22), k(24));
                    g.DrawLine(white, k(4), k(21), k(4), k(27)); g.DrawLine(white, k(22), k(21), k(22), k(27)); g.DrawLines(white, new[] { new PointF(k(22), k(14)), new PointF(k(28), k(14)) });
                }
                else if (kind == "convcs")
                {
                    g.DrawRectangle(white, k(4), k(6), k(11), k(11)); g.DrawRectangle(white, k(17), k(17), k(11), k(11));
                    g.DrawLine(white, k(16), k(9), k(26), k(9)); g.DrawLine(white, k(26), k(9), k(26), k(15)); g.DrawLine(white, k(26), k(15), k(23), k(12)); g.DrawLine(white, k(26), k(15), k(29), k(12));
                }
                else if (kind == "map")
                {
                    var pts = new[] { new PointF(4 * s, 8 * s), new PointF(12 * s, 5 * s), new PointF(20 * s, 8 * s), new PointF(28 * s, 5 * s), new PointF(28 * s, 24 * s), new PointF(20 * s, 27 * s), new PointF(12 * s, 24 * s), new PointF(4 * s, 27 * s) };
                    g.DrawPolygon(white, pts); g.DrawLine(white, 12 * s, 5 * s, 12 * s, 24 * s); g.DrawLine(white, 20 * s, 8 * s, 20 * s, 27 * s);
                }
                else if (kind == "raise")
                {
                    g.DrawEllipse(white, k(6), k(8), k(15), k(15));
                    g.DrawLine(white, k(19), k(21), k(27), k(29));
                    g.DrawLine(white, k(13.5f), k(19), k(13.5f), k(11));
                    g.DrawLine(white, k(13.5f), k(11), k(10), k(14.5f));
                    g.DrawLine(white, k(13.5f), k(11), k(17), k(14.5f));
                }
                else if (kind == "mapdim")
                {
                    using (var dimPen = new Pen(Color.FromArgb(120, Stroke().R, Stroke().G, Stroke().B), 2f * s))
                    {
                        var pts = new[] { new PointF(4 * s, 8 * s), new PointF(12 * s, 5 * s), new PointF(20 * s, 8 * s), new PointF(28 * s, 5 * s), new PointF(28 * s, 24 * s), new PointF(20 * s, 27 * s), new PointF(12 * s, 24 * s), new PointF(4 * s, 27 * s) };
                        g.DrawPolygon(dimPen, pts); g.DrawLine(dimPen, 12 * s, 5 * s, 12 * s, 24 * s); g.DrawLine(dimPen, 20 * s, 8 * s, 20 * s, 27 * s);
                    }
                }
                else if (kind == "mapsrc")
                {
                    var pts = new[] { new PointF(3 * s, 9 * s), new PointF(11 * s, 6 * s), new PointF(19 * s, 9 * s), new PointF(27 * s, 6 * s), new PointF(27 * s, 21 * s), new PointF(19 * s, 24 * s), new PointF(11 * s, 21 * s), new PointF(3 * s, 24 * s) };
                    g.DrawPolygon(white, pts);
                    using (var kp = new Pen(Color.FromArgb(0, 200, 120), 2f * s))
                    {
                        g.DrawEllipse(kp, k(18), k(20), k(7), k(7));
                        g.DrawLine(kp, k(21.5f), k(27), k(21.5f), k(31));
                        g.DrawLine(kp, k(21.5f), k(29), k(25), k(29));
                    }
                }
                else if (kind == "maptype")
                {
                    g.DrawPolygon(white, new[] { new PointF(4 * s, 12 * s), new PointF(12 * s, 8 * s), new PointF(20 * s, 12 * s), new PointF(28 * s, 8 * s) });
                    g.DrawPolygon(white, new[] { new PointF(4 * s, 19 * s), new PointF(12 * s, 15 * s), new PointF(20 * s, 19 * s), new PointF(28 * s, 15 * s) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s))
                        g.DrawPolygon(dp, new[] { new PointF(4 * s, 26 * s), new PointF(12 * s, 22 * s), new PointF(20 * s, 26 * s), new PointF(28 * s, 22 * s) });
                }
                else if (kind == "opacity")
                {
                    g.DrawRectangle(white, k(5), k(5), k(22), k(22));
                    using (var br = new SolidBrush(Color.FromArgb(0, 150, 255))) { g.FillRectangle(br, k(5), k(5), k(11), k(22)); g.FillRectangle(br, k(16), k(16), k(11), k(11)); }
                    g.DrawLine(white, k(16), k(5), k(16), k(27)); g.DrawLine(white, k(5), k(16), k(27), k(16));
                }
                else if (kind == "capture")
                {
                    g.DrawRectangle(white, k(4), k(9), k(24), k(17));
                    g.DrawRectangle(white, k(11), k(4), k(10), k(5));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) { g.DrawEllipse(dp, k(12), k(14), k(8), k(8)); g.FillEllipse(new SolidBrush(Color.FromArgb(0, 150, 255)), k(14.5f), k(16.5f), k(3), k(3)); }
                }
                else if (kind == "sharper")
                {
                    g.DrawRectangle(white, k(4), k(10), k(24), k(18));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s))
                    {
                        g.DrawLine(dp, k(16), k(25), k(16), k(6));
                        g.DrawLines(dp, new[] { new PointF(k(11), k(11)), new PointF(k(16), k(5)), new PointF(k(21), k(11)) });
                    }
                }
                else if (kind == "refresh")
                {
                    g.DrawArc(white, k(5), k(5), k(22), k(22), 40, 280);
                    g.DrawLines(white, new[] { new PointF(k(22), k(3)), new PointF(k(27), k(8)), new PointF(k(21), k(11)) });
                }
                else if (kind == "import" || kind == "export")
                {
                    g.DrawLines(white, new[] { new PointF(k(5), k(20)), new PointF(k(5), k(27)), new PointF(k(27), k(27)), new PointF(k(27), k(20)) });
                    bool down = kind == "import"; float y0 = down ? 4 : 21, y1 = down ? 21 : 4;
                    g.DrawLine(white, k(16), k(y0), k(16), k(y1)); float d = down ? -5 : 5;
                    g.DrawLines(white, new[] { new PointF(k(10), k(y1 + d)), new PointF(k(16), k(y1)), new PointF(k(22), k(y1 + d)) });
                }
                else if (kind == "layers")
                {
                    for (int i = 0; i < 3; i++) { float y = 8 + i * 6; g.DrawPolygon(white, new[] { new PointF(k(16), k(y - 4)), new PointF(k(28), k(y + 1)), new PointF(k(16), k(y + 6)), new PointF(k(4), k(y + 1)) }); }
                }
                else if (kind == "codes")
                {
                    g.DrawPolygon(white, new[] { new PointF(k(4), k(5)), new PointF(k(16), k(5)), new PointF(k(28), k(17)), new PointF(k(17), k(28)), new PointF(k(4), k(15)) });
                    g.DrawEllipse(white, k(8), k(9), k(4), k(4));
                }
                else if (kind == "connect")
                {
                    var q = new[] { new PointF(k(6), k(24)), new PointF(k(13), k(10)), new PointF(k(21), k(20)), new PointF(k(27), k(6)) };
                    g.DrawLines(white, q); foreach (var pt in q) g.FillEllipse(Brushes.White, pt.X - k(2.5f), pt.Y - k(2.5f), k(5), k(5));
                }
                else if (kind == "qa")
                {
                    g.DrawEllipse(white, k(4), k(4), k(24), k(24)); g.DrawLines(white, new[] { new PointF(k(10), k(17)), new PointF(k(14), k(21)), new PointF(k(22), k(11)) });
                }
                else if (kind == "contour")
                {
                    g.DrawEllipse(white, k(3), k(6), k(26), k(20)); g.DrawEllipse(white, k(8), k(10), k(16), k(12)); g.DrawEllipse(white, k(13), k(14), k(6), k(4));
                }
                else if (kind == "section")
                {
                    g.DrawLine(white, k(3), k(27), k(29), k(27));
                    g.DrawLines(white, new[] { new PointF(k(3), k(20)), new PointF(k(11), k(20)), new PointF(k(13), k(15)), new PointF(k(19), k(15)), new PointF(k(21), k(20)), new PointF(k(29), k(20)) });
                    g.DrawLine(white, k(16), k(5), k(16), k(15));
                }
                else if (kind == "parking")
                {
                    g.DrawLine(white, k(3), k(26), k(29), k(26));
                    for (int i = 0; i < 4; i++) g.DrawLine(white, k(3 + i * 7), k(26), k(3 + i * 7), k(8));
                    g.DrawLine(white, k(3), k(8), k(24), k(8)); g.DrawLine(white, k(24), k(8), k(24), k(26));
                }
                else if (kind == "parkauto")
                {
                    g.DrawRectangle(white, k(3), k(4), k(26), k(24));
                    for (int i = 0; i < 4; i++) { g.DrawLine(white, k(6 + i * 6), k(4), k(6 + i * 6), k(12)); g.DrawLine(white, k(6 + i * 6), k(20), k(6 + i * 6), k(28)); }
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(5), k(16), k(27), k(16));
                }
                else if (kind == "profile")
                {
                    g.DrawLine(white, k(5), k(4), k(5), k(27)); g.DrawLine(white, k(5), k(27), k(28), k(27));
                    g.DrawLines(white, new[] { new PointF(k(5), k(20)), new PointF(k(11), k(13)), new PointF(k(17), k(18)), new PointF(k(23), k(8)), new PointF(k(28), k(12)) });
                }
                else if (kind == "shift")
                {
                    g.DrawLine(white, k(16), k(4), k(16), k(28)); g.DrawLine(white, k(4), k(16), k(28), k(16));
                    g.DrawLines(white, new[] { new PointF(k(12), k(8)), new PointF(k(16), k(4)), new PointF(k(20), k(8)) });
                    g.DrawLines(white, new[] { new PointF(k(24), k(12)), new PointF(k(28), k(16)), new PointF(k(24), k(20)) });
                }
                else if (kind == "area")
                {
                    var poly = new[] { new PointF(k(5), k(22)), new PointF(k(9), k(7)), new PointF(k(25), k(5)), new PointF(k(27), k(24)) };
                    using (var br = new SolidBrush(Color.FromArgb(70, 235, 238, 242))) g.FillPolygon(br, poly); g.DrawPolygon(white, poly);
                }
                else if (kind == "update")
                {
                    g.DrawArc(white, k(5), k(5), k(22), k(22), 30, 270); g.DrawLines(white, new[] { new PointF(k(22), k(3)), new PointF(k(26), k(10)), new PointF(k(18), k(11)) });
                    g.DrawLine(white, k(16), k(11), k(16), k(20)); g.DrawLines(white, new[] { new PointF(k(12), k(17)), new PointF(k(16), k(21)), new PointF(k(20), k(17)) });
                }
                else if (kind == "offset")
                {
                    g.DrawArc(white, k(3), k(8), k(22), k(22), 180, 90); using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawArc(dp, k(-3), k(2), k(34), k(34), 180, 90);
                    g.DrawLine(white, k(14), k(8), k(28), k(8)); using (var dp2 = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp2, k(14), k(2), k(28), k(2));
                }
                else if (kind == "join")
                {
                    g.DrawLines(white, new[] { new PointF(k(4), k(22)), new PointF(k(13), k(22)) }); g.DrawLines(white, new[] { new PointF(k(19), k(22)), new PointF(k(28), k(22)), new PointF(k(28), k(8)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(13), k(22), k(19), k(22));
                }
                else if (kind == "trim")
                {
                    g.DrawRectangle(white, k(8), k(8), k(16), k(16));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(3), k(16), k(29), k(16));
                }
                else if (kind == "cutfill")
                {
                    g.DrawLines(white, new[] { new PointF(k(3), k(14)), new PointF(k(11), k(8)), new PointF(k(21), k(20)), new PointF(k(29), k(14)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(3), k(16), k(29), k(16));
                }
                else if (kind == "cutfill")
                {
                    g.DrawLines(white, new[] { new PointF(k(3), k(14)), new PointF(k(11), k(8)), new PointF(k(21), k(20)), new PointF(k(29), k(14)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(3), k(16), k(29), k(16));
                }
                else if (kind == "chain")
                {
                    g.DrawLines(white, new[] { new PointF(k(3), k(24)), new PointF(k(10), k(10)), new PointF(k(19), k(20)), new PointF(k(29), k(7)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) { g.DrawEllipse(dp, k(1), k(22), k(4), k(4)); g.DrawEllipse(dp, k(27), k(5), k(4), k(4)); }
                }
                else if (kind == "areapts")
                {
                    g.DrawPolygon(white, new[] { new PointF(k(5), k(24)), new PointF(k(8), k(8)), new PointF(k(25), k(6)), new PointF(k(28), k(22)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(10), k(16), k(22), k(16));
                }
                else if (kind == "angle")
                {
                    g.DrawLine(white, k(4), k(26), k(28), k(26)); g.DrawLine(white, k(4), k(26), k(22), k(6));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawArc(dp, k(-2), k(20), k(12), k(12), -60, 60);
                }
                else if (kind == "pickxy")
                {
                    g.DrawLine(white, k(16), k(4), k(16), k(28)); g.DrawLine(white, k(4), k(16), k(28), k(16));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawEllipse(dp, k(10), k(10), k(12), k(12));
                }
                else if (kind == "cs")
                {
                    g.DrawEllipse(white, k(4), k(4), k(24), k(24)); g.DrawArc(white, k(10), k(4), k(12), k(24), 0, 360); g.DrawLine(white, k(4), k(16), k(28), k(16));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(16), k(4), k(16), k(28));
                }
                else if (kind == "convpts")
                {
                    g.DrawEllipse(white, k(4), k(10), k(8), k(8)); g.DrawEllipse(white, k(20), k(10), k(8), k(8));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) { g.DrawLine(dp, k(13), k(12), k(19), k(12)); g.DrawLine(dp, k(19), k(16), k(13), k(16)); }
                }
                else if (kind == "plot")
                {
                    g.DrawRectangle(white, k(8), k(4), k(16), k(10)); g.DrawRectangle(white, k(4), k(14), k(24), k(10)); g.DrawRectangle(white, k(9), k(20), k(14), k(9));
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(11), k(24), k(21), k(24));
                }
                else if (kind == "sinks")
                {
                    g.DrawLines(white, new[] { new PointF(k(3), k(12)), new PointF(k(10), k(12)), new PointF(k(16), k(24)), new PointF(k(22), k(12)), new PointF(k(29), k(12)) });
                    using (var dp = new Pen(Color.FromArgb(0, 150, 255), 2f * s)) g.DrawLine(dp, k(11), k(18), k(21), k(18));
                }
                else if (kind == "sliders")
                {
                    g.DrawLine(white, k(5), k(9), k(27), k(9)); g.DrawLine(white, k(5), k(16), k(27), k(16)); g.DrawLine(white, k(5), k(23), k(27), k(23));
                    g.FillEllipse(Brushes.White, k(9), k(6), k(6), k(6)); g.FillEllipse(Brushes.White, k(18), k(13), k(6), k(6)); g.FillEllipse(Brushes.White, k(11), k(20), k(6), k(6));
                }
                else if (kind == "about")
                {
                    g.DrawEllipse(white, k(4), k(4), k(24), k(24)); g.DrawLine(white, k(16), k(14), k(16), k(23)); g.FillEllipse(Brushes.White, k(14.5f), k(8.5f), k(3), k(3));
                }
                else if (kind == "lengths")
                {
                    g.DrawLine(white, k(4), k(26), k(28), k(26)); for (int i = 0; i <= 6; i++) g.DrawLine(white, k(4 + i * 4), k(26), k(4 + i * 4), k(i % 2 == 0 ? 18 : 22));
                    g.DrawLines(white, new[] { new PointF(k(5), k(14)), new PointF(k(12), k(6)), new PointF(k(19), k(12)), new PointF(k(27), k(5)) });
                }
                else if (kind == "label")
                {
                    g.DrawLine(white, k(4), k(22), k(28), k(10)); g.DrawRectangle(white, k(12), k(3), k(16), k(8)); g.DrawLine(white, k(14), k(7), k(26), k(7));
                }
                else if (kind == "leader")
                {
                    g.DrawLine(white, k(4), k(26), k(16), k(14)); g.FillEllipse(Brushes.White, k(2), k(24), k(5), k(5)); g.DrawLine(white, k(16), k(14), k(26), k(14)); g.DrawLine(white, k(18), k(8), k(28), k(8)); g.DrawLine(white, k(18), k(4), k(24), k(4));
                }
                else if (kind == "verts")
                {
                    var q = new[] { new PointF(k(5), k(24)), new PointF(k(10), k(8)), new PointF(k(22), k(14)), new PointF(k(27), k(5)) };
                    g.DrawLines(white, q); foreach (var pt in q) g.DrawRectangle(white, pt.X - k(2.5f), pt.Y - k(2.5f), k(5), k(5));
                }
                else if (kind == "coord")
                {
                    g.DrawLine(white, k(6), k(6), k(6), k(26)); g.DrawLine(white, k(6), k(26), k(26), k(26)); g.DrawEllipse(white, k(14), k(12), k(8), k(8)); g.DrawLine(white, k(18), k(16), k(18), k(26)); g.DrawLine(white, k(6), k(16), k(18), k(16));
                }
                else if (kind == "merge")
                {
                    g.DrawRectangle(white, k(4), k(8), k(10), k(16)); g.DrawRectangle(white, k(18), k(8), k(10), k(16)); g.DrawLine(white, k(14), k(16), k(18), k(16));
                }
                else if (kind == "split")
                {
                    g.DrawRectangle(white, k(4), k(6), k(24), k(20)); g.DrawLine(white, k(16), k(3), k(16), k(29));
                    for (int i = 0; i < 4; i++) { g.DrawLine(white, k(6), k(10 + i * 5), k(10), k(6 + i * 5)); g.DrawLine(white, k(20), k(10 + i * 5), k(24), k(6 + i * 5)); }
                }
                else if (kind == "renum")
                {
                    g.DrawEllipse(white, k(3), k(8), k(10), k(10)); g.DrawEllipse(white, k(19), k(8), k(10), k(10)); g.DrawArc(white, k(8), k(14), k(16), k(12), 20, 140); g.DrawLines(white, new[] { new PointF(k(21), k(22)), new PointF(k(24), k(26)), new PointF(k(25), k(21)) });
                }
                else if (kind == "dist")
                {
                    g.DrawLine(white, k(4), k(24), k(28), k(8)); g.DrawLine(white, k(4), k(19), k(4), k(28)); g.DrawLine(white, k(28), k(3), k(28), k(13));
                }
                else
                {
                    g.DrawEllipse(white, 10 * s, 10 * s, 12 * s, 12 * s);
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(white, (float)(16 * s + Math.Cos(a) * 8 * s), (float)(16 * s + Math.Sin(a) * 8 * s), (float)(16 * s + Math.Cos(a) * 12 * s), (float)(16 * s + Math.Sin(a) * 12 * s)); }
                }
                return (Bitmap)bmp.Clone();
            }
        }
    }
}
