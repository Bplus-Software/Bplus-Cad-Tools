using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    static class Theme
    {
        public static readonly Color Bar = Color.FromArgb(34, 41, 51), Panel = Color.FromArgb(61, 70, 84), Field = Color.FromArgb(33, 40, 48), Text = Color.FromArgb(235, 238, 242), Dim = Color.FromArgb(160, 170, 185), Accent = Color.FromArgb(0, 120, 215);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string idlist);
        /// <summary>Dark scroll bars (Windows 10 1903 and later, Windows 11). On older Windows it silently stays the default bar.</summary>
        public static void DarkScroll(Control c)
        {
            Action go = () => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
            if (c.IsHandleCreated) go(); else c.HandleCreated += (s, e) => go();
        }
        /// <summary>Reads a typed number. Accepts a dot or a comma (or Arabic) as the decimal mark and Arabic-Indic digits. A comma is never a thousands mark ("0,5" is 0.5, not 5).</summary>
        public static bool TryNum(string s, out double v)
        {
            v = 0; if (s == null) return false; var sb = new System.Text.StringBuilder();
            foreach (char ch in s.Trim()) { if (ch >= '\u0660' && ch <= '\u0669') sb.Append((char)('0' + (ch - '\u0660'))); else if (ch >= '\u06F0' && ch <= '\u06F9') sb.Append((char)('0' + (ch - '\u06F0'))); else if (ch == ',' || ch == '\u066B' || ch == '\u060C') sb.Append('.'); else if (ch == ' ' || ch == '\u00A0') continue; else sb.Append(ch); }
            return double.TryParse(sb.ToString(), System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }
        /// <summary>Windows draws scrollbars and list backgrounds in its own white unless each control is told to use the dark theme;
        /// every dialog is walked so a dark dialog has no white strip in it.</summary>
        public static void DarkScrollbars(Control root)
        {
            try { if (root.IsHandleCreated) SetWindowTheme(root.Handle, "DarkMode_Explorer", null); } catch { }
            foreach (Control c in root.Controls) DarkScrollbars(c);
        }
        public static void DarkTitle(Form f)
        {
            f.HandleCreated += (s, e) => { try { int on = 1; if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); } catch { } };
        }
        public static void DarkList(ListView lv)
        {
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Panel)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height), Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            lv.DrawItem += (s, e) => { if ((lv.View != View.Details)) e.DrawDefault = true; };
            lv.DrawSubItem += (s, e) =>
            {
                bool sel = e.Item.Selected; var back = sel ? Accent : Field;
                using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height), Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
        }
        static Icon _appIcon; static bool _iconTried;
        /// <summary>The B+ icon embedded in this DLL, so every dialog and the installed tool show the same mark.</summary>
        public static Icon AppIcon()
        {
            if (_iconTried) return _appIcon; _iconTried = true;
            try { using (var s = typeof(Theme).Assembly.GetManifestResourceStream("BPlus.CadTools.AppIcon.ico")) if (s != null) _appIcon = new Icon(s); }
            catch (Exception e) { Log.Write("App icon: " + e.Message); }
            return _appIcon;
        }
        public static Form Base(string title, int w, int h)
        {
            var f = new Form { Text = title, BackColor = Bar, ForeColor = Text, Font = new Font("Segoe UI", 9f), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(w, h), ShowInTaskbar = false };
            var icon = AppIcon(); if (icon != null) f.Icon = icon;
            DarkTitle(f);
            f.Load += (s0, e0) => { Ar.Form(f); FitLabels(f); DarkScrollbars(f); };
            f.Shown += (s0, e0) => FitLabels(f);
            return f;
        }
        /// <summary>Sizes a dialog from its design numbers (taken before scaling) times the real screen scale, twice (Load and Shown), capped to the working area. Content never depends on measuring scaled controls.</summary>
        /// <summary>Multiplies the position and size of every child control by s, once. Docked controls keep their dock.</summary>
        public static void Scale(Control parent, float s)
        {
            if (Math.Abs(s - 1f) < 0.01f) return;
            foreach (Control c in parent.Controls)
            {
                if (c.Dock == DockStyle.None) c.SetBounds((int)Math.Round(c.Left * s), (int)Math.Round(c.Top * s), (int)Math.Round(c.Width * s), (int)Math.Round(c.Height * s));
                Scale(c, s);
            }
        }
        public static void Fit(Form f, Panel body, Panel bar, Rectangle wa, int designW, int designBottom)
        {
            Action go = () =>
            {
                float sc = 1f; try { using (var g = f.CreateGraphics()) sc = g.DpiY / 96f; } catch { }
                int cw = (int)Math.Ceiling(designW * sc), ch = (int)Math.Ceiling((designBottom + 16) * sc) + bar.Height;
                int extraW = f.Width - f.ClientSize.Width, extraH = f.Height - f.ClientSize.Height;
                int w = Math.Min(cw + extraW, wa.Width - 20), h = Math.Min(ch + extraH, wa.Height - 20);
                f.Size = new Size(w, h); f.Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2);
                if (body.AutoScroll) body.AutoScrollMinSize = new Size(0, (int)Math.Ceiling((designBottom + 8) * sc));
            };
            f.Load += (s, e) => go(); f.Shown += (s, e) => go();
        }
        /// <summary>Makes room for text that wraps. Every label was given one line of height, so on a large Windows text
        /// scale a sentence that wraps to three lines was clipped and its last line sat under the next row of buttons.
        /// Each label is grown to the height its own text needs, everything below it in the same container moves down by the
        /// same amount, and a dialog that no longer fits the screen is shrunk to it so its scrollable body scrolls instead.</summary>
        public static void FitLabels(Form f)
        {
            try
            {
                if (f == null) return;
                bool grew = FitIn(f);
                var wa = Screen.FromControl(f).WorkingArea;
                int maxH = wa.Height - 20, maxW = wa.Width - 20;
                bool tooBig = f.Height > maxH || f.Width > maxW;
                if (grew || tooBig)
                {
                    if (tooBig)
                    {
                        int contentBottom = 0;
                        bool docked = false;
                        foreach (Control c in f.Controls)
                        {
                            if (c.Dock != DockStyle.None) { docked = true; continue; }
                            contentBottom = Math.Max(contentBottom, c.Top + c.Height);
                        }
                        // A dialog that does not manage its own scrolling (the ones built with Theme.Fit do, and they are docked)
                        // would lose its bottom rows, and the buttons in them, on a small screen at a large text scale. The form
                        // scrolls instead: nothing is cut off and nothing has to be dragged off the edge to be reached.
                        if (!docked)
                        {
                            f.AutoScroll = true;
                            f.AutoScrollMinSize = new Size(0, contentBottom + 12);
                        }
                        f.Size = new Size(Math.Min(f.Width, maxW), Math.Min(f.Height, maxH));
                    }
                }
            }
            catch (Exception e) { Log.Write("Dialog layout: " + e.Message); }
        }

        static bool FitIn(Control parent)
        {
            bool grew = false;
            var labels = new List<Label>();
            foreach (Control c in parent.Controls) { var l = c as Label; if (l != null && !string.IsNullOrEmpty(l.Text)) labels.Add(l); }
            labels.Sort((a, b) => a.Top.CompareTo(b.Top));
            foreach (var l in labels)
            {
                if (l.Width <= 10) continue;
                var one = TextRenderer.MeasureText(l.Text, l.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                if (one.Width <= l.Width) continue;                 // it fits on one line as it is
                var many = TextRenderer.MeasureText(l.Text, l.Font, new Size(l.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int need = many.Height + 4;
                if (need <= l.Height) continue;
                int extra = need - l.Height, bottom = l.Top + l.Height;
                l.Height = need;
                foreach (Control c in parent.Controls)
                    if (c != l && c.Top >= bottom) c.Top += extra;
                grew = true;
            }
            foreach (Control c in parent.Controls) if (c.Controls.Count > 0 && FitIn(c)) grew = true;
            return grew;
        }

        public static Label Lbl(string t, int x, int y, int w = 360, bool dim = false) { return new Label { Text = t, Left = x, Top = y, Width = w, AutoSize = false, Height = 20, ForeColor = dim ? Dim : Text, BackColor = Color.Transparent }; }
        public static Button Btn(string t, int x, int y, int w, bool primary = false)
        {
            var b = new Button { Text = t, Left = x, Top = y, Width = w, Height = 28, FlatStyle = FlatStyle.Flat, ForeColor = Text, BackColor = primary ? Accent : Color.FromArgb(86, 98, 116), UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderSize = 0; return b;
        }
        public static void Style(Control c) { c.BackColor = Field; c.ForeColor = Text; }
    }

    /// <summary>The old Google-key and shared-server map settings are gone: one window handles the map, and it is Esri only.</summary>
    static class SettingsDialog
    {
        public static void Show() { MapSourceUi.Show(); }
    }
}
