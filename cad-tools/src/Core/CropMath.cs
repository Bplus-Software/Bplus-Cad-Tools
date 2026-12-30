using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>Where a picked window falls inside a map picture. The picture is placed by its lower-left corner and two
    /// vectors (width and height), so a window in drawing units has to be turned into fractions of the picture before any
    /// pixels can be cut.</summary>
    public static class CropMath
    {
        /// <summary>The window as fractions of the picture: s across the width, t up the height, both from the lower-left
        /// corner. False when the window misses the picture completely.</summary>
        public static bool Window(double ax, double ay, double bx, double by,
                                  double ox, double oy, double ux, double uy, double vx, double vy,
                                  out double s0, out double s1, out double t0, out double t1)
        {
            s0 = s1 = t0 = t1 = 0;
            double uu = ux * ux + uy * uy, vv = vx * vx + vy * vy;
            if (uu <= 0 || vv <= 0) return false;
            double sa = ((ax - ox) * ux + (ay - oy) * uy) / uu, ta = ((ax - ox) * vx + (ay - oy) * vy) / vv;
            double sb = ((bx - ox) * ux + (by - oy) * uy) / uu, tb = ((bx - ox) * vx + (by - oy) * vy) / vv;
            s0 = Math.Min(sa, sb); s1 = Math.Max(sa, sb);
            t0 = Math.Min(ta, tb); t1 = Math.Max(ta, tb);
            if (s1 <= 0 || t1 <= 0 || s0 >= 1 || t0 >= 1) return false;
            s0 = Math.Max(0, s0); s1 = Math.Min(1, s1);
            t0 = Math.Max(0, t0); t1 = Math.Min(1, t1);
            return s1 > s0 && t1 > t0;
        }

        /// <summary>The pixel rectangle to cut out of a picture that is w by h pixels. Row 0 of the picture is its top edge,
        /// while t counts up from the bottom, so the top of the rectangle is taken from t1.</summary>
        public static bool Pixels(int w, int h, double s0, double s1, double t0, double t1,
                                  out int x, out int y, out int cw, out int ch)
        {
            x = y = cw = ch = 0;
            if (w <= 0 || h <= 0) return false;
            int x0 = (int)Math.Round(s0 * w), x1 = (int)Math.Round(s1 * w);
            int yTop = (int)Math.Round((1 - t1) * h), yBottom = (int)Math.Round((1 - t0) * h);
            if (x0 < 0) x0 = 0; if (yTop < 0) yTop = 0;
            if (x1 > w) x1 = w; if (yBottom > h) yBottom = h;
            cw = x1 - x0; ch = yBottom - yTop;
            if (cw < 16 || ch < 16) return false;
            x = x0; y = yTop;
            return true;
        }
    }
}
