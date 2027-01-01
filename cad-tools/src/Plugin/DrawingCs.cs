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
                if (theirs > 0 && CoordSys.FromEpsg(theirs) == null)
                    PickedProvider.Note = Ar.T("The drawing is set to EPSG:") + theirs + Ar.T(", which this tool cannot convert. Choose the matching system with the Coordinate system button, or tell me the code so I can add it.");
                else if (theirs > 0 && mine > 0 && theirs != mine)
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
        public static int DrawingSystem(Database db) { string w; return DrawingSystem(db, out w); }

        /// <summary>The same, and where it was found, in words fit for the screen.</summary>
        public static int DrawingSystem(Database db, out string where)
        {
            // The Civil 3D drawing settings first: that is the window he sets and checks, and it is the drawing's own statement of
            // its zone. CGEOCS is the Map-level copy of the same thing; it is used when Civil 3D has nothing, and a disagreement
            // is said out loud rather than silently resolved.
            where = null;
            string cw = null; int cge = Cgeocs(db, out cw);
            int epsg = CivilZone(db, out where);
            if (epsg == 0) { where = cw; return cge; }
            if (cge > 0 && cge != epsg)
                where += Ar.T(". The drawing's GIS setting says EPSG:") + cge + Ar.T(", and the Civil 3D drawing settings are the ones used");
            return epsg;
        }

        /// <summary>The system the tool is using in this drawing, and where it came from: what the drawing itself says first
        /// (CGEOCS, then the Civil 3D drawing settings, then its geographic data), and only then the choice saved here earlier,
        /// because the drawing's own setting wins. This is what the Coordinate system dialog opens on.</summary>
        public static int CurrentFor(Database db, out string where, out bool fromTool)
        {
            fromTool = false;
            int epsg = DrawingSystem(db, out where);
            if (epsg == 0) epsg = GeoDataEpsg(db, out where);
            if (epsg > 0)
            {
                int saved = LoadEpsg(db);
                if (saved > 0 && saved != epsg) where += Ar.T(". The choice saved here earlier was EPSG:") + saved + Ar.T(", and the drawing's own setting is the one that counts");
            }
            if (epsg == 0)
            {
                int saved = LoadEpsg(db);
                if (saved > 0) { where = Ar.T("chosen in this drawing by B+ CAD Tools earlier"); fromTool = true; return saved; }
            }
            return epsg;
        }

        /// <summary>CGEOCS: the GIS coordinate system assigned to the drawing file (AutoCAD Map and Civil 3D keep it, saved in
        /// the drawing, read-only, and "None" when the drawing has none).</summary>
        static int Cgeocs(Database db, out string where)
        {
            where = null;
            try
            {
                string code = Convert.ToString(AcApp.GetSystemVariable("CGEOCS"));
                if (string.IsNullOrWhiteSpace(code) || code.Trim().Equals("None", StringComparison.OrdinalIgnoreCase))
                { Log.Write("CGEOCS is empty or None: the drawing has no GIS coordinate system assigned."); return 0; }
                int epsg = GeoAccess.EpsgOf(code); if (epsg == 0) epsg = Core.AutodeskCs.ToEpsg(code);
                if (epsg > 0) { where = Ar.T("the drawing's GIS setting (CGEOCS ") + code.Trim() + ")"; PickedProvider.Note = Ar.T("Coordinate system read from the drawing: ") + code.Trim(); return epsg; }
                Log.Write("CGEOCS says '" + code.Trim() + "', which this tool does not recognise.");
            }
            catch (Exception e) { Log.Write("CGEOCS: " + e.GetType().Name + " " + e.Message); }
            return 0;
        }

        /// <summary>The Civil 3D drawing settings zone (Settings, Drawing settings, Units and zone). Reached through the
        /// documented CivilDocument.GetCivilDocument(Database), which takes the drawing itself, and then Settings (SettingsRoot),
        /// DrawingSettings (SettingsDrawing), UnitZoneSettings (SettingsUnitZone) and CoordinateSystemCode. Reflection keeps plain
        /// AutoCAD free of a hard Civil 3D reference; every step logs its name so a failure says where it stopped.</summary>
        static int CivilZone(Database db, out string where)
        {
            where = null;
            try
            {
                object civil = null;
                var docType = CivilType("Autodesk.Civil.ApplicationServices.CivilDocument");
                if (docType != null)
                {
                    var get = docType.GetMethod("GetCivilDocument", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new[] { typeof(Database) }, null);
                    if (get != null) { try { civil = get.Invoke(null, new object[] { db }); } catch (Exception e) { Log.Write("CivilDocument.GetCivilDocument: " + Unwrap(e)); } }
                    else Log.Write("CivilDocument has no static GetCivilDocument(Database).");
                }
                if (civil == null)
                {
                    var appType = CivilType("Autodesk.Civil.ApplicationServices.CivilApplication");
                    var active = appType == null ? null : appType.GetProperty("ActiveDocument", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (active != null) { try { civil = active.GetValue(null, null); } catch (Exception e) { Log.Write("CivilApplication.ActiveDocument: " + Unwrap(e)); } }
                }
                if (civil == null) { Log.Write("Civil 3D is not available in this session, so its drawing settings cannot be read."); return 0; }

                object settings = Prop(civil, "Settings", "CivilDocument.Settings");
                object drawing = Prop(settings, "DrawingSettings", "SettingsRoot.DrawingSettings");
                object zone = Prop(drawing, "UnitZoneSettings", "SettingsDrawing.UnitZoneSettings");
                string code = Prop(zone, "CoordinateSystemCode", "SettingsUnitZone.CoordinateSystemCode") as string;
                if (string.IsNullOrWhiteSpace(code)) { Log.Write("The Civil 3D drawing settings hold no coordinate system code."); return 0; }
                int epsg = GeoAccess.EpsgOf(code); if (epsg == 0) epsg = Core.AutodeskCs.ToEpsg(code);
                if (epsg > 0) { where = Ar.T("the Civil 3D drawing settings (") + code.Trim() + ")"; PickedProvider.Note = Ar.T("Coordinate system read from the Civil 3D drawing settings: ") + code.Trim(); return epsg; }
                Log.Write("The Civil 3D zone '" + code.Trim() + "' is not recognised by this tool.");
            }
            catch (Exception e) { Log.Write("Civil 3D drawing settings: " + Unwrap(e)); }
            return 0;
        }

        /// <summary>The drawing's geographic data object (what MAPCSASSIGN and Civil 3D write): its coordinate system is a full
        /// XML definition, and the name or id inside it is what tells us the system.</summary>
        static int GeoDataEpsg(Database db, out string where)
        {
            where = null;
            try
            {
                ObjectId gid; string state;
                if (!GeoAccess.TryGet(db, out gid, out state) || gid.IsNull) { Log.Write("No geographic data in the drawing (" + state + ")."); return 0; }
                string cs = "";
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var g = (GeoLocationData)tr.GetObject(gid, OpenMode.ForRead);
                    try { cs = g.CoordinateSystem ?? ""; } catch (Exception e) { Log.Write("GeoLocationData.CoordinateSystem: " + e.Message); }
                    tr.Commit();
                }
                if (string.IsNullOrWhiteSpace(cs)) { Log.Write("The drawing's geographic data holds no coordinate system definition."); return 0; }
                int epsg = GeoAccess.EpsgOf(cs); if (epsg == 0) epsg = Core.AutodeskCs.ToEpsg(cs);
                if (epsg > 0) { where = Ar.T("the drawing's geographic data (") + ShortCs(cs) + ")"; return epsg; }
                Log.Write("The drawing's geographic data holds a system this tool does not recognise: " + ShortCs(cs));
            }
            catch (Exception e) { Log.Write("Geographic data: " + Unwrap(e)); }
            return 0;
        }

        /// <summary>One line for the check command: what every place in the drawing says, so a drawing where nothing is found can
        /// be diagnosed on the machine that has it.</summary>
        public static string Diagnose(Database db)
        {
            var sb = new System.Text.StringBuilder();
            string raw; try { raw = Convert.ToString(AcApp.GetSystemVariable("CGEOCS")); } catch (Exception e) { raw = "error " + e.GetType().Name; }
            sb.Append("CGEOCS='" + raw + "'");
            string w; int z = CivilZone(db, out w); sb.Append(" | civil3d " + (z > 0 ? "EPSG:" + z + " (" + w + ")" : "none"));
            int g = GeoDataEpsg(db, out w); sb.Append(" | geodata " + (g > 0 ? "EPSG:" + g : "none"));
            try { ObjectId id; string st; GeoAccess.TryGet(db, out id, out st); sb.Append(" [" + st + "]"); } catch { }
            int saved = LoadEpsg(db); sb.Append(" | bplus " + (saved > 0 ? "EPSG:" + saved : "none"));
            int cur = CurrentFor(db, out w, out bool tool); sb.Append(" | used " + (cur > 0 ? "EPSG:" + cur + " from " + w : "none"));
            return sb.ToString();
        }

        static string Unwrap(Exception e)
        {
            var t = e as System.Reflection.TargetInvocationException;
            var in0 = t != null && t.InnerException != null ? t.InnerException : e;
            return in0.GetType().Name + " " + in0.Message;
        }

        static object Prop(object o, string name, string what)
        {
            if (o == null) { Log.Write("Civil 3D: " + what + " not reached (the step before it returned nothing)."); return null; }
            var p = o.GetType().GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            if (p == null) { Log.Write("Civil 3D: " + o.GetType().FullName + " has no property " + name + "."); return null; }
            try { return p.GetValue(o, null); } catch (Exception e) { Log.Write("Civil 3D " + what + ": " + Unwrap(e)); return null; }
        }

        static Type CivilType(string fullName)
        {
            Type t = null;
            try { t = Type.GetType(fullName + ", AeccDbMgd", false); } catch { }
            if (t != null) return t;
            try { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { t = a.GetType(fullName, false); if (t != null) return t; } } catch { }
            try { t = System.Reflection.Assembly.Load("AeccDbMgd").GetType(fullName, false); } catch { }
            return t;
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
