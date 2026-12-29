using System;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using BPlus.LiveMap.Core;

namespace BPlus.LiveMap
{
    /// <summary>Reads a drawing's geographic data without trusting Database.GeoDataObject.
    /// On Civil 3D 2021 that property throws eKeyNotFound on a drawing that has no geographic data yet, so treating
    /// the exception as a failure made every assignment attempt stop before it wrote anything. The record itself is a
    /// GEODATA object owned by model space's extension dictionary under ACAD_GEOGRAPHICDATA.</summary>
    static class GeoAccess
    {
        public const string Key = "ACAD_GEOGRAPHICDATA";

        /// <summary>state: "none" (no geographic data), "present", or "unreadable". Returns false only when it cannot tell.</summary>
        public static bool TryGet(Database db, out ObjectId id, out string state)
        {
            id = ObjectId.Null; state = "none";
            try
            {
                var got = db.GeoDataObject;
                if (!got.IsNull) { id = got; state = "present"; }
                return true;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                if (ex.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.KeyNotFound) return true;   // no geographic data in this drawing
                Log.Write("GeoAccess getter: " + ex.ErrorStatus + " " + ex.Message);
            }
            catch (System.Exception ex) { Log.Write("GeoAccess getter: " + ex.Message); }
            try
            {
                using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                    if (ms.ExtensionDictionary.IsNull) { state = "none"; return true; }
                    var xd = (DBDictionary)tr.GetObject(ms.ExtensionDictionary, OpenMode.ForRead);
                    if (!xd.Contains(Key)) { state = "none"; return true; }
                    id = xd.GetAt(Key);
                    state = id.IsNull ? "none" : "present";
                    return true;
                }
            }
            catch (System.Exception ex) { Log.Write("GeoAccess dictionary: " + ex); state = "unreadable"; return false; }
        }

        /// <summary>The stored coordinate-system definition (library code or XML), or null.</summary>
        public static string ReadSystem(Database db)
        {
            ObjectId id; string state;
            if (!TryGet(db, out id, out state) || id.IsNull) return null;
            try
            {
                using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    var g = (GeoLocationData)tr.GetObject(id, OpenMode.ForRead);
                    return g.CoordinateSystem;
                }
            }
            catch (System.Exception ex) { Log.Write("GeoAccess.ReadSystem: " + ex.Message); return null; }
        }

        /// <summary>The EPSG number a stored definition names, or 0. Accepts a library code or an XML definition.</summary>
        public static int EpsgOf(string stored)
        {
            var s = (stored ?? "").Trim();
            if (s.Length == 0) return 0;
            if (!s.StartsWith("<"))
            {
                try { using (var c = GeoCoordinateSystem.Create(s)) return c.EPSGcode; } catch { }
            }
            var m = Regex.Match(s, "EPSG[^0-9<]{0,12}([0-9]{4,5})", RegexOptions.IgnoreCase);
            if (m.Success) { int n; if (int.TryParse(m.Groups[1].Value, out n)) return n; }
            try { using (var c = GeoCoordinateSystem.Create(s)) return c.EPSGcode; } catch { }
            return 0;
        }
    }
}
