using System;
using System.Collections.Generic;

namespace BPlus.LiveMap.Core
{
    public sealed class DimSeg
    {
        public double X1, Y1, X2, Y2, Bulge, Len, Nx, Ny; public int Kind; // Kind: 0 aligned, 1 horizontal, 2 vertical, 3 arc
        public double Cx, Cy, R, Mx, My, ArcLen; // arc data (Kind 3): centre, radius, arc midpoint, arc length
    }

    /// <summary>Works out which sides of a polyline get a dimension and on which side of the shape it goes (BPDIMAUTO).</summary>
    public static class DimMath
    {
        public static double Area(IList<double[]> v) { double a = 0; for (int i = 0; i < v.Count; i++) { var p = v[i]; var q = v[(i + 1) % v.Count]; a += p[0] * q[1] - q[0] * p[1]; } return a / 2; }

        /// <summary>Centre, radius and the mid point of the arc made by a bulge between two points.</summary>
        public static void BulgeArc(double x1, double y1, double x2, double y2, double bulge, out double cx, out double cy, out double r, out double mx, out double my, out double arcLen)
        {
            double dx = x2 - x1, dy = y2 - y1, L = Math.Sqrt(dx * dx + dy * dy), th = 4 * Math.Atan(bulge);
            double hx = (x1 + x2) / 2, hy = (y1 + y2) / 2, k = (L / 2) / Math.Tan(th / 2);
            cx = hx + (-dy / L) * k; cy = hy + (dx / L) * k;
            r = Math.Sqrt((x1 - cx) * (x1 - cx) + (y1 - cy) * (y1 - cy)); arcLen = r * Math.Abs(th);
            double a = th / 2, ca = Math.Cos(a), sa = Math.Sin(a), px = x1 - cx, py = y1 - cy;
            mx = cx + ca * px - sa * py; my = cy + sa * px + ca * py;
        }

        /// <summary>verts = {x, y, bulge} per vertex. Collinear straight neighbours are merged, sides shorter than minLen are skipped. Normals point away from the inside of a closed shape (to the right for an open one).</summary>
        public static List<DimSeg> Sides(IList<double[]> verts, bool closed, double minLen, bool merge)
        {
            var res = new List<DimSeg>(); int n = verts.Count; if (n < 2) return res;
            double sgn = 1;
            if (closed && n >= 3) { var xy = new List<double[]>(); foreach (var v in verts) xy.Add(new[] { v[0], v[1] }); sgn = Area(xy) >= 0 ? 1 : -1; }
            int cnt = closed ? n : n - 1;
            var raw = new List<DimSeg>();
            for (int i = 0; i < cnt; i++)
            {
                var a = verts[i]; var b = verts[(i + 1) % n]; double dx = b[0] - a[0], dy = b[1] - a[1], L = Math.Sqrt(dx * dx + dy * dy); if (L < 1e-12) continue;
                var s = new DimSeg { X1 = a[0], Y1 = a[1], X2 = b[0], Y2 = b[1], Bulge = a[2], Len = L };
                if (Math.Abs(a[2]) > 1e-9)
                {
                    s.Kind = 3; BulgeArc(s.X1, s.Y1, s.X2, s.Y2, s.Bulge, out s.Cx, out s.Cy, out s.R, out s.Mx, out s.My, out s.ArcLen);
                    double ox = s.Mx - s.Cx, oy = s.My - s.Cy, ol = Math.Sqrt(ox * ox + oy * oy); s.Nx = ox / ol; s.Ny = oy / ol; if (closed && n >= 3 && (a[2] > 0) != (sgn > 0)) { s.Nx = -s.Nx; s.Ny = -s.Ny; }
                }
                else { s.Nx = sgn * dy / L; s.Ny = -sgn * dx / L; }
                raw.Add(s);
            }
            if (merge)
            {
                var m = new List<DimSeg>();
                foreach (var s in raw)
                {
                    if (m.Count > 0 && Collinear(m[m.Count - 1], s)) { var p = m[m.Count - 1]; p.X2 = s.X2; p.Y2 = s.Y2; p.Len = Math.Sqrt((p.X2 - p.X1) * (p.X2 - p.X1) + (p.Y2 - p.Y1) * (p.Y2 - p.Y1)); }
                    else m.Add(s);
                }
                if (closed && m.Count > 2 && Collinear(m[m.Count - 1], m[0])) { var l = m[m.Count - 1]; var f = m[0]; f.X1 = l.X1; f.Y1 = l.Y1; f.Len = Math.Sqrt((f.X2 - f.X1) * (f.X2 - f.X1) + (f.Y2 - f.Y1) * (f.Y2 - f.Y1)); m.RemoveAt(m.Count - 1); }
                raw = m;
            }
            foreach (var s in raw)
            {
                if (s.Len < minLen) continue;
                if (s.Kind != 3) { double tol = 1e-6 * Math.Max(1, s.Len); if (Math.Abs(s.Y2 - s.Y1) <= tol) s.Kind = 1; else if (Math.Abs(s.X2 - s.X1) <= tol) s.Kind = 2; else s.Kind = 0; }
                res.Add(s);
            }
            return res;
        }

        static bool Collinear(DimSeg a, DimSeg b)
        {
            if (a.Kind == 3 || b.Kind == 3 || Math.Abs(a.Bulge) > 1e-9 || Math.Abs(b.Bulge) > 1e-9) return false;
            double ux = a.X2 - a.X1, uy = a.Y2 - a.Y1, vx = b.X2 - b.X1, vy = b.Y2 - b.Y1, ul = Math.Sqrt(ux * ux + uy * uy), vl = Math.Sqrt(vx * vx + vy * vy);
            if (ul < 1e-12 || vl < 1e-12) return false;
            return Math.Abs(ux * vy - uy * vx) <= 1e-9 * ul * vl && (ux * vx + uy * vy) > 0;
        }

        /// <summary>True when one of the sides already has the full length along the given axis (so an overall dimension would repeat it).</summary>
        public static bool HasFullSide(IList<DimSeg> sides, bool horizontal, double full)
        {
            foreach (var s in sides) if (s.Kind == (horizontal ? 1 : 2) && Math.Abs(s.Len - full) <= 1e-6 * Math.Max(1, full)) return true;
            return false;
        }
    }
}
