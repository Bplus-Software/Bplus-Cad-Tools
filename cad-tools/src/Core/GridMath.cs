using System;
using System.Collections.Generic;

namespace BPlus.LiveMap.Core
{
    public sealed class GridResult
    {
        public List<double[][]> Whole = new List<double[][]>();    // cells fully inside, 4 corners each (world E,N)
        public List<double[][]> Crossing = new List<double[][]>(); // cells that overlap the boundary but are not fully inside
        public List<double[]> Nodes = new List<double[]>();        // grid intersections inside the boundary
        public List<double[]> AllNodes = new List<double[]>();     // grid intersections of the drawn cells (used when inside-only is off)
        public bool TooMany; public long CellCount;
    }

    /// <summary>Fills a closed boundary with a grid of rectangles. Angle 0 = North/East (drawing X/Y); positive angle rotates counter-clockwise.</summary>
    public static class GridMath
    {
        public const long MaxCells = 100000;

        static double[] Rot(double x, double y, double c, double s) { return new[] { c * x - s * y, s * x + c * y }; }

        static bool SegHitsSeg(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
        {
            double d1 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), d2 = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
            double d3 = (dx - cx) * (ay - cy) - (dy - cy) * (ax - cx), d4 = (dx - cx) * (by - cy) - (dy - cy) * (bx - cx);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }

        static bool OnEdge(IList<double[]> p, double x, double y, double eps)
        {
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                double ax = p[j][0], ay = p[j][1], bx = p[i][0], by = p[i][1], vx = bx - ax, vy = by - ay, L2 = vx * vx + vy * vy;
                double t = L2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((x - ax) * vx + (y - ay) * vy) / L2));
                double ex = ax + t * vx - x, ey = ay + t * vy - y; if (ex * ex + ey * ey <= eps * eps) return true;
            }
            return false;
        }
        static bool In(IList<double[]> p, double x, double y, double eps) { return OnEdge(p, x, y, eps) || CutFill.InPolygon(p, x, y); }

        public static GridResult Build(IList<double[]> poly, double dx, double dy, double angleDeg, bool includeCrossing, bool wantNodes)
        {
            var r = new GridResult();
            if (poly == null || poly.Count < 3 || !(dx > 0) || !(dy > 0)) return r;
            double a = angleDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            // polygon in the grid frame (rotated by -angle)
            var p = new List<double[]>(); double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
            foreach (var v in poly) { var q = Rot(v[0], v[1], c, -s); p.Add(q); minx = Math.Min(minx, q[0]); miny = Math.Min(miny, q[1]); maxx = Math.Max(maxx, q[0]); maxy = Math.Max(maxy, q[1]); }
            double cx = Math.Max(1, Math.Ceiling((maxx - minx) / dx - 1e-9)), cy = Math.Max(1, Math.Ceiling((maxy - miny) / dy - 1e-9));
            double count = cx * cy;
            if (double.IsNaN(count) || count >= long.MaxValue) { r.TooMany = true; r.CellCount = long.MaxValue; return r; }
            r.CellCount = (long)count;
            if (r.CellCount > MaxCells) { r.TooMany = true; return r; }
            long nx = (long)cx, ny = (long)cy;
            Func<double, double, double[]> W = (x, y) => Rot(x, y, c, s);
            int n = p.Count; double eps = Math.Max(1e-7, 1e-9 * Math.Max(maxx - minx, maxy - miny));
            var nodeSeen = new HashSet<long>(); var allSeen = new HashSet<long>();
            Action<long, long, double, double> addAll = (i, j, x, y) => { if (allSeen.Add(i * 1000003L + j)) r.AllNodes.Add(W(x, y)); };
            for (long i = 0; i < nx; i++)
                for (long j = 0; j < ny; j++)
                {
                    double x0 = minx + i * dx, y0 = miny + j * dy, x1 = x0 + dx, y1 = y0 + dy;
                    if (x0 > maxx || y0 > maxy) continue;
                    bool k0 = In(p, x0, y0, eps), k1 = In(p, x1, y0, eps), k2 = In(p, x1, y1, eps), k3 = In(p, x0, y1, eps);
                    bool allIn = k0 && k1 && k2 && k3, anyIn = (k0 && !OnEdge(p, x0, y0, eps)) || (k1 && !OnEdge(p, x1, y0, eps)) || (k2 && !OnEdge(p, x1, y1, eps)) || (k3 && !OnEdge(p, x0, y1, eps)) || CutFill.InPolygon(p, (x0 + x1) / 2, (y0 + y1) / 2);
                    bool cross = false;
                    for (int e = 0; e < n && !cross; e++)
                        {
                            var u = p[e]; var w = p[(e + 1) % n];
                            if (u[0] > x0 && u[0] < x1 && u[1] > y0 && u[1] < y1) { cross = true; break; }
                            if (SegHitsSeg(u[0], u[1], w[0], w[1], x0, y0, x1, y0) || SegHitsSeg(u[0], u[1], w[0], w[1], x1, y0, x1, y1) ||
                                SegHitsSeg(u[0], u[1], w[0], w[1], x1, y1, x0, y1) || SegHitsSeg(u[0], u[1], w[0], w[1], x0, y1, x0, y0)) cross = true;
                        }
                    var cell = new[] { W(x0, y0), W(x1, y0), W(x1, y1), W(x0, y1) };
                    if (allIn && !cross) { r.Whole.Add(cell); addAll(i, j, x0, y0); addAll(i + 1, j, x1, y0); addAll(i + 1, j + 1, x1, y1); addAll(i, j + 1, x0, y1); }
                    else if (anyIn || cross) { if (includeCrossing) { r.Crossing.Add(cell); addAll(i, j, x0, y0); addAll(i + 1, j, x1, y0); addAll(i + 1, j + 1, x1, y1); addAll(i, j + 1, x0, y1); } }
                }
            if (wantNodes)
                for (long i = 0; i <= nx; i++)
                    for (long j = 0; j <= ny; j++)
                    {
                        double x = minx + i * dx, y = miny + j * dy;
                        if (In(p, x, y, eps) && nodeSeen.Add(i * 1000003L + j)) r.Nodes.Add(W(x, y));
                    }
            return r;
        }
    }
}
