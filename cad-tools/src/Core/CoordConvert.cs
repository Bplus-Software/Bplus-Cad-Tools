using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BPlus.LiveMap.Core
{
    /// <summary>Converts coordinates from one system to another through WGS 84 (source -> WGS 84 -> target).</summary>
    public static class CoordConvert
    {
        public static void Point(CoordSys from, CoordSys to, double x, double y, out double x2, out double y2)
        {
            if (!Finite(x) || !Finite(y) || (from.IsGeographic && !Geographic(x, y))) throw new FormatException("Invalid source coordinate.");
            from.ToLonLat(x, y, out double lon, out double lat);
            // Inverse projections can produce longitude outside the conventional range.
            if (!Finite(lon) || !Finite(lat) || Math.Abs(lat) > 90) throw new FormatException("Source coordinate falls outside the projection.");
            if (Math.Abs(lon) > 180) { lon = (lon + 180) % 360; if (lon < 0) lon += 360; lon -= 180; }
            to.FromLonLat(lon, lat, out x2, out y2);
            if (!Finite(x2) || !Finite(y2)) throw new FormatException("The target projection did not produce a finite coordinate.");
        }

        /// <summary>True for systems whose datum shift to WGS 84 is only about 18 m accurate (Ain el Abd, Aramco Lambert).</summary>
        public static bool IsApprox(CoordSys c) { return c != null && (c.Epsg >= 20435 && c.Epsg <= 20440 || c.Epsg == 2318); }

        public static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        public static bool Geographic(double lon, double lat) => Finite(lon) && Finite(lat) && Math.Abs(lon) <= 180 && Math.Abs(lat) <= 90;

        // Retain each non-coordinate token exactly and ignore separators inside quoted fields.
        static char Delim(string line)
        {
            var counts = new int[3]; bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i]; if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { i++; continue; } quoted = !quoted; }
                if (!quoted) { if (c == '\t') counts[0]++; else if (c == ';') counts[1]++; else if (c == ',') counts[2]++; }
            }
            if (quoted) throw new FormatException("Unclosed quote. Multiline fields are not supported.");
            return counts[0] > 0 ? '\t' : counts[1] > 0 ? ';' : counts[2] > 0 ? ',' : ' ';
        }
        static string[] Split(string line, char d)
        {
            if (d == ' ') return line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var fields = new List<string>(); int begin = 0; bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { i++; continue; } quoted = !quoted; }
                if (!quoted && c == d) { fields.Add(line.Substring(begin, i - begin)); begin = i + 1; }
            }
            if (quoted) throw new FormatException("Unclosed quote. Multiline fields are not supported.");
            fields.Add(line.Substring(begin)); return fields.ToArray();
        }
        static string Unquote(string s) { s = s.Trim(); return s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"' ? s.Substring(1, s.Length - 2).Replace("\"\"", "\"") : s; }
        static bool Num(string s, char d, out double v) => PointText.TryNum(Unquote(s), d, out v);
        static bool Header(string e, string n)
        {
            string E = Unquote(e).ToLowerInvariant(), N = Unquote(n).ToLowerInvariant();
            return new[] { "e", "east", "easting", "lon", "long", "longitude", "x" }.Contains(E)
                && new[] { "n", "north", "northing", "lat", "latitude", "y" }.Contains(N);
        }

        /// <summary>Guess the East and North columns (1-based) from the first data line: two neighbouring numbers with decimals, else columns 2 and 3 (number, E, N) or 1 and 2.</summary>
        public static void GuessColumns(string text, out int e, out int n)
        {
            e = 1; n = 2;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r'); if (line.Trim().Length == 0) continue; char d = Delim(line); var f = Split(line, d); double v;
                for (int i = 0; i + 1 < f.Length; i++) if (Header(f[i], f[i + 1])) { e = i + 1; n = i + 2; return; }
                for (int i = 0; i + 1 < f.Length; i++) if (Num(f[i], d, out v) && f[i].Contains(".") && Num(f[i + 1], d, out v) && f[i + 1].Contains(".")) { e = i + 1; n = i + 2; return; }
                int nums = f.Count(s => Num(s, d, out v));
                if (nums >= 3) { e = 2; n = 3; return; }
                if (nums >= 2) { e = 1; n = 2; return; }
            }
        }

        /// <summary>Converts the E and N columns of every line that has numbers there; other lines (headers, blanks) are copied unchanged. Output precision: 3 decimals, 8 for lat/long.</summary>
        public static string ConvertText(string text, CoordSys from, CoordSys to, int eCol, int nCol, out int converted, out int skipped)
        {
            if (eCol <= 0 || nCol <= 0 || eCol == nCol) throw new ArgumentException("Choose two distinct coordinate columns.");
            converted = 0; skipped = 0; var sb = new StringBuilder(); string fmt = to.IsGeographic ? "F8" : "F3";
            var lines = text.Replace("\r\n", "\n").Split('\n'); int last = lines.Length - (lines[lines.Length - 1].Length == 0 ? 1 : 0);
            char? delimiter = null;
            for (int li = 0; li < last; li++)
            {
                var line = lines[li]; string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("//")) { if (trimmed.Length != 0) skipped++; sb.Append(line).Append("\r\n"); continue; }
                try
                {
                    char d = delimiter ?? Delim(line); delimiter = d;
                    var f = Split(line, d);
                    if (f.Length < Math.Max(eCol, nCol)) throw new FormatException("Missing coordinate columns.");
                    if (converted == 0 && Header(f[eCol - 1], f[nCol - 1])) { skipped++; sb.Append(line).Append("\r\n"); continue; }
                    if (!Num(f[eCol - 1], d, out double x) || !Num(f[nCol - 1], d, out double y)) throw new FormatException("A coordinate is not a finite number.");
                    Point(from, to, x, y, out double x2, out double y2);
                    // Always emit dot decimals; unrelated fields retain their original quoting.
                    f[eCol - 1] = x2.ToString(fmt, CultureInfo.InvariantCulture); f[nCol - 1] = y2.ToString(fmt, CultureInfo.InvariantCulture); converted++;
                    sb.Append(string.Join(d.ToString(), f)).Append("\r\n");
                }
                catch (FormatException e) { throw new FormatException("Line " + (li + 1) + ": " + e.Message + " No output was written.", e); }
            }
            return sb.ToString();
        }
    }
}
