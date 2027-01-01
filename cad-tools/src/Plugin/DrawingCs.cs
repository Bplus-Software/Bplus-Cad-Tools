using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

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
        readonly CoordSys _cs; readonly Database _db;
        static readonly Dictionary<Database, double> _cache = new Dictionary<Database, double>();

        /// <summary>A sentence for the user when something about the drawing's system is worth saying, or null.</summary>
        public static string Note;

        public PickedProvider(Database db, CoordSys cs, double declaredUnitToMetre)
        {
            _db = db; _cs = cs;
            _cs.UnitToMetre = 1.0;
            Source = "coordinate system saved in this drawing"; Description = "EPSG:" + cs.Epsg + " " + cs.Name;
        }

        /// <summary>Everything is metres. The drawing's numbers are grid metres and nothing is converted, by his decision:
        /// there is no unit heuristic left, so no drawing can be moved by a unit guess, and every tool reports metres.</summary>
        void Metres() { lock (_cache) { _cache[_db] = 1.0; _cs.UnitToMetre = 1.0; } }

        public override void ToLonLat(double x, double y, out double lon, out double lat)
        {
            Metres();
            _cs.ToLonLat(x, y, out lon, out lat);
        }

        public override void FromLonLat(double lon, double lat, out double x, out double y)
        {
            Metres();
            _cs.FromLonLat(lon, lat, out x, out y);
        }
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

        /// <summary>A sentence for the user when the drawing's unit setting and its coordinates disagree, or null.</summary>
        public static string UnitNote { get { return PickedProvider.Note; } }

        /// <summary>Metres per drawing unit, for every length, area, level and coordinate the tools report: one metre.
        ///
        /// By his decision the whole tool works in metres: the drawing's numbers are metres and everything it prints is
        /// metres, whatever the drawing's unit setting says. The setting is not read here and nothing is converted, so a
        /// drawing set to feet with metre values gives the same answers as one set to metres, and no tool can disagree with
        /// another. Nothing is scaled or moved: this only decides how numbers are read and reported.</summary>
        public static double LengthToMetre(Database db) { return 1.0; }

        static bool SamplePoint(Database db, out double x, out double y)
        {
            x = y = 0;
            try
            {
                var mn = db.Extmin; var mx = db.Extmax;
                if (mn != null && mx != null && !double.IsNaN(mn.X) && !double.IsNaN(mx.X) &&
                    Math.Abs(mx.X - mn.X) + Math.Abs(mx.Y - mn.Y) > 1e-9)
                { x = (mn.X + mx.X) / 2; y = (mn.Y + mx.Y) / 2; return true; }
            }
            catch { }
            return false;
        }

        /// <summary>Metres per drawing unit for the callers that ask by this older name: one metre, by the same decision.</summary>
        public static double UnitToMetre(Database db) { return LengthToMetre(db); }

        /// <summary>Returns a provider, or null when the drawing has no usable coordinate system (the picker is then shown).</summary>
        public static CsProvider Get(Database db)
        {
            // The drawing's own setting and the B+ choice are one thing: when Civil 3D or Map says one system and the tool's
            // saved choice says another, the drawing wins and the tool follows it, so every command and every plot agree.
            try
            {
                int mine = LoadEpsg(db), theirs = DrawingSystem(db);
                if (theirs > 0 && mine > 0 && theirs != mine)
                {
                    var a = CoordSys.FromEpsg(mine); var b = CoordSys.FromEpsg(theirs);
                    PickedProvider.Note = Ar.T("The drawing is set to ") + (b != null ? "EPSG:" + b.Epsg + " " + b.Name : "EPSG:" + theirs)
                        + Ar.T(" and the B+ choice was ") + (a != null ? "EPSG:" + a.Epsg + " " + a.Name : "EPSG:" + mine)
                        + Ar.T(". The drawing's own system is used and saved as the B+ choice, so they stay in step. Change it with the Coordinate system button if the drawing's setting is the wrong one.");
                    try { SaveEpsg(db, theirs); } catch (Exception e) { Log.Write("Saving the drawing's system: " + e.Message); }
                }
                else if (theirs > 0 && mine == 0) { try { SaveEpsg(db, theirs); } catch { } }
            }
            catch (Exception e) { Log.Write("Linking the coordinate systems: " + e.Message); }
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
                        // The geographic record carries its own unit. His decision is that the drawing's numbers are metres, so a
                        // record declaring another unit would place the map by that other unit and put it in the wrong place: the
                        // tool then uses the same system through its own metres transform instead, and says why once.
                        bool recordMetres = true; try { recordMetres = g.HorizontalUnits == UnitsValue.Meters; } catch { }
                        if (!recordMetres)
                        {
                            var own = CoordSys.FromEpsg(Core.AutodeskCs.ToEpsg(cs));
                            if (own != null)
                            {
                                tr.Commit();
                                PickedProvider.Note = Ar.T("The drawing's geographic record is set to a unit other than metres. The map uses the drawing's own coordinate system, in metres, which is what B+ CAD Tools works in.");
                                return new PickedProvider(db, own, 1.0);
                            }
                            Log.Write("Geographic record declares a unit other than metres and its coordinate system is not known to this tool: " + cs);
                        }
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

        /// <summary>What the drawing itself says its coordinate system is, from every place AutoCAD and Civil 3D keep it:
        /// the Map/Civil CGEOCS setting, the Civil 3D drawing settings zone, and the drawing's geographic data. Returns 0 when
        /// none of them names a system this tool knows.</summary>
        public static int DrawingSystem(Database db)
        {
            int epsg = 0;
            try
            {
                object v = AcApp.GetSystemVariable("CGEOCS");
                string code = v as string; if (code != null) { int e2 = Core.AutodeskCs.ToEpsg(code); if (e2 > 0) { epsg = e2; PickedProvider.Note = Ar.T("Coordinate system read from the drawing: ") + code.Trim(); } }
            }
            catch (Exception e) { Log.Write("CGEOCS: " + e.Message); }
            if (epsg == 0)
            {
                string zone = CivilZone();
                if (!string.IsNullOrEmpty(zone)) { int e3 = Core.AutodeskCs.ToEpsg(zone); if (e3 > 0) { epsg = e3; PickedProvider.Note = Ar.T("Coordinate system read from the Civil 3D drawing settings: ") + zone.Trim(); } }
            }
            return epsg;
        }

        /// <summary>The zone name in Civil 3D's own drawing settings, read without a hard reference to Civil 3D so plain AutoCAD
        /// is unaffected.</summary>
        static string CivilZone()
        {
            try
            {
                var t = Type.GetType("Autodesk.Civil.ApplicationServices.CivilApplication, AeccDbMgd", false);
                if (t == null) return null;
                var active = t.GetProperty("ActiveDocument", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                object doc = active == null ? null : active.GetValue(null, null);
                if (doc == null) return null;
                var settings = doc.GetType().GetProperty("Settings"); object st = settings == null ? null : settings.GetValue(doc, null);
                var drawing = st == null ? null : st.GetType().GetProperty("DrawingSettings"); object ds = drawing == null ? null : drawing.GetValue(st, null);
                var uz = ds == null ? null : ds.GetType().GetProperty("UnitZoneSettings"); object uzs = uz == null ? null : uz.GetValue(ds, null);
                if (uzs == null) return null;
                var code = uzs.GetType().GetProperty("CoordinateSystemCode"); object c = code == null ? null : code.GetValue(uzs, null);
                string s = c as string;
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            catch (Exception e) { Log.Write("Civil 3D zone: " + e.Message); return null; }
        }

        static CsProvider PickedFor(Database db)
        {
            int epsg = LoadEpsg(db);
            if (epsg == 0) epsg = DrawingSystem(db);
            if (epsg == 0) return null;
            var cs = CoordSys.FromEpsg(epsg);
            if (cs == null) return null;
            return new PickedProvider(db, cs, UnitToMetre(db));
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
