using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BPlus.LiveMap.Setup
{
    /// <summary>Clicks every button and link in a built window on the test machine, so a control that was never wired up, or one that
    /// answers nothing, is found before the user finds it. Any message box that opens is read and closed again.</summary>
    static class Audit
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")]
        static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
        delegate bool EnumProc(IntPtr h, IntPtr p);

        static readonly object ClickKey = typeof(Control).GetField("EventClick", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        static readonly FieldInfo EventsField = typeof(Component).GetField("events", BindingFlags.Instance | BindingFlags.NonPublic);

        public static bool HasClickHandler(Control c)
        {
            try
            {
                var list = EventsField.GetValue(c) as EventHandlerList;
                return list != null && list[ClickKey] != null;
            }
            catch { return false; }
        }

        static void Click(Control c)
        {
            var m = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            if (m != null) m.Invoke(c, new object[] { EventArgs.Empty });
        }

        static string TextOf(IntPtr h)
        {
            var all = new StringBuilder();
            EnumChildWindows(h, (child, p) =>
            {
                var cls = new StringBuilder(64); GetClassName(child, cls, 64);
                if (cls.ToString() == "Static" || cls.ToString() == "Button")
                {
                    var t = new StringBuilder(512); GetWindowText(child, t, 512);
                    if (t.Length > 0) all.Append(t).Append(" | ");
                }
                return true;
            }, IntPtr.Zero);
            return all.ToString();
        }

        static readonly List<string> Boxes = new List<string>();
        static Timer _timer;

        static IntPtr _owner = IntPtr.Zero;

        /// <summary>Closes any window that opens on top of the one under test: a message box is read first, and a dialog that a
        /// button opened is closed so the press returns instead of hanging the test.</summary>
        public static void StartDismisser(Form owner)
        {
            _owner = owner.Handle;
            if (_timer != null) return;
            _timer = new Timer { Interval = 120 };
            _timer.Tick += (s, e) =>
            {
                try {
                var h = FindWindow("#32770", null);
                if (h != IntPtr.Zero && h != _owner)
                {
                    Boxes.Add(TextOf(h));
                    PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                var t = new StringBuilder(256);
                var h2 = FindWindow(null, "B+ CAD Tools - settings");
                if (h2 != IntPtr.Zero && h2 != _owner && GetWindowText(h2, t, 256) > 0)
                {
                    Boxes.Add("dialog opened: " + t);
                    PostMessage(h2, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
                } catch { }
            };
            _timer.Start();
        }

        static void Pump(int ms)
        {
            var until = Environment.TickCount + ms;
            while (Environment.TickCount < until) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
        }

        /// <summary>Lists every clickable control and whether it has a handler, then clicks the named ones and reports what each
        /// answered, plus the text of every message box it opened.</summary>
        public static void Run(Form f, params string[] clickThese)
        {
            StartDismisser(f);
            Console.WriteLine("AUDIT --- controls ---");
            foreach (var c in All(f))
            {
                string kind = c is Button ? "Button" : c is CheckBox ? "CheckBox" : c is LinkLabel ? "LinkLabel" : c is Label && HasClickHandler(c) ? "Link(Label)" : null;
                if (kind == null) continue;
                Console.WriteLine("AUDIT " + (HasClickHandler(c) ? "wired  " : "NOTWIRED") + " " + kind + " : " + c.Text);
            }
            try { foreach (var want in clickThese)
            {
                Control target = null;
                foreach (var c in All(f)) if (string.Equals((c.Text ?? "").Trim(), want, StringComparison.OrdinalIgnoreCase)) { target = c; break; }
                if (target == null) { Console.WriteLine("AUDIT click '" + want + "' -> not found"); continue; }
                Boxes.Clear();
                Console.WriteLine("AUDIT click '" + want + "' ...");
                try { Click(target); } catch (Exception ex) { Console.WriteLine("AUDIT click threw: " + ex.GetType().Name + " " + ex.Message); }
                Pump(2500);
                Console.WriteLine("AUDIT click '" + want + "' -> boxes: " + (Boxes.Count == 0 ? "(none)" : string.Join(" || ", Boxes.ToArray())));
                foreach (var c in All(f))
                {
                    string t = (c.Text ?? "").Trim();
                    if (t.Length == 0 || c is Button || c is CheckBox) continue;
                    if (t.IndexOf("version", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("Saved", StringComparison.OrdinalIgnoreCase) < 0
                        && t.IndexOf("Could", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("Checking", StringComparison.OrdinalIgnoreCase) < 0
                        && t.IndexOf("tool(s)", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Console.WriteLine("AUDIT   says: " + t.Replace("\n", " "));
                }
            } }
            finally { if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; } }
        }

        static IEnumerable<Control> All(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (var g in All(c)) yield return g; }
        }
    }
}
