using System;
using System.Collections.Generic;
using System.Globalization;

namespace BPlus.LiveMap.Core
{
    /// <summary>Result of orienting a local plan to real coordinates. Scale is always 1: only rotation and shift are computed.</summary>
    public sealed class OrientResult
    {
        public double RotationRad, ShiftE, ShiftN;
        /// <summary>Residual (m) of each control point after the fit, same order as the input. Empty with one point.</summary>
        public double[] Residual = new double[0];
        /// <summary>Scale the control points would imply if scale were free (1 = none). NaN when it cannot be told (fewer than 2 points or no spread). Diagnostic only, never applied.</summary>
        public double ImpliedScale = double.NaN;
        public double RotationDeg { get { return RotationRad * 180 / Math.PI; } }
        public void Apply(double x, double y, out double e, out double n)
        {
            double c = Math.Cos(RotationRad), s = Math.Sin(RotationRad);
            e = c * x - s * y + ShiftE; n = s * x + c * y + ShiftN;
        }
    }

    public static class Orient
    {
        /// <summary>One control point: its local (plan) coordinates and the real coordinates it must get.</summary>
        public static OrientResult Fit(IList<double[]> local, IList<double[]> real)
        {
            int k = local.Count; if (k < 2 || real.Count != k) throw new ArgumentException("At least two control points are needed.");
            double lx = 0, ly = 0, rx = 0, ry = 0;
            for (int i = 0; i < k; i++) { lx += local[i][0]; ly += local[i][1]; rx += real[i][0]; ry += real[i][1]; }
            lx /= k; ly /= k; rx /= k; ry /= k;
            double dot = 0, cross = 0, sl = 0, sr = 0;
            for (int i = 0; i < k; i++)
            {
                double ax = local[i][0] - lx, ay = local[i][1] - ly, bx = real[i][0] - rx, by = real[i][1] - ry;
                dot += ax * bx + ay * by; cross += ax * by - ay * bx; sl += ax * ax + ay * ay; sr += bx * bx + by * by;
            }
            if (sl < 1e-12) throw new ArgumentException("The control points are at the same place on the plan.");
            var r = new OrientResult();
            r.RotationRad = Math.Atan2(cross, dot);
            double c = Math.Cos(r.RotationRad), s = Math.Sin(r.RotationRad);
            r.ShiftE = rx - (c * lx - s * ly); r.ShiftN = ry - (s * lx + c * ly);
            r.Residual = new double[k];
            for (int i = 0; i < k; i++)
            {
                double e, n; r.Apply(local[i][0], local[i][1], out e, out n);
                r.Residual[i] = Math.Sqrt((e - real[i][0]) * (e - real[i][0]) + (n - real[i][1]) * (n - real[i][1]));
            }
            r.ImpliedScale = Math.Sqrt(dot * dot + cross * cross) / sl;
            return r;
        }

        /// <summary>One control point: shift only, with a rotation (radians, counter-clockwise) about the world origin that the caller picked (0 = keep).</summary>
        public static OrientResult FitOne(double[] local, double[] real, double rotationRad)
        {
            var r = new OrientResult { RotationRad = rotationRad };
            double c = Math.Cos(rotationRad), s = Math.Sin(rotationRad);
            r.ShiftE = real[0] - (c * local[0] - s * local[1]); r.ShiftN = real[1] - (s * local[0] + c * local[1]);
            r.Residual = new double[] { 0 };
            return r;
        }

        /// <summary>Offsets for a move of a horizontal distance along an azimuth (degrees from north, clockwise).</summary>
        public static void Polar(double distance, double azimuthDeg, out double dE, out double dN)
        {
            double a = azimuthDeg * Math.PI / 180; dE = distance * Math.Sin(a); dN = distance * Math.Cos(a);
            if (Math.Abs(dE) < 1e-12) dE = 0; if (Math.Abs(dN) < 1e-12) dN = 0;
        }

        /// <summary>Reads a non-negative angle: decimal degrees (45.5) or degrees-minutes-seconds separated by - or spaces (45-30-00, 45 30 15.5). Minutes and seconds must be whole numbers below 60 (seconds may have decimals). Returns false on anything else.</summary>
        public static bool ParseAngle(string s, out double deg)
        {
            deg = 0; if (s == null) return false;
            if (s.TrimStart().StartsWith("-") || s.TrimStart().StartsWith("+")) return false;
            s = s.Trim().Replace('\u00B0', '-').Replace('\u2019', '-').Replace('\u2032', '-').Replace('\'', '-').Replace('\u2033', ' ').Replace('"', ' ').Trim();
            var parts = s.Split(new[] { '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Length > 3) return false;
            var v = new double[3];
            for (int i = 0; i < parts.Length; i++) { if (!TryNum(parts[i], out v[i]) || v[i] < 0) return false; }
            if (parts.Length >= 2 && (v[1] >= 60 || v[0] != Math.Floor(v[0]))) return false;
            if (parts.Length == 3 && (v[2] >= 60 || v[1] != Math.Floor(v[1]))) return false;
            deg = v[0] + v[1] / 60 + v[2] / 3600; return true;
        }

        /// <summary>Quadrant bearing such as N45-30-00E or S 10 W to an azimuth in degrees. Returns false when it is not one.</summary>
        public static bool ParseBearing(string s, out double azimuth)
        {
            azimuth = 0; if (s == null) return false; s = s.Trim().ToUpperInvariant(); if (s.Length < 3) return false;
            char ns = s[0], ew = s[s.Length - 1]; if ((ns != 'N' && ns != 'S') || (ew != 'E' && ew != 'W')) return false;
            double a; if (!ParseAngle(s.Substring(1, s.Length - 2), out a) || a > 90) return false;
            if (ns == 'N') azimuth = ew == 'E' ? a : 360 - a; else azimuth = ew == 'E' ? 180 - a : 180 + a;
            if (azimuth >= 360) azimuth -= 360; return true;
        }

        static bool TryNum(string s, out double v)
        {
            v = 0; if (s == null) return false;
            return double.TryParse(s.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
