using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using BPlus.LiveMap.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BPlus.LiveMap
{
    /// <summary>Fallback drawing path: when the drawing window refuses transient graphics, the tiles are written as image files and
    /// placed as ordinary raster images on a locked, non-plotting layer. They are erased when the map is turned off or redrawn.</summary>
    static class MapImages
    {
        public const string LayerName = "BPLUS_LIVEMAP";
        static readonly List<ObjectId> _placed = new List<ObjectId>();
        static readonly List<ObjectId> _defs = new List<ObjectId>();
        public static bool Active { get { return _placed.Count > 0; } }

        static string TileDir
        {
            get { string d = Path.Combine(Paths.Dir, "tiles"); Directory.CreateDirectory(d); return d; }
        }

        /// <summary>Writes the tile (with the labels overlay composed on it, when there is one) and returns the file path.</summary>
        static string WriteTile(MapKind kind, TileId id, byte[] data, byte[] overlay)
        {
            string path = Path.Combine(TileDir, kind + "-" + id.Z + "-" + id.X + "-" + id.Y + ".png");
            try
            {
                using (var ms = new MemoryStream(data))
                using (var src = new Bitmap(ms))
                {
                    if (overlay == null) { if (!File.Exists(path)) src.Save(path, ImageFormat.Png); return path; }
                    using (var composed = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(composed))
                        {
                            g.DrawImage(src, 0, 0, src.Width, src.Height);
                            using (var oms = new MemoryStream(overlay)) using (var ov = new Bitmap(oms)) g.DrawImage(ov, 0, 0, src.Width, src.Height);
                        }
                        composed.Save(path, ImageFormat.Png);
                    }
                }
            }
            catch (Exception e) { Log.Write("Tile file " + path + " could not be written: " + e.Message); }
            return path;
        }

        /// <summary>Turns prepared pixels back into a PNG file body, for the fallback path that writes images to disk.</summary>
        public static byte[] EncodePng(PreparedTile tile)
        {
            try
            {
                using (var bmp = new Bitmap(tile.Width, tile.Height, PixelFormat.Format32bppArgb))
                {
                    var data = bmp.LockBits(new Rectangle(0, 0, tile.Width, tile.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try { System.Runtime.InteropServices.Marshal.Copy(tile.Pixels, 0, data.Scan0, tile.Pixels.Length); }
                    finally { bmp.UnlockBits(data); }
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                }
            }
            catch (Exception e) { Log.Write("Tile could not be re-encoded: " + e.Message); return null; }
        }

        /// <summary>Erases every image this add-in placed. Safe to call when there is nothing there.</summary>
        public static void Hide(Document doc)
        {
            try
            {
                if (doc == null || (_placed.Count == 0 && _defs.Count == 0)) return;
                using (Lock(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (var id in _placed)
                    {
                        try { var e = tr.GetObject(id, OpenMode.ForWrite, false); if (e != null) e.Erase(); } catch { }
                    }
                    foreach (var id in _defs)
                    {
                        try { var d = tr.GetObject(id, OpenMode.ForWrite, false); if (d != null) d.Erase(); } catch { }
                    }
                    tr.Commit();
                }
            }
            catch (Exception e) { Log.Write("Map images could not be removed: " + e.Message); }
            finally { _placed.Clear(); _defs.Clear(); }
        }

        /// <summary>Places one image file at a given origin and axes: used by the test card when transients are refused.</summary>
        public static bool ShowOne(Document doc, byte[] png, Point3d origin, Vector3d u, Vector3d v, string name)
        {
            if (doc == null || png == null) return false;
            try
            {
                string path = Path.Combine(TileDir, name + ".png");
                File.WriteAllBytes(path, png);
                var db = doc.Database;
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    ObjectId layerId = EnsureLayer(db, tr);
                    ObjectId dictId = RasterImageDef.GetImageDictionary(db);
                    if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(db);
                    var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                    var def = new RasterImageDef { SourceFileName = path };
                    try { def.Load(); } catch (Exception e) { Log.Write("Test card image load failed: " + e.Message); }
                    dict.SetAt(name + DateTime.Now.Ticks, def);
                    tr.AddNewlyCreatedDBObject(def, true);
                    var img = new RasterImage { ImageDefId = def.ObjectId, ShowImage = true, Orientation = new CoordinateSystem3d(origin, u, v), LayerId = layerId };
                    btr.AppendEntity(img);
                    tr.AddNewlyCreatedDBObject(img, true);
                    SendToBack(tr, btr, img.ObjectId);
                    _placed.Add(img.ObjectId); _defs.Add(def.ObjectId);
                    tr.Commit();
                }
                return true;
            }
            catch (Exception e) { Log.Write("Test card image failed: " + e.Message); return false; }
        }

        /// <summary>Puts the map picture under everything in the drawing: no line, point or label is ever hidden by it.</summary>
        static void SendToBack(Transaction tr, BlockTableRecord btr, ObjectId id)
        {
            try
            {
                var dto = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                var ids = new ObjectIdCollection(); ids.Add(id);
                dto.MoveToBottom(ids);
            }
            catch (Exception e) { Log.Write("The map image could not be sent to the back: " + e.Message); }
        }

        /// <summary>Locks the drawing unless it is already locked: the save event runs inside the save's own lock.</summary>
        static IDisposable Lock(Document doc)
        {
            try { if (doc.LockMode() != DocumentLockMode.NotLocked) return null; } catch { }
            return doc.LockDocument();
        }

        static ObjectId EnsureLayer(Database db, Transaction tr)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(LayerName)) return lt[LayerName];
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord { Name = LayerName, Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 8) };
            try { ltr.IsPlottable = false; } catch { }
            var id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
            return id;
        }
    }
}
