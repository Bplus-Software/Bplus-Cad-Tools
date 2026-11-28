using System;
using System.Collections.Generic;
using System.Linq;

namespace BPlus.LiveMap.Core
{
    public sealed class AutoParkInput
    {
        /// <summary>Boundary as x,y pairs (closed, last point not repeated). Obstacles the same.</summary>
        public double[] Boundary; public List<double[]> Obstacles = new List<double[]>();
        public ParkPreset Stall; public double Aisle = 6.0, Setback = 0.5;
        /// <summary>Row direction in degrees (0 = along X). NaN = try several and keep the one that fits most.</summary>
        public double Angle = double.NaN;
        public int Accessible = 2; public double AccessibleWidth = 3.6;
    }

    public sealed class AutoStall { public double[] C; public bool Accessible; }

    public sealed class AutoParkResult
    {
        public List<AutoStall> Stalls = new List<AutoStall>(); public double Angle;
        public int Standard { get { return Stalls.Count(s => !s.Accessible); } }
        public int AccessibleCount { get { return Stalls.Count(s => s.Accessible); } }
        public double BoundaryArea, ObstacleArea;
    }

    /// <summary>Lays out parking stalls inside a boundary: rows in pairs facing an aisle, accessible stalls at the row ends.</summary>
    public static class ParkingAuto
    {
        public static double Area(double[] p)
        {
            double a = 0; int n = p.Length / 2;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; a += p[i * 2] * p[j * 2 + 1] - p[j * 2] * p[i * 2 + 1]; }
            return Math.Abs(a) / 2;
        }

        public static AutoParkResult Run(AutoParkInput inp)
        {
            if (inp.Boundary == null || inp.Boundary.Length < 6) throw new ArgumentException("boundary");
            var cands = new List<double>();
            if (double.IsNaN(inp.Angle))
            {
                for (int a = 0; a < 180; a += 15) cands.Add(a);
                double best = 0; int n = inp.Boundary.Length / 2;
                for (int i = 0; i < n; i++) { int j = (i + 1) % n; double dx = inp.Boundary[j * 2] - inp.Boundary[i * 2], dy = inp.Boundary[j * 2 + 1] - inp.Boundary[i * 2 + 1], l = Math.Sqrt(dx * dx + dy * dy); if (l > best) { best = l; double ang = Math.Atan2(dy, dx) * 180 / Math.PI; ang = ((ang % 180) + 180) % 180; cands.Add(ang); cands.Add((ang + 90) % 180); } }
            }
            else cands.Add(inp.Angle);
            double bestAng = cands[0], bestOff = 0; int bestCount = -1;
            double step = 2 * inp.Stall.Depth + inp.Aisle;
            foreach (double ang in cands)
                for (int k = 0; k < 4; k++)
                {
                    double off = step * k / 4.0;
                    int c = Layout(inp, ang, off, 0).Count;
                    if (c > bestCount) { bestCount = c; bestAng = ang; bestOff = off; }
                }
            var res = new AutoParkResult { Angle = bestAng, BoundaryArea = Area(inp.Boundary) };
            res.Stalls = Layout(inp, bestAng, bestOff, Math.Max(0, inp.Accessible));
            foreach (var o in inp.Obstacles) res.ObstacleArea += Area(o);
            return res;
        }

        static double[] Rot(double[] p, double ang) { var r = new double[p.Length]; double c = Math.Cos(ang * Math.PI / 180), s = Math.Sin(ang * Math.PI / 180); for (int i = 0; i < p.Length; i += 2) { r[i] = p[i] * c - p[i + 1] * s; r[i + 1] = p[i] * s + p[i + 1] * c; } return r; }

        sealed class Run1 { public int Row; public double U0, U1, V; public int Ny; }

