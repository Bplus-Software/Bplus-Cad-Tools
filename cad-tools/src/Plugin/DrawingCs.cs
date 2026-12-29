using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>Converts drawing coordinates to WGS 84 lon/lat and back, using (in this order):
    /// the drawing's own geographic data, then a coordinate system the user picked and saved in this drawing.</summary>
    abstract class CsProvider
    {
        public string Source, Description;
        public abstract void ToLonLat(double x, double y, out double lon, out double lat);
        public abstract void FromLonLat(double lon, double lat, out double x, out double y);
    }

    sealed class GeoDataProvider : CsProvider
    {
        readonly Database _db; readonly ObjectId _id; readonly bool _swap;
        public GeoDataProvider(Database db, ObjectId id, string cs, bool swap)
        { _db = db; _id = id; _swap = swap; Source = "drawing geographic data"; Description = DrawingCs.ShortCs(cs); }

        public override void ToLonLat(double x, double y, out double lon, out double lat)
        {
            using (var tr = _db.TransactionManager.StartOpenCloseTransaction())
            { var g = (GeoLocationData)tr.GetObject(_id, OpenMode.ForRead); var r = g.TransformToLonLatAlt(x, y, 0); lon = r.Longitude; lat = r.Latitude; tr.Commit(); }
        }
        public override void FromLonLat(double lon, double lat, out double x, out double y)
        {
            using (var tr = _db.TransactionManager.StartOpenCloseTransaction())
            { var g = (GeoLocationData)tr.GetObject(_id, OpenMode.ForRead); var p = g.TransformFromLonLatAlt(_swap ? new Point3d(lat, lon, 0) : new Point3d(lon, lat, 0)); x = p.X; y = p.Y; tr.Commit(); }
        }
    }

    sealed class PickedProvider : CsProvider
    {
        readonly CoordSys _cs;
        public PickedProvider(CoordSys cs) { _cs = cs; Source = "coordinate system saved in this drawing"; Description = "EPSG:" + cs.Epsg + " " + cs.Name; }
        public override void ToLonLat(double x, double y, out double lon, out double lat) { _cs.ToLonLat(x, y, out lon, out lat); }
        public override void FromLonLat(double lon, double lat, out double x, out double y) { _cs.FromLonLat(lon, lat, out x, out y); }
    }

    static class DrawingCs
    {
        /// <summary>The drawing's geographic data carries the whole XML definition of the system; a message needs a short name
        /// ("UTM84-37N"), not a screenful of XML.</summary>
        public static string ShortCs(string cs)
        {
            if (string.IsNullOrWhiteSpace(cs)) return "this drawing's coordinate system";
            string s = cs.Trim();
            if (s.StartsWith("<", StringComparison.Ordinal))
            {
                var name = System.Text.RegularExpressions.Regex.Match(s, "<Name>([^<]+)</Name>");
                if (name.Success && name.Groups[1].Value.Trim().Length > 0) return name.Groups[1].Value.Trim();
                var id = System.Text.RegularExpressions.Regex.Match(s, "<(?:Projected|Geographic)CoordinateSystemId>([^<]+)</(?:Projected|Geographic)CoordinateSystemId>");
                if (id.Success && id.Groups[1].Value.Trim().Length > 0) return id.Groups[1].Value.Trim();
                return "the coordinate system stored in this drawing";
            }
            return s.Length > 60 ? s.Substring(0, 60) + "..." : s;
        }

        const string DictName = "BPLUS_LIVEMAP";

        public static double UnitToMetre(Database db)
        {
            double factor = UnitsMath.ToMeters((int)db.Insunits);
            return factor > 0 ? factor : 1.0; // Keep treating undefined drawing units as metres.
        }

        /// <summary>Returns a provider, or null when the drawing has no usable coordinate system (the picker is then shown).</summary>
        public static CsProvider Get(Database db)
        {
            // A system the user picked in the B+ tool always wins over older geographic data in the drawing.
            var chosen = PickedFor(db); if (chosen != null) return chosen;
            try
            {
                ObjectId gid; string geoState;
                if (!GeoAccess.TryGet(db, out gid, out geoState) || geoState == "unreadable") { Log.Write("Drawing geographic data exists but cannot be opened."); return PickedFor(db); }
                if (!gid.IsNull)
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var g = (GeoLocationData)tr.GetObject(gid, OpenMode.ForRead);
                        string cs = ""; try { cs = g.CoordinateSystem ?? ""; } catch { }
                        // Check which axis order the inverse transform wants by round-tripping the reference point.
                        var probe = g.DesignPoint;
                        var ll = g.TransformToLonLatAlt(probe.X, probe.Y, 0);
                        var back = g.TransformFromLonLatAlt(new Point3d(ll.Longitude, ll.Latitude, 0));
                        bool ok = Math.Abs(back.X - probe.X) < 0.5 && Math.Abs(back.Y - probe.Y) < 0.5;
                        bool swap = false;
                        if (!ok)
                        {
                            var back2 = g.TransformFromLonLatAlt(new Point3d(ll.Latitude, ll.Longitude, 0));
                            swap = Math.Abs(back2.X - probe.X) < 0.5 && Math.Abs(back2.Y - probe.Y) < 0.5;
                            if (!swap) { Log.Write("Drawing geographic data found but its transform did not round-trip; ignoring it."); tr.Commit(); return PickedFor(db); }
                        }
                        tr.Commit();
                        return new GeoDataProvider(db, gid, cs, swap);
                    }
                }
            }
            catch (Exception e) { Log.Write("Reading drawing geographic data failed: " + e.GetType().Name + " " + e.Message); }
            return PickedFor(db);
        }

        static CsProvider PickedFor(Database db)
        {
            int epsg = LoadEpsg(db);
            if (epsg == 0) return null;
            var cs = CoordSys.FromEpsg(epsg);
            if (cs == null) return null;
            cs.UnitToMetre = UnitToMetre(db);
            return new PickedProvider(cs);
        }

        public static int LoadEpsg(Database db)
        {
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
                    if (!nod.Contains(DictName)) return 0;
                    var xr = (Xrecord)tr.GetObject(nod.GetAt(DictName), OpenMode.ForRead);
                    foreach (TypedValue tv in xr.Data) if (tv.TypeCode == (short)DxfCode.Int32) return (int)tv.Value;
                }
            }
            catch (Exception e) { Log.Write("Reading saved coordinate system failed: " + e.Message); }
            return 0;
        }

        public static void SaveEpsg(Database db, int epsg)
        {
            using (var tr = db.TransactionManager.StartTransaction())
            {
                SaveEpsg(db, epsg, tr);
                tr.Commit();
            }
        }
        public static void SaveEpsg(Database db, int epsg, Transaction tr)
        {
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForWrite);
            Xrecord xr;
            if (nod.Contains(DictName)) xr = (Xrecord)tr.GetObject(nod.GetAt(DictName), OpenMode.ForWrite);
            else { xr = new Xrecord(); nod.SetAt(DictName, xr); tr.AddNewlyCreatedDBObject(xr, true); }
            xr.Data = new ResultBuffer(new TypedValue((int)DxfCode.Int32, epsg));
        }
    }
}
