using System;
using System.Collections.Generic;

namespace BPlus.LiveMap.Core
{
    public sealed class TraverseResult
    {
        /// <summary>Adjusted E,N of every input point, same order.</summary>
        public double[][] Adjusted;
        /// <summary>Correction (adjusted minus original) per point.</summary>
        public double[][] Correction;
        public double TotalLength, MisE, MisN, LinearMisclosure;
        /// <summary>The N of "1 : N". Infinity when the misclosure is zero.</summary>
        public double Precision;
    }

    public static class Adjust
    {
        /// <summary>Bowditch (compass rule) from coordinates. The last point is the computed position of the closing point: the first point for a closed loop (known = null),
        /// or a known end point (known = {E,N}) for an open traverse. The first point stays fixed. The misclosure is last minus the closing position; each point gets
        /// the share of it that matches the length run so far.</summary>
        public static TraverseResult Bowditch(IList<double[]> pts, double[] known)
        {
            int n = pts.Count; if (n < 3) throw new ArgumentException("At least three points are needed.");
            double[] target = known ?? pts[0];
            var cum = new double[n]; for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Geo2D.Distance(pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1]);
            var r = new TraverseResult { TotalLength = cum[n - 1], Adjusted = new double[n][], Correction = new double[n][] };
            if (r.TotalLength <= 0) throw new ArgumentException("The points are all at the same place.");
            r.MisE = pts[n - 1][0] - target[0]; r.MisN = pts[n - 1][1] - target[1];
            r.LinearMisclosure = Math.Sqrt(r.MisE * r.MisE + r.MisN * r.MisN);
            r.Precision = r.LinearMisclosure <= 1e-12 ? double.PositiveInfinity : r.TotalLength / r.LinearMisclosure;
            for (int i = 0; i < n; i++)
            {
                double f = cum[i] / r.TotalLength, ce = -r.MisE * f, cn = -r.MisN * f;
                r.Correction[i] = new[] { ce, cn }; r.Adjusted[i] = new[] { pts[i][0] + ce, pts[i][1] + cn };
            }
            return r;
        }
    }

    public sealed class SimilarityResult
    {
        public double Scale, RotationRad, ShiftE, ShiftN;
        public double[] ResidualE, ResidualN, Residual;
        public double MaxResidual; public int MaxIndex;
    }

    public static class Similarity
    {
        /// <summary>Best fit of field = Scale * Rot(drawing) + Shift (least squares, 2D). Scale = field / drawing.</summary>
        public static SimilarityResult Fit(IList<double[]> drawing, IList<double[]> field)
        {
            int k = drawing.Count; if (k < 2 || field.Count != k) throw new ArgumentException("At least two matching points are needed.");
            double lx = 0, ly = 0, rx = 0, ry = 0;
            for (int i = 0; i < k; i++) { lx += drawing[i][0]; ly += drawing[i][1]; rx += field[i][0]; ry += field[i][1]; }
            lx /= k; ly /= k; rx /= k; ry /= k;
            double dot = 0, cross = 0, sl = 0;
            for (int i = 0; i < k; i++)
            {
                double ax = drawing[i][0] - lx, ay = drawing[i][1] - ly, bx = field[i][0] - rx, by = field[i][1] - ry;
                dot += ax * bx + ay * by; cross += ax * by - ay * bx; sl += ax * ax + ay * ay;
            }
            if (sl < 1e-12) throw new ArgumentException("The drawing points are at the same place.");
            var r = new SimilarityResult { Scale = Math.Sqrt(dot * dot + cross * cross) / sl, RotationRad = Math.Atan2(cross, dot) };
            double c = Math.Cos(r.RotationRad), s = Math.Sin(r.RotationRad);
            r.ShiftE = rx - r.Scale * (c * lx - s * ly); r.ShiftN = ry - r.Scale * (s * lx + c * ly);
            r.ResidualE = new double[k]; r.ResidualN = new double[k]; r.Residual = new double[k];
            for (int i = 0; i < k; i++)
            {
                double e = r.Scale * (c * drawing[i][0] - s * drawing[i][1]) + r.ShiftE, nn = r.Scale * (s * drawing[i][0] + c * drawing[i][1]) + r.ShiftN;
                r.ResidualE[i] = field[i][0] - e; r.ResidualN[i] = field[i][1] - nn;
                r.Residual[i] = Math.Sqrt(r.ResidualE[i] * r.ResidualE[i] + r.ResidualN[i] * r.ResidualN[i]);
                if (r.Residual[i] > r.MaxResidual) { r.MaxResidual = r.Residual[i]; r.MaxIndex = i; }
            }
            return r;
        }
    }

    public static class GridGround
    {
        const double A = 6378137.0, F = 1 / 298.257223563;
        /// <summary>Distance on the WGS 84 ellipsoid (m) between two lon/lat points (degrees), by the local-radii method (error far below 1 ppm for survey-size lines).</summary>
        public static double EllipsoidDistance(double lon1, double lat1, double lon2, double lat2, out double meanRadius)
        {
            double e2 = F * (2 - F), phi = (lat1 + lat2) / 2 * Math.PI / 180, s = Math.Sin(phi), w = Math.Sqrt(1 - e2 * s * s);
            double M = A * (1 - e2) / (w * w * w), N = A / w;
            double dphi = (lat2 - lat1) * Math.PI / 180, dl = (lon2 - lon1) * Math.PI / 180;
            meanRadius = Math.Sqrt(M * N);
            double dy = M * dphi, dx = N * Math.Cos(phi) * dl;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Grid to ground factor of one line: ground distance / grid distance, where ground = ellipsoid distance raised from the ellipsoid to the height (m).
        /// The height is taken as the height above the ellipsoid; the geoid height is not applied.</summary>
        public static double Factor(double gridDistanceM, double lon1, double lat1, double lon2, double lat2, double heightM, out double groundM)
        {
            double R; double ell = EllipsoidDistance(lon1, lat1, lon2, lat2, out R);
            groundM = ell * (R + heightM) / R; return groundM / gridDistanceM;
        }
    }
}