        static List<AutoStall> Layout(AutoParkInput inp, double angle, double vOff, int accessible)
        {
            var poly = Rot(inp.Boundary, -angle); var obs = inp.Obstacles.Select(o => Rot(o, -angle)).ToList();
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            for (int i = 0; i < poly.Length; i += 2) { minU = Math.Min(minU, poly[i]); maxU = Math.Max(maxU, poly[i]); minV = Math.Min(minV, poly[i + 1]); maxV = Math.Max(maxV, poly[i + 1]); }
            var P = inp.Stall; double pitch = P.Pitch, depth = P.Depth, aisle = inp.Aisle, step = 2 * depth + aisle;
            double lean = (P.Angle <= 0.001 || P.Angle >= 89.999) ? 0 : P.Length * Math.Cos(P.Angle * Math.PI / 180);
            var pAcc = P.Copy(); if (P.Angle > 0.001) pAcc.Width = Math.Max(P.Width, inp.AccessibleWidth);
            double pa = pAcc.Pitch;
            var runs = new List<Run1>(); int rowNo = 0;
            for (double b0 = minV - step + vOff; b0 < maxV; b0 += step)
            {
                for (int side = 0; side < 2; side++)
                {
                    double v = b0 + depth + (side == 0 ? 0 : aisle); double ny = side == 0 ? -1 : 1;
                    if (v + (ny > 0 ? depth : 0) < minV - 1e-9 || v - (ny < 0 ? depth : 0) > maxV + 1e-9) { rowNo++; continue; }
                    int j0 = -1; double uStart = minU - lean - pitch;
                    int jmax = (int)Math.Ceiling((maxU + lean - uStart) / pitch) + 1;
                    for (int j = 0; j <= jmax + 1; j++)
                    {
                        bool ok = j <= jmax && Valid(StallCorners(uStart + j * pitch, uStart + (j + 1) * pitch, v, ny, P), poly, obs, inp.Setback);
                        if (ok && j0 < 0) j0 = j;
                        if (!ok && j0 >= 0) { runs.Add(new Run1 { Row = rowNo, U0 = uStart + j0 * pitch, U1 = uStart + j * pitch, V = v, Ny = (int)ny }); j0 = -1; }
                    }
                    rowNo++;
                }
            }
            var list = new List<AutoStall>(); int slot = 0;
            foreach (var r in runs)
            {
                bool accS = slot < accessible; slot++;
                bool accE = slot < accessible && r.U1 - r.U0 > 3 * pa; slot++;
                double cursor = r.U0, endRes = accE ? pa : 0;
                Action<double, double, ParkPreset, bool> add = (ua, ub, pp, isAcc) =>
                {
                    var c = StallCorners(ua, ub, r.V, r.Ny, pp);
                    if (Valid(c, poly, obs, inp.Setback)) list.Add(new AutoStall { C = c, Accessible = isAcc });
                };
                if (accS) { add(cursor, cursor + pa, pAcc, true); cursor += pa; }
                while (cursor + pitch <= r.U1 - endRes + 1e-9) { add(cursor, cursor + pitch, P, false); cursor += pitch; }
                if (accE) add(r.U1 - pa, r.U1, pAcc, true);
            }
            // back to the drawing's frame
            foreach (var s in list) s.C = Rot(s.C, angle);
            return list;
        }

        static double[] StallCorners(double ua, double ub, double v, double ny, ParkPreset p)
        {
            return ParkingMath.Corners(ua, v, ub, v, 0, ny, p);
        }

        // ---- geometry ----
        static bool Inside(double x, double y, double[] poly)
        {
            bool c = false; int n = poly.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = poly[i * 2], yi = poly[i * 2 + 1], xj = poly[j * 2], yj = poly[j * 2 + 1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) c = !c;
            }
            return c;
        }

        static double PtSeg(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy; double t = l2 < 1e-12 ? 0 : ((px - ax) * dx + (py - ay) * dy) / l2; t = Math.Max(0, Math.Min(1, t));
            double qx = ax + t * dx - px, qy = ay + t * dy - py; return Math.Sqrt(qx * qx + qy * qy);
        }

        static double Cross(double ax, double ay, double bx, double by, double cx, double cy) { return (bx - ax) * (cy - ay) - (by - ay) * (cx - ax); }

        static bool SegCross(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = Cross(cx, cy, dx, dy, ax, ay), d2 = Cross(cx, cy, dx, dy, bx, by), d3 = Cross(ax, ay, bx, by, cx, cy), d4 = Cross(ax, ay, bx, by, dx, dy);
            return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0)) && d1 != 0 && d2 != 0 && d3 != 0 && d4 != 0;
        }

        static double SegSeg(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            if (SegCross(ax, ay, bx, by, cx, cy, dx, dy)) return 0;
            return Math.Min(Math.Min(PtSeg(ax, ay, cx, cy, dx, dy), PtSeg(bx, by, cx, cy, dx, dy)), Math.Min(PtSeg(cx, cy, ax, ay, bx, by), PtSeg(dx, dy, ax, ay, bx, by)));
        }

        /// <summary>Stall c (4 corners) must lie inside the boundary and keep at least `gap` from its edges, and keep `gap` from every obstacle.</summary>
        static bool Valid(double[] c, double[] boundary, List<double[]> obstacles, double gap)
        {
            for (int k = 0; k < 4; k++) if (!Inside(c[k * 2], c[k * 2 + 1], boundary)) return false;
            if (MinDist(c, boundary) < gap - 1e-6) return false;
            foreach (var o in obstacles)
            {
                for (int k = 0; k < 4; k++) if (Inside(c[k * 2], c[k * 2 + 1], o)) return false;
                int n = o.Length / 2; for (int i = 0; i < n; i++) if (Inside(o[i * 2], o[i * 2 + 1], c)) return false;
                if (MinDist(c, o) < gap - 1e-6) return false;
            }
            return true;
        }

        static double MinDist(double[] c, double[] poly)
        {
            double m = double.MaxValue; int n = poly.Length / 2;
            for (int k = 0; k < 4; k++)
            {
                int k2 = (k + 1) % 4;
                for (int i = 0; i < n; i++) { int j = (i + 1) % n; m = Math.Min(m, SegSeg(c[k * 2], c[k * 2 + 1], c[k2 * 2], c[k2 * 2 + 1], poly[i * 2], poly[i * 2 + 1], poly[j * 2], poly[j * 2 + 1])); }
            }
            return m;
        }
    }
}
