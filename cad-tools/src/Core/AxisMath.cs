using System;
using System.Collections.Generic;
using System.Globalization;

namespace BPlus.LiveMap.Core
{
    /// <summary>Labels and positions for grid axes (BPAXIS).</summary>
    public static class AxisMath
    {
        public const int MaxAxes = 200;

        public static string Letters(int n)
        {
            if (n < 0) n = 0; string s = "";
            do { s = (char)('A' + n % 26) + s; n = n / 26 - 1; } while (n >= 0);
            return s;
        }
        public static int LetterIndex(string t)
        {
            int n = 0; bool any = false;
            foreach (char ch in (t ?? "").Trim().ToUpperInvariant()) { if (ch < 'A' || ch > 'Z') return -1; n = n * 26 + (ch - 'A' + 1); any = true; }
            return any ? n - 1 : 0;
        }
        /// <summary>kind 0 = number (start is the first number), 1 = letter (start is the first letter), 2 = prefix + number from 1.</summary>
        public static string Label(int i, int kind, string start)
        {
            if (kind == 0) { int s; if (!int.TryParse((start ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out s)) s = 1; return (s + i).ToString(CultureInfo.InvariantCulture); }
            if (kind == 1) { int s = LetterIndex(start); if (s < 0) s = 0; return Letters(s + i); }
            return (start ?? "") + (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"6, 6, 4.5" or "4@6" or "3*5, 2": values separated by comma, semicolon or space; n@d repeats d n times.</summary>
        public static bool ParseList(string text, out double[] values)
        {
            var l = new List<double>(); values = new double[0];
            foreach (var tok in (text ?? "").Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int at = tok.IndexOfAny(new[] { '@', '*', 'x', 'X' }); int rep = 1; string num = tok;
                if (at > 0) { if (!int.TryParse(tok.Substring(0, at), NumberStyles.Integer, CultureInfo.InvariantCulture, out rep) || rep < 1 || rep > MaxAxes) return false; num = tok.Substring(at + 1); }
                double v; if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || !(v > 0) || double.IsInfinity(v)) return false;
                for (int k = 0; k < rep; k++) l.Add(v);
                if (l.Count > MaxAxes) return false;
            }
            if (l.Count == 0) return false; values = l.ToArray(); return true;
        }

        /// <summary>Positions of 'count' axes starting at 0. The bay widths come from spacings in order; the last one repeats.</summary>
        public static double[] Positions(int count, double[] spacings)
        {
            var p = new double[Math.Max(count, 0)];
            for (int i = 1; i < p.Length; i++) p[i] = p[i - 1] + spacings[Math.Min(i - 1, spacings.Length - 1)];
            return p;
        }

        /// <summary>Corner points of a regular polygon (n = 4 gives a square standing on its side, n = 6 a hexagon with a point on the left and right).</summary>
        public static double[][] Polygon(double cx, double cy, double r, int n)
        {
            var v = new double[n][]; double start = n == 4 ? Math.PI / 4 : 0;
            for (int i = 0; i < n; i++) { double a = start + 2 * Math.PI * i / n; v[i] = new[] { cx + r * Math.Cos(a), cy + r * Math.Sin(a) }; }
            return v;
        }
    }
}
