using System;
using System.Collections.Generic;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    public partial class Commands
    {
        static void CheckSavedSource(Document doc)
        {
            if (!ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument, doc)
                || Convert.ToInt32(AcApp.GetSystemVariable("DWGTITLED")) == 0
                || Convert.ToInt32(AcApp.GetSystemVariable("DBMOD")) != 0
                || !Path.IsPathRooted(doc.Name) || !File.Exists(doc.Name))
                throw new InvalidOperationException(Ar.T("Save the drawing and clear unsaved changes before making a scaled copy."));
        }

        static string ConvertDrawingCopy(Document doc, double factor)
        {
            using (doc.LockDocument())
            {
                CheckSavedSource(doc);
                var civil = CivilBridge.Find("AeccDbMgd");
                return VerifiedFileCopy.Create(doc.Name, (scratch, result) =>
                {
                    Dictionary<Handle, double[]> expected = null;
                    WithScratch(scratch, db =>
                    {
                        using (var tr = db.TransactionManager.StartTransaction())
                        {
                            expected = SimpleGeometry(db, tr, factor, true, civil != null);
                            tr.Commit();
                        }
                        db.Insunits = UnitsValue.Meters;
                        db.Lunits = 2;
                        VerifyCopyUnits(db, civil, true);
                        db.SaveAs(result, DwgVersion.Current);
                    });
                    WithScratch(result, db =>
                    {
                        VerifyCopyUnits(db, civil, false);
                        using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                        {
                            var actual = SimpleGeometry(db, tr, 1.0, false, civil != null);
                            if (actual.Count != expected.Count) throw new InvalidOperationException("The saved copy has a different object count.");
                            foreach (var entry in expected)
                            {
                                if (!actual.TryGetValue(entry.Key, out var values) || values.Length != entry.Value.Length)
                                    throw new InvalidOperationException("An object did not read back after save: " + entry.Key);
                                for (int i = 0; i < values.Length; i++)
                                {
                                    var want = entry.Value[i]; var got = values[i];
                                    if (double.IsNaN(got) || double.IsInfinity(got) || Math.Abs(want - got) > Math.Max(1e-8, Math.Abs(want) * 1e-12))
                                        throw new InvalidOperationException("Scaled geometry did not verify: " + entry.Key);
                                }
                            }
                        }
                    });
                }, () => CheckSavedSource(doc));
            }
        }

        static void WithScratch(string path, Action<Database> work)
        {
            using (var db = new Database(false, true))
            {
                db.ReadDwgFile(path, FileOpenMode.OpenForReadAndReadShare, false, "");
                db.CloseInput(true);
                var old = HostApplicationServices.WorkingDatabase;
                try { HostApplicationServices.WorkingDatabase = db; work(db); }
                finally { HostApplicationServices.WorkingDatabase = old; }
            }
        }

        static void VerifyCopyUnits(Database db, System.Reflection.Assembly civil, bool set)
        {
            if (civil != null)
            {
                var settings = CivilDrawingSettings(civil, db);
                var zone = settings.GetType().GetProperty("UnitZoneSettings").GetValue(settings, null);
                var p = zone.GetType().GetProperty("DrawingUnits");
                if (p == null || !p.CanRead) throw new InvalidOperationException("Civil 3D drawing units are not readable on the staged drawing.");
                var meter = Array.Find(Enum.GetNames(p.PropertyType), n => n == "Meter" || n == "Meters");
                if (meter == null) throw new InvalidOperationException("Civil 3D did not expose a metre unit for the staged drawing.");
                if (set && !object.Equals(p.GetValue(zone, null), Enum.Parse(p.PropertyType, meter)))
                {
                    if (!p.CanWrite) throw new InvalidOperationException("Civil 3D drawing units cannot be changed in the staged drawing.");
                    p.SetValue(zone, Enum.Parse(p.PropertyType, meter), null);
                }
                if (!string.Equals(p.GetValue(zone, null)?.ToString(), meter, StringComparison.Ordinal))
                    throw new InvalidOperationException("Civil 3D metre units did not read back.");
            }
            if (db.Insunits != UnitsValue.Meters || db.Lunits != 2) throw new InvalidOperationException("Metre and decimal settings did not read back.");
        }

        static Dictionary<Handle, double[]> SimpleGeometry(Database db, Transaction tr, double factor, bool scale, bool civilLoaded)
        {
            var named = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            ObjectId geoId; string geoState;
            if (!GeoAccess.TryGet(db, out geoId, out geoState) || !geoId.IsNull || named.Contains("BPLUS_LIVEMAP"))
                throw new InvalidOperationException(Ar.T("Scaled copy refused: drawings with a coordinate system need separate verification."));
            if (named.Contains("ACAD_DATALINK") && ((DBDictionary)tr.GetObject(named.GetAt("ACAD_DATALINK"), OpenMode.ForRead)).Count > 0)
                throw new InvalidOperationException(Ar.T("Scaled copy refused: the drawing contains linked or unsupported objects."));
            if (!civilLoaded) foreach (DBDictionaryEntry entry in named)
                if (entry.Key.StartsWith("AECC", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Open this Civil drawing in Civil 3D first.");
            var model = SymbolUtilityServices.GetBlockModelSpaceId(db);
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var geometry = new Dictionary<Handle, double[]>();
            foreach (ObjectId bid in table)
            {
                var block = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                if (block.IsFromExternalReference || block.IsFromOverlayReference) throw new InvalidOperationException(Ar.T("Scaled copy refused: the drawing contains linked or unsupported objects."));
                var paperViewport = ObjectId.Null;
                if (bid != model && block.IsLayout)
                {
                    var layout = (Layout)tr.GetObject(block.LayoutId, OpenMode.ForRead);
                    var viewports = layout.GetViewports();
                    if (viewports.Count > 0) paperViewport = viewports[0];
                }
                foreach (ObjectId id in block)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (id == paperViewport && e?.GetType() == typeof(Viewport) && e.ExtensionDictionary.IsNull && e.GetPersistentReactorIds().Count == 0) continue;
                    if (bid != model || e == null || !e.ExtensionDictionary.IsNull || e.GetPersistentReactorIds().Count != 0)
                        throw new InvalidOperationException(Ar.T("Scaled copy refused: the drawing contains linked or unsupported objects.") + " " + id.Handle);
                    using (var xdata = e.XData) if (xdata != null) throw new InvalidOperationException(Ar.T("Scaled copy refused: the drawing contains linked or unsupported objects.") + " " + e.Handle);
                    var record = ReadGeometry(e, factor);
                    if (record == null) throw new InvalidOperationException(Ar.T("Scaled copy refused: the drawing contains linked or unsupported objects.") + " " + e.GetRXClass().DxfName + " " + e.Handle);
                    foreach (var val in record) if (double.IsNaN(val) || double.IsInfinity(val)) throw new InvalidOperationException("Non-finite geometry at " + e.Handle);
                    geometry.Add(e.Handle, record);
                }
            }
            if (geometry.Count == 0) throw new InvalidOperationException("There is no supported model geometry to scale.");
            if (scale) foreach (var handle in geometry.Keys)
            {
                var id = db.GetObjectId(false, handle, 0);
                var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                e.TransformBy(Autodesk.AutoCAD.Geometry.Matrix3d.Scaling(factor, Autodesk.AutoCAD.Geometry.Point3d.Origin));
            }
            return geometry;
        }

        static double[] ReadGeometry(Entity e, double f)
        {
            var vals = new List<double>();
            void Point(Autodesk.AutoCAD.Geometry.Point3d pt) { vals.Add(pt.X * f); vals.Add(pt.Y * f); vals.Add(pt.Z * f); }
            void Direction(Autodesk.AutoCAD.Geometry.Vector3d normal) { vals.Add(normal.X); vals.Add(normal.Y); vals.Add(normal.Z); }
            if (e.GetType() == typeof(Line)) { var x = (Line)e; vals.Add(1); Point(x.StartPoint); Point(x.EndPoint); Direction(x.Normal); vals.Add(x.Thickness * f); }
            else if (e.GetType() == typeof(DBPoint)) { var x = (DBPoint)e; vals.Add(2); Point(x.Position); Direction(x.Normal); vals.Add(x.Thickness * f); vals.Add(x.EcsRotation); }
            else if (e.GetType() == typeof(Circle)) { var x = (Circle)e; vals.Add(3); Point(x.Center); vals.Add(x.Radius * f); Direction(x.Normal); vals.Add(x.Thickness * f); }
            else if (e.GetType() == typeof(Arc)) { var x = (Arc)e; vals.Add(4); Point(x.Center); Point(x.StartPoint); Point(x.EndPoint); vals.Add(x.Radius * f); Direction(x.Normal); vals.Add(x.Thickness * f); }
            else if (e.GetType() == typeof(Polyline))
            {
                var x = (Polyline)e; vals.Add(5); Direction(x.Normal); vals.Add(x.Elevation * f); vals.Add(x.Thickness * f); vals.Add(x.Closed ? 1 : 0);
                for (int i = 0; i < x.NumberOfVertices; i++) { Point(x.GetPoint3dAt(i)); vals.Add(x.GetBulgeAt(i)); vals.Add(x.GetStartWidthAt(i) * f); vals.Add(x.GetEndWidthAt(i) * f); }
            }
            else return null;
            return vals.ToArray();
        }
    }
}
