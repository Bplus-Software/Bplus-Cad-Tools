using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace BPlus.LiveMap.Setup
{
    /// <summary>Times the tool list in the window on a real Windows machine: how long the window takes to appear, and what a tick,
    /// a selection and a scroll cost. Run before and after a change so the claim "it is faster" has numbers behind it.</summary>
    static class Measure
    {
        public static void Run(string target)
        {
            try
            {
                var total = Stopwatch.StartNew();
                var f = Manager.Build(target, 1.0f);
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(0, 0);
                f.Show();
                Application.DoEvents();
                total.Stop();

                var list = Find(f) as CheckedListBox;
                if (list == null) { Console.WriteLine("MEASURE no list found"); f.Close(); return; }
                int n = list.Items.Count;

                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++)
                {
                    int k = i % n;
                    list.SetItemChecked(k, !list.GetItemChecked(k));
                    Application.DoEvents();
                }
                sw.Stop();
                double tick = sw.Elapsed.TotalMilliseconds;

                sw = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) { list.SelectedIndex = i % n; Application.DoEvents(); }
                sw.Stop();
                double select = sw.Elapsed.TotalMilliseconds;

                sw = Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) { list.TopIndex = Math.Min(n - 1, i * 2); Application.DoEvents(); }
                sw.Stop();
                double scroll = sw.Elapsed.TotalMilliseconds;

                Console.WriteLine("MEASURE items=" + n + " window=" + total.Elapsed.TotalMilliseconds.ToString("0") + "ms"
                    + " ticks20=" + tick.ToString("0") + "ms" + " selects20=" + select.ToString("0") + "ms" + " scrolls20=" + scroll.ToString("0") + "ms");
                f.Close();
            }
            catch (Exception e) { Console.WriteLine("MEASURE failed: " + e); }
        }

        static Control Find(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is CheckedListBox) return c;
                var g = Find(c); if (g != null) return g;
            }
            return null;
        }
    }
}
