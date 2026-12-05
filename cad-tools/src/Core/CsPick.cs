using System;
using System.Collections.Generic;
using System.Linq;

namespace BPlus.LiveMap.Core
{
    /// <summary>Which Autodesk library entry to write on a drawing when several share one EPSG number.</summary>
    public static class CsPick
    {
        public static bool IsDeprecated(string desc) { return (desc ?? "").IndexOf("deprecated", StringComparison.OrdinalIgnoreCase) >= 0 || (desc ?? "").IndexOf("duplicate of", StringComparison.OrdinalIgnoreCase) >= 0; }

        /// <summary>entries = {id, description}. Returns the indexes in the order to try: current entries first (standard UTM / WGS84 style ids before the rest), deprecated ones last. The original order breaks ties.</summary>
        public static List<int> Order(IList<string[]> entries)
        {
            var idx = Enumerable.Range(0, entries.Count).ToList();
            Func<int, int> rank = i =>
            {
                string id = (entries[i][0] ?? "").ToUpperInvariant(); int r = 0;
                if (IsDeprecated(entries[i][1])) r += 100;
                if (!(id.StartsWith("UTM") || id.StartsWith("WGS84") || id.StartsWith("WGS-84"))) r += 1;
                return r;
            };
            return idx.OrderBy(rank).ThenBy(i => i).ToList();
        }
    }
}
