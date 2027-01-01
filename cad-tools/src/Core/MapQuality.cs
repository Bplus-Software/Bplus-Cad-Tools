using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>How the map quality setting turns into a zoom and a tile allowance. Kept in Core so the four settings can be
    /// checked against a real place on the map, not only described: a higher setting must plan a finer zoom and more tiles for
    /// the same view.</summary>
    public static class MapQuality
    {
        public const int Low = 0, Normal = 1, High = 2, VeryHigh = 3;

        /// <summary>Tiles a draw may use. Normal is what the tool always did.</summary>
        public static int TileBudget(int quality, int boost)
        {
            int b = quality >= VeryHigh ? 400 : quality == High ? 200 : quality <= Low ? 48 : 96;
            if (boost >= 3) b = Math.Max(b, 150);
            return b;
        }

        /// <summary>The zoom a draw starts from: the screen's own resolution moved by the quality setting, then by any one-off
        /// boost, and kept inside the source's top zoom.</summary>
        public static int ZoomFor(double metresPerScreenPixel, double lat, int maxZoom, int quality, int boost)
        {
            int z = Mercator.ZoomFor(metresPerScreenPixel, lat, maxZoom) + (quality - Normal) + boost;
            if (z < 1) z = 1;
            if (z > maxZoom) z = maxZoom;
            return z;
        }
    }
}
