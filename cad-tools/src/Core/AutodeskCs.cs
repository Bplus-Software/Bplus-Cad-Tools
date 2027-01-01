using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BPlus.LiveMap.Core
{
    /// <summary>Autodesk's own names for coordinate systems, turned into EPSG codes. AutoCAD Map and Civil 3D store a system
    /// as a code such as "UTM84-37N" or as a block of XML, never as an EPSG number, so a drawing that is already set up is not
    /// recognised unless these names are understood.</summary>
    public static class AutodeskCs
    {
        /// <summary>The EPSG code for an Autodesk coordinate system name, or 0 when it is not recognised.</summary>
        public static int ToEpsg(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return 0;
            string s = code.Trim();

            // A block of XML (the full definition): take its name, its id, its code, or an EPSG number written inside it.
            if (s.StartsWith("<", StringComparison.Ordinal))
            {
                var id = Regex.Match(s, "<(?:Projected|Geographic)CoordinateSystemId>([^<]+)</");
                if (id.Success && ToEpsg(id.Groups[1].Value) > 0) return ToEpsg(id.Groups[1].Value);
                var nm = Regex.Match(s, "<Name>([^<]+)</Name>");
                if (nm.Success && ToEpsg(nm.Groups[1].Value) > 0) return ToEpsg(nm.Groups[1].Value);
                foreach (var tag in new[] { "Code", "CoordinateSystemCode", "CoordSysCode", "EpsgCode" })
                {
                    var cd = Regex.Match(s, "<" + tag + ">([^<]+)</" + tag + ">");
                    if (cd.Success && ToEpsg(cd.Groups[1].Value) > 0) return ToEpsg(cd.Groups[1].Value);
                }
                var wkid = Regex.Match(s, "<(?:Projected|Geographic)CoordinateSystemId>\\s*(\\d{4,6})");
                if (wkid.Success) return Parse(wkid.Groups[1].Value);
                // Last: an EPSG number or an Autodesk zone name written anywhere inside the definition.
                var inText = Regex.Match(s, "EPSG[^0-9<]{0,12}([0-9]{4,5})", RegexOptions.IgnoreCase);
                if (inText.Success) { int e2 = Parse(inText.Groups[1].Value); if (e2 > 0) return e2; }
                var anyZone = Regex.Match(s, @"UTM[ _-]*(?:zone)?[ _-]*([0-9]{1,2})[ _-]*([NS])", RegexOptions.IgnoreCase);
                if (anyZone.Success) { int e3 = Zone(32600, 32700, anyZone); if (e3 > 0) return e3; }
                return 0;
            }

            // A bare EPSG number.
            int n = Parse(s);
            if (n > 0) return n;

            // UTM84-37N, WGS84-UTM-37N, UTM-37N ...
            var utm = Regex.Match(s, @"UTM\s*84\s*[-_ ]\s*(\d{1,2})\s*([NS])", RegexOptions.IgnoreCase);
            if (!utm.Success) utm = Regex.Match(s, @"WGS\s*84\s*[-_ /]*\s*UTM\s*[-_ ]?\s*(\d{1,2})\s*([NS])", RegexOptions.IgnoreCase);
            if (utm.Success) return Zone(32600, 32700, utm);


            // KSA-GRF17 / GRF17 zone, MTRF-2000 zone.
            var grf = Regex.Match(s, @"GRF\s*17\s*[-_ ]\s*(\d{1,2})\s*([NS])?", RegexOptions.IgnoreCase);
            if (grf.Success) return Zone(9320, 9320, grf);
            var mtrf = Regex.Match(s, @"MTRF\s*[-_ ]?\s*2000\s*[-_ ]\s*(\d{1,2})\s*([NS])?", RegexOptions.IgnoreCase);
            if (mtrf.Success) return Zone(8800, 8800, mtrf);

            // Ain el Abd (the older Saudi datum): AIN-37N, AIND-37N, UTM-AIN-37N, Ain el Abd UTM zone 37N.
            var ain = Regex.Match(s, @"AIN[ _-]*(?:D|EL[ _-]*ABD)?[^0-9]{0,14}(\d{1,2})\s*([NS])?", RegexOptions.IgnoreCase);
            if (ain.Success) return Zone(20400, 20400, ain);

            // Aramco Lambert.
            if (s.IndexOf("ARAMCO", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf("LAMBERT", StringComparison.OrdinalIgnoreCase) >= 0) return 2318;

            // Last: the plain name Esri and AutoCAD's own library use ("WGS 84 / UTM zone 37N", "WGS_1984_UTM_Zone_37N").
            // Every datum-specific name above also contains "UTM zone", so this is the fallback, never the first answer.
            var utmZone = Regex.Match(s, @"UTM[ _-]*(?:zone)?[ _-]*([0-9]{1,2})[ _-]*([NS])", RegexOptions.IgnoreCase);
            if (utmZone.Success) { int ez = Zone(32600, 32700, utmZone); if (ez > 0) return ez; }
            return 0;
        }

        static int Zone(int northBase, int southBase, Match m)
        {
            int zone; if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out zone)) return 0;
            if (zone < 1 || zone > 60) return 0;
            bool south = m.Groups.Count > 2 && m.Groups[2].Success && m.Groups[2].Value.Equals("S", StringComparison.OrdinalIgnoreCase);
            int epsg = (south ? southBase : northBase) + zone;
            return CoordSys.FromEpsg(epsg) != null ? epsg : 0;
        }

        static int Parse(string s)
        {
            int n; if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return 0;
            return n >= 2000 && n <= 40000 && CoordSys.FromEpsg(n) != null ? n : 0;
        }
    }
}

namespace BPlus.LiveMap.Core
{
    /// <summary>Which unit factor turns a drawing's numbers into the metres its coordinate system expects. The drawing's unit
    /// setting alone cannot answer that: a drawing made in feet and later given metre values still says feet.</summary>
    public static class MapUnits
    {
        /// <summary>A UTM easting is always between 100 km and 900 km and a northing under 10,000 km, whatever the drawing's
        /// unit setting claims. When the numbers are in that range they are metres; when only the converted numbers are, the
        /// drawing really is in its own units. When neither or both readings fit, metres are used, which is what a metric grid
        /// stores.</summary>
        public static double ForUtm(double x, double y, double declaredUnitToMetre)
        {
            if (Math.Abs(declaredUnitToMetre - 1.0) < 1e-9 || declaredUnitToMetre <= 0) return 1.0;
            bool now = LooksUtmMetres(x, y), after = LooksUtmMetres(x * declaredUnitToMetre, y * declaredUnitToMetre);
            if (now && !after) return 1.0;
            if (after && !now) return declaredUnitToMetre;
            return 1.0;
        }

        public static bool LooksUtmMetres(double x, double y)
        {
            return Math.Abs(x) >= 100000 && Math.Abs(x) <= 900000 && y >= 0 && y <= 10000000;
        }
    }
}
