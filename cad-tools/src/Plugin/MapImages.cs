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
        // Tracked per drawing. A single shared list meant that with two drawings open, one drawing's picture could not be
        // erased from the other and stayed on screen for ever, which shows up as bands of old map views.
        static readonly Dictionary<Database, List<ObjectId>> _placedByDb = new Dictionary<Database, List<ObjectId>>();
        static readonly List<ObjectId> _defs = new List<ObjectId>();
        static List<ObjectId> Placed(Database db)
        {
            List<ObjectId> l;
            if (!_placedByDb.TryGetValue(db, out l)) { l = new List<ObjectId>(); _placedByDb[db] = l; }
            return l;
        }
        public static bool Active { get { foreach (var kv in _placedByDb) if (kv.Value.Count > 0) return true; return false; } }

        /// <summary>How many map pictures (live map and captures) this drawing holds right now.</summary>
        public static int CountIn(Document doc)
        {
            try
            {
                if (doc == null) return 0;
                int n = 0;
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    var ours = new List<ObjectId>();
                    if (lt.Has(LayerName)) ours.Add(lt[LayerName]);
                    if (lt.Has(CaptureLayerName)) ours.Add(lt[CaptureLayerName]);
                    foreach (ObjectId id in btr)
                    {
                        var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                        if (img != null && ours.Contains(img.LayerId)) n++;
                    }
                    tr.Commit();
                }
                return n;
            }
            catch { return -1; }
        }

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

        /// <summary>Turns prepared pixels back into a PNG file body, with the map source's attribution written into the
        /// picture itself: a saved or captured map leaves the add-in as a finished picture, and the source must travel with it.</summary>
        public static byte[] EncodePng(PreparedTile tile) { return EncodePng(tile, null); }

        public static byte[] EncodePng(PreparedTile tile, string attribution)
        {
            try
            {
                using (var bmp = new Bitmap(tile.Width, tile.Height, PixelFormat.Format32bppArgb))
                {
                    var data = bmp.LockBits(new Rectangle(0, 0, tile.Width, tile.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try { System.Runtime.InteropServices.Marshal.Copy(tile.Pixels, 0, data.Scan0, tile.Pixels.Length); }
                    finally { bmp.UnlockBits(data); }
                    if (!string.IsNullOrEmpty(attribution)) DrawAttribution(bmp, attribution);
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                }
            }
            catch (Exception e) { Log.Write("Tile could not be re-encoded: " + e.Message); return null; }
        }

        /// <summary>The attribution line in the bottom-left corner of the picture, on a dark strip so it stays readable on
        /// light and dark imagery.</summary>
        static void DrawAttribution(Bitmap bmp, string text)
        {
            try
            {
                float size = Math.Max(10f, Math.Min(bmp.Width, bmp.Height) / 55f);
                using (var font = new System.Drawing.Font("Arial", size, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    var measured = g.MeasureString(text, font);
                    float w = Math.Min(bmp.Width, measured.Width + size), h = measured.Height + size * 0.4f;
                    using (var bar = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(bar, 0, bmp.Height - h, w, h);
                    using (var ink = new SolidBrush(Color.FromArgb(240, 255, 255, 255))) g.DrawString(text, font, ink, size * 0.4f, bmp.Height - h + size * 0.2f);
                }
            }
            catch (Exception e) { Log.Write("Attribution could not be drawn into the picture: " + e.Message); }
        }

        /// <summary>Erases every image this add-in placed. Safe to call when there is nothing there.</summary>
        public static void Hide(Document doc)
        {
            try
            {
                if (doc == null) return;
                var placed = Placed(doc.Database);
                if (placed.Count == 0 && _defs.Count == 0) return;
                using (Lock(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (var id in placed)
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
            finally { Placed(doc.Database).Clear(); _defs.Clear(); _mapEntity.Remove(doc.Database); }
        }

        public const string DefName = "BPLUS_LIVEMAP_IMAGE";
        public const string MapFolderName = "BPLUS_MAP";

        /// <summary>The folder the map picture is kept in: a folder called BPLUS_MAP next to the drawing, so the drawing and
        /// its map travel together and the map is still there when the drawing is opened again.</summary>
        public static string MapFolder(Document doc)
        {
            string dwg = null;
            try { dwg = doc == null ? null : doc.Database.Filename; } catch { }
            string dir = null;
            try { if (!string.IsNullOrEmpty(dwg)) dir = Path.GetDirectoryName(dwg); } catch { }
            if (string.IsNullOrEmpty(dir)) dir = Paths.Dir;   // a drawing with no name yet keeps the picture in the add-in folder until it is saved
            string folder = Path.Combine(dir, MapFolderName);
            try { Directory.CreateDirectory(folder); } catch (Exception e) { Log.Write("Map folder " + folder + ": " + e.Message); }
            return folder;
        }

        /// <summary>Places the whole view as one image on the map layer, sent to the back, and kept with the drawing.</summary>
        // The one map picture entity per drawing. It is moved and re-pointed on every redraw instead of being erased and
        // added again, so a redraw cannot leave a second picture behind and cannot flash the drawing blank.
        static readonly Dictionary<Database, ObjectId> _mapEntity = new Dictionary<Database, ObjectId>();

        public static bool ShowMap(Document doc, byte[] png, Point3d origin, Vector3d u, Vector3d v)
        {
            if (doc == null || png == null) return false;
            string folder = null, file = null;
            try
            {
                folder = MapFolder(doc);
                // A fresh file name every time: AutoCAD keeps a loaded picture's file open, so writing the same name again
                // fails with a sharing violation.
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                string name = "livemap-" + stamp + ".png";
                file = Path.Combine(folder, name);
                string relative = Path.Combine(MapFolderName, name);
                var db = doc.Database;
                ObjectId keep = ObjectId.Null;
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    ObjectId layerId = EnsureLayer(db, tr);
                    ObjectId dictId = RasterImageDef.GetImageDictionary(db);
                    if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(db);
                    var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);

                    RasterImageDef def;
                    if (dict.Contains(DefName)) def = (RasterImageDef)tr.GetObject(dict.GetAt(DefName), OpenMode.ForWrite);
                    else { def = new RasterImageDef(); dict.SetAt(DefName, def); tr.AddNewlyCreatedDBObject(def, true); }

                    RasterImage img = null;
                    ObjectId known;
                    if (_mapEntity.TryGetValue(db, out known)) { try { img = tr.GetObject(known, OpenMode.ForWrite, false) as RasterImage; } catch { img = null; } }
                    if (img == null)
                    {
                        // a picture left in the drawing by an earlier session is adopted rather than duplicated
                        foreach (ObjectId oid in btr)
                        {
                            var r = tr.GetObject(oid, OpenMode.ForRead, false) as RasterImage;
                            if (r == null || r.LayerId != layerId) continue;
                            img = (RasterImage)tr.GetObject(oid, OpenMode.ForWrite);
                            break;
                        }
                    }
                    if (img == null)
                    {
                        img = new RasterImage { ImageDefId = def.ObjectId, ShowImage = true, LayerId = layerId };
                        btr.AppendEntity(img);
                        tr.AddNewlyCreatedDBObject(img, true);
                    }
                    if (!SendToBack(tr, btr, img.ObjectId))
                    {
                        // A picture that cannot be proved to be behind the drawing would cover his work, so nothing is left in
                        // the drawing at all: failing to no map is the safe way to fail.
                        LastProblem = Ar.T("The map picture could not be put behind the drawing, so nothing was placed and your work is not covered.");
                        try { img.Erase(); } catch { }
                        try { def.Unload(true); } catch { }
                        tr.Commit();
                        return false;
                    }

                    try { def.Unload(true); } catch (Exception e) { Log.Write("Old map picture could not be unloaded: " + e.Message); }
                    File.WriteAllBytes(file, png);
                    def.SourceFileName = relative;   // a relative path keeps the drawing and its map together
                    try { def.Load(); } catch (Exception e) { Log.Write("Map picture load (relative): " + e.Message); }
                    bool loaded = false; try { loaded = def.IsLoaded; } catch { }
                    if (!loaded) { def.SourceFileName = file; try { def.Load(); } catch (Exception e) { Log.Write("Map picture load (full path): " + e.Message); } }

                    img.ImageDefId = def.ObjectId;
                    img.Orientation = new CoordinateSystem3d(origin, u, v);
                    img.LayerId = layerId;
                    img.ShowImage = true;
                    try { img.RecordGraphicsModified(true); } catch { }
                    keep = img.ObjectId;
                    _mapEntity[db] = img.ObjectId;
                    Placed(db).Clear();
                    Placed(db).Add(img.ObjectId);
                    tr.Commit();
                }
                PurgeOthers(doc, keep);
                DeleteOldPictures(folder, file);
                return true;
            }
            catch (Exception e) { Log.Write("Map picture failed (" + (file ?? "?") + "): " + e.GetType().Name + ": " + e.Message); return false; }
        }

        /// <summary>True when this drawing already holds a map picture, shown or hidden.</summary>
        public static bool HasPicture(Document doc)
        {
            try
            {
                if (doc == null) return false;
                ObjectId id;
                if (_mapEntity.TryGetValue(doc.Database, out id) && !id.IsNull)
                {
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                        tr.Commit();
                        if (img != null) return true;
                    }
                }
                return CountIn(doc) > 0;
            }
            catch { return false; }
        }

        /// <summary>Shows or hides the map picture that is already in the drawing. Nothing is downloaded and nothing is erased,
        /// so turning the map off and on again costs no data and does not move the picture.</summary>
        public static bool SetVisible(Document doc, bool visible)
        {
            try
            {
                if (doc == null) return false;
                using (Lock(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(LayerName)) return false;
                    ObjectId layerId = lt[LayerName];
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    int n = 0;
                    foreach (ObjectId id in btr)
                    {
                        var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                        if (img == null || img.LayerId != layerId) continue;
                        var w = (RasterImage)tr.GetObject(id, OpenMode.ForWrite);
                        w.ShowImage = visible;
                        // Shown again is the one moment a picture can come back in front of the drawing, so the order is put
                        // right again here; if it cannot be, the picture is left hidden rather than left on top.
                        if (visible && !SendToBack(tr, btr, id))
                        {
                            w.ShowImage = false;
                            LastProblem = Ar.T("The map picture could not be put behind the drawing, so it was left hidden instead of covering your work.");
                        }
                        try { w.RecordGraphicsModified(true); } catch { }
                        n++;
                    }
                    tr.Commit();
                    return n > 0;
                }
            }
            catch (Exception e) { Log.Write("Map picture could not be " + (visible ? "shown" : "hidden") + ": " + e.Message); return false; }
        }

        /// <summary>Erases any other map picture on the layer, so one drawing can never show two map views at once.</summary>
        static void PurgeOthers(Document doc, ObjectId keep)
        {
            try
            {
                if (doc == null || keep.IsNull) return;
                using (Lock(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(LayerName)) return;
                    ObjectId layerId = lt[LayerName];
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    var ids = new List<ObjectId>();
                    foreach (ObjectId id in btr)
                    {
                        if (id == keep) continue;
                        var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                        if (img != null && img.LayerId == layerId) ids.Add(id);
                    }
                    int n = 0;
                    foreach (var id in ids) { try { tr.GetObject(id, OpenMode.ForWrite).Erase(); n++; } catch { } }
                    tr.Commit();
                    if (n > 0) Log.Write("Removed " + n + " extra map picture(s) from layer " + LayerName + ".");
                }
            }
            catch (Exception e) { Log.Write("Extra map pictures: " + e.Message); }
        }

        /// <summary>Removes earlier map pictures from the folder, keeping the one in use. Best effort: a file AutoCAD still
        /// holds open is simply left for the next draw.</summary>
        static void DeleteOldPictures(string folder, string keep)
        {
            try
            {
                foreach (var f in Directory.GetFiles(folder, "livemap-*.png"))
                {
                    if (string.Equals(f, keep, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(f); } catch { }
                }
            }
            catch (Exception e) { Log.Write("Old map pictures could not be tidied: " + e.Message); }
        }

        public const string CaptureLayerName = "BPLUS_MAPCAPTURE";

        /// <summary>The number and file of the map just saved with Capture, so it can be named back to him.</summary>
        public static int LastCaptureNumber;
        public static string LastCaptureFile;

        /// <summary>The place of a saved map in the drawing, so it can be redrawn at a finer zoom without moving it.</summary>
        public static bool SavedMapExtent(Document doc, ObjectId id, out Point3d origin, out Vector3d u, out Vector3d v, out string why)
        {
            int pw, ph; return SavedMapExtent(doc, id, out origin, out u, out v, out why, out pw, out ph);
        }

        /// <summary>The same, and the picture's own size in pixels: that is what says how fine the saved map already is.</summary>
        public static bool SavedMapExtent(Document doc, ObjectId id, out Point3d origin, out Vector3d u, out Vector3d v, out string why, out int pxW, out int pxH)
        {
            origin = Point3d.Origin; u = Vector3d.XAxis; v = Vector3d.YAxis; why = null; pxW = 0; pxH = 0;
            try
            {
                if (doc == null || id.IsNull) { why = Ar.T("Select a saved map first, then run Raise quality again."); return false; }
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                    if (img == null) { why = Ar.T("That is not a map picture."); tr.Commit(); return false; }
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    bool live = lt.Has(LayerName) && img.LayerId == lt[LayerName];
                    tr.Commit();
                    // Any map picture in the drawing can be raised, including ones placed by earlier versions on another layer or
                    // with no saved metadata: the placement and the pixel size are all that is needed. Only the live map is not a
                    // saved map, because it is redrawn from the drawing itself.
                    if (live) { why = Ar.T("That is the live map. Choose a quality level and it is redrawn; use Capture area to keep it as a saved map."); return false; }
                    var o = img.Orientation;
                    origin = o.Origin; u = o.Xaxis; v = o.Yaxis;
                    try
                    {
                        using (var tr2 = doc.Database.TransactionManager.StartTransaction())
                        {
                            var def = tr2.GetObject(img.ImageDefId, OpenMode.ForRead, false) as RasterImageDef;
                            if (def != null) { var sz = def.Size; pxW = (int)Math.Round(sz.X); pxH = (int)Math.Round(sz.Y); }
                            tr2.Commit();
                        }
                    }
                    catch (Exception e2) { Log.Write("Saved map pixel size: " + e2.Message); }
                    return u.Length > 0 && v.Length > 0;
                }
            }
            catch (Exception e) { why = Ar.T("That saved map could not be read: ") + e.Message; return false; }
        }

        /// <summary>True when this picture was written by this version family (a capture-NN file on the saved-map layer). Pictures
        /// from earlier versions, or ones placed by hand, are still raisable, but the tool says what it will do first.</summary>
        public static bool MadeByThisVersion(Document doc, ObjectId id)
        {
            try
            {
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                    if (img == null) { tr.Commit(); return false; }
                    var def = tr.GetObject(img.ImageDefId, OpenMode.ForRead, false) as RasterImageDef;
                    string src = def == null ? null : def.SourceFileName;
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    bool onCapture = lt.Has(CaptureLayerName) && img.LayerId == lt[CaptureLayerName];
                    tr.Commit();
                    string name = src == null ? "" : Path.GetFileName(src);
                    return onCapture && name.StartsWith("capture-", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception e) { Log.Write("MadeByThisVersion: " + e.Message); return false; }
        }

        /// <summary>Puts a finer picture in place of a saved map, in the same place, and keeps its number.</summary>
        public static bool ReplaceSavedMap(Document doc, ObjectId id, byte[] png, Point3d origin, Vector3d u, Vector3d v)
        {
            try
            {
                if (doc == null || png == null) return false;
                var db = doc.Database;
                string folder = MapFolder(doc);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                string name = null, old = null;
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                    if (img == null) { LastProblem = Ar.T("That saved map is not in the drawing any more."); tr.Commit(); return false; }
                    var def = tr.GetObject(img.ImageDefId, OpenMode.ForRead, false) as RasterImageDef;
                    string src = def == null ? null : def.SourceFileName;
                    string number = "01";
                    if (!string.IsNullOrEmpty(src))
                    {
                        var baseName = Path.GetFileNameWithoutExtension(src);
                        if (baseName.StartsWith("capture-", StringComparison.OrdinalIgnoreCase) && baseName.Length >= 10) number = baseName.Substring(8, 2);
                    }
                    name = "capture-" + number + "-" + stamp + ".png";
                    old = src;
                    tr.Commit();
                }
                string file = Path.Combine(folder, name);
                File.WriteAllBytes(file, png);
                string relative = Path.Combine(MapFolderName, name);
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var img = (RasterImage)tr.GetObject(id, OpenMode.ForWrite);
                    var def = (RasterImageDef)tr.GetObject(img.ImageDefId, OpenMode.ForWrite);
                    try { def.Unload(true); } catch { }
                    def.SourceFileName = relative;
                    try { def.Load(); } catch (Exception e) { Log.Write("Finer saved map load (relative): " + e.Message); }
                    bool loaded = false; try { loaded = def.IsLoaded; } catch { }
                    if (!loaded) { def.SourceFileName = file; try { def.Load(); } catch (Exception e) { Log.Write("Finer saved map load (full path): " + e.Message); } }
                    img.Orientation = new CoordinateSystem3d(origin, u, v);
                    img.ImageDefId = def.ObjectId;
                    img.ShowImage = true;
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    if (!SendToBack(tr, btr, id))
                    {
                        LastProblem = Ar.T("The finer map could not be put behind the drawing, so the old one was kept and your work is not covered.");
                        tr.Commit();
                        try { File.Delete(file); } catch { }
                        return false;
                    }
                    try { img.RecordGraphicsModified(true); } catch { }
                    tr.Commit();
                }
                // The older, coarser file of the same saved map is no longer needed.
                try
                {
                    if (!string.IsNullOrEmpty(old))
                    {
                        string oldAbs = Path.IsPathRooted(old) ? old : Path.Combine(folder, Path.GetFileName(old));
                        if (!string.Equals(oldAbs, file, StringComparison.OrdinalIgnoreCase) && File.Exists(oldAbs)) File.Delete(oldAbs);
                    }
                }
                catch { }
                return true;
            }
            catch (Exception e) { Log.Write("Raising a saved map failed: " + e.GetType().Name + ": " + e.Message); LastProblem = e.Message; return false; }
        }

        /// <summary>Cuts the live map picture down to the part inside the picked window. The rest is kept as a numbered saved
        /// map when asked, so cutting never loses the picture he already had.</summary>
        public static bool Crop(Document doc, Point3d a, Point3d b, bool keepRest, string attribution)
        {
            try
            {
                if (doc == null) return false;
                var db = doc.Database;
                string folder = MapFolder(doc);
                ObjectId imgId = ObjectId.Null; CoordinateSystem3d orient = default(CoordinateSystem3d); string source = null;
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(LayerName)) { LastProblem = Ar.T("There is no map in this drawing to cut."); return false; }
                    ObjectId layerId = lt[LayerName];
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId oid in btr)
                    {
                        var r = tr.GetObject(oid, OpenMode.ForRead, false) as RasterImage;
                        if (r == null || r.LayerId != layerId) continue;
                        imgId = oid; orient = r.Orientation;
                        var def = tr.GetObject(r.ImageDefId, OpenMode.ForRead, false) as RasterImageDef;
                        if (def != null) source = def.SourceFileName;
                        break;
                    }
                    tr.Commit();
                }
                if (imgId.IsNull || string.IsNullOrEmpty(source)) { LastProblem = Ar.T("There is no map in this drawing to cut."); return false; }
                string abs = source;
                if (!Path.IsPathRooted(abs))
                {
                    string dwgDir = null; try { dwgDir = Path.GetDirectoryName(db.Filename); } catch { }
                    if (!string.IsNullOrEmpty(dwgDir)) abs = Path.GetFullPath(Path.Combine(dwgDir, source));
                }
                if (!File.Exists(abs)) { LastProblem = Ar.T("The map picture file is missing, so there is nothing to cut."); return false; }

                double s0, s1, t0, t1;
                if (!Core.CropMath.Window(a.X, a.Y, b.X, b.Y, orient.Origin.X, orient.Origin.Y,
                        orient.Xaxis.X, orient.Xaxis.Y, orient.Yaxis.X, orient.Yaxis.Y, out s0, out s1, out t0, out t1))
                { LastProblem = Ar.T("The window you picked is not on the map, so nothing was cut."); return false; }

                if (keepRest) KeepCurrent(doc);   // the whole picture first, so cutting can never lose it

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                string name = "livemap-crop-" + stamp + ".png";
                string file = Path.Combine(folder, name);
                string relative = Path.Combine(MapFolderName, name);
                using (var src = new Bitmap(abs))
                {
                    int x, y, cw, ch;
                    if (!Core.CropMath.Pixels(src.Width, src.Height, s0, s1, t0, t1, out x, out y, out cw, out ch))
                    { LastProblem = Ar.T("The window you picked is too small or is not on the map."); return false; }
                    using (var cut = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(cut))
                            g.DrawImage(src, new Rectangle(0, 0, cw, ch), new Rectangle(x, y, cw, ch), GraphicsUnit.Pixel);
                        // The cut picture carries the source line as well: the terms ask for it inside the picture.
                        DrawAttribution(cut, attribution);
                        cut.Save(file, ImageFormat.Png);
                    }
                }

                var u = orient.Xaxis; var v = orient.Yaxis; var o = orient.Origin;
                var newO = o + u * s0 + v * t0;
                var newU = u * (s1 - s0); var newV = v * (t1 - t0);
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var img = (RasterImage)tr.GetObject(imgId, OpenMode.ForWrite);
                    var def = (RasterImageDef)tr.GetObject(img.ImageDefId, OpenMode.ForWrite);
                    try { def.Unload(true); } catch { }
                    def.SourceFileName = relative;
                    try { def.Load(); } catch (Exception e) { Log.Write("Cut picture load (relative): " + e.Message); }
                    bool loaded = false; try { loaded = def.IsLoaded; } catch { }
                    if (!loaded) { def.SourceFileName = file; try { def.Load(); } catch (Exception e) { Log.Write("Cut picture load (full path): " + e.Message); } }
                    img.Orientation = new CoordinateSystem3d(newO, newU, newV);
                    img.ImageDefId = def.ObjectId;
                    img.ShowImage = true;
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    if (!SendToBack(tr, btr, imgId))
                    {
                        LastProblem = Ar.T("The cut map could not be put behind the drawing, so it was not kept and your work is not covered.");
                        try { img.Erase(); } catch { }
                        tr.Commit();
                        return false;
                    }
                    try { img.RecordGraphicsModified(true); } catch { }
                    _mapEntity[db] = imgId;
                    tr.Commit();
                }
                DeleteOldPictures(folder, file);
                return true;
            }
            catch (Exception e) { Log.Write("Cutting the map failed: " + e.GetType().Name + ": " + e.Message); LastProblem = e.Message; return false; }
        }

        /// <summary>Turns the map picture that is in the drawing now into a kept, numbered map beside the drawing, so the next
        /// draw can replace the live picture without losing this area. Returns the number it was kept as, or 0 when there was
        /// nothing to keep.</summary>
        public static int KeepCurrent(Document doc)
        {
            try
            {
                if (doc == null) return 0;
                string folder = MapFolder(doc);
                var db = doc.Database;
                string source = null; CoordinateSystem3d orient = default(CoordinateSystem3d);
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(LayerName)) return 0;
                    ObjectId layerId = lt[LayerName];
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    RasterImage live = null;
                    foreach (ObjectId oid in btr)
                    {
                        var r = tr.GetObject(oid, OpenMode.ForRead, false) as RasterImage;
                        if (r != null && r.LayerId == layerId) { live = r; break; }
                    }
                    if (live == null) return 0;
                    orient = live.Orientation;
                    var def = tr.GetObject(live.ImageDefId, OpenMode.ForRead, false) as RasterImageDef;
                    if (def != null) source = def.SourceFileName;
                    tr.Commit();
                }
                if (string.IsNullOrEmpty(source)) return 0;
                string abs = source;
                if (!Path.IsPathRooted(abs))
                {
                    string dwgDir = null; try { dwgDir = Path.GetDirectoryName(db.Filename); } catch { }
                    if (!string.IsNullOrEmpty(dwgDir)) abs = Path.GetFullPath(Path.Combine(dwgDir, source));
                }
                if (!File.Exists(abs)) return 0;
                int number = NextNumber(folder);
                string name = "capture-" + number.ToString("00") + ".png";
                File.Copy(abs, Path.Combine(folder, name), true);
                string relative = Path.Combine(MapFolderName, name);
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    ObjectId layerId = EnsureLayer(db, tr, CaptureLayerName, true);
                    ObjectId dictId = RasterImageDef.GetImageDictionary(db);
                    if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(db);
                    var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                    string defName = "BPLUS_MAPCAPTURE_" + number.ToString("00");
                    while (dict.Contains(defName)) { number++; defName = "BPLUS_MAPCAPTURE_" + number.ToString("00"); }
                    var cdef = new RasterImageDef { SourceFileName = relative };
                    dict.SetAt(defName, cdef);
                    tr.AddNewlyCreatedDBObject(cdef, true);
                    try { cdef.Load(); } catch (Exception e) { Log.Write("Kept map load: " + e.Message); }
                    var img = new RasterImage { ImageDefId = cdef.ObjectId, ShowImage = true, Orientation = orient, LayerId = layerId };
                    btr.AppendEntity(img);
                    tr.AddNewlyCreatedDBObject(img, true);
                    if (!SendToBack(tr, btr, img.ObjectId))
                    {
                        LastProblem = Ar.T("The saved map could not be put behind the drawing, so it was not kept and your work is not covered.");
                        try { img.Erase(); } catch { }
                        tr.Commit();
                        return 0;
                    }
                    tr.Commit();
                }
                LastCaptureNumber = number; LastCaptureFile = relative;
                return number;
            }
            catch (Exception e) { Log.Write("Keeping the current map failed: " + e.GetType().Name + ": " + e.Message); return 0; }
        }

        /// <summary>The next free saved-map number in the map folder.</summary>
        static int NextNumber(string folder)
        {
            int number = 1;
            try
            {
                foreach (var f in Directory.GetFiles(folder, "capture-*.png"))
                {
                    var nm = Path.GetFileNameWithoutExtension(f);
                    int k;
                    if (nm.StartsWith("capture-", StringComparison.OrdinalIgnoreCase) && int.TryParse(nm.Substring(8), out k) && k >= number) number = k + 1;
                }
            }
            catch { }
            return number;
        }

        /// <summary>True when the last picture could not be put behind the drawing: the caller says so out loud rather than
        /// leaving a map sitting on top of the drawing.</summary>
        public static bool DrawOrderFailed;

        /// <summary>Why the last attempt left no map in the drawing, when it could not be placed safely.</summary>
        public static string LastProblem;

        /// <summary>Set when draw-order sorting had to be turned on so the picture could stay behind the drawing.</summary>
        public static bool OrderWasRepaired;

        /// <summary>Fixes the map view in the drawing for good: its own picture beside the drawing, on a layer that plots, and
        /// nothing here removes it. It opens without internet because the picture is a file next to the drawing.</summary>
        public static bool AddCapture(Document doc, byte[] png, Point3d origin, Vector3d u, Vector3d v)
        {
            if (doc == null || png == null) return false;
            try
            {
                string folder = MapFolder(doc);
                // One saved map per area, numbered, so a new area never takes the place of an older one.
                int number = NextNumber(folder);
                string name = "capture-" + number.ToString("00") + ".png";
                File.WriteAllBytes(Path.Combine(folder, name), png);
                string relative = Path.Combine(MapFolderName, name);
                LastCaptureNumber = number; LastCaptureFile = relative;
                var db = doc.Database;
                using (Lock(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    ObjectId layerId = EnsureLayer(db, tr, CaptureLayerName, true);
                    ObjectId dictId = RasterImageDef.GetImageDictionary(db);
                    if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(db);
                    var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                    string defName = "BPLUS_MAPCAPTURE_" + number.ToString("00");
                    while (dict.Contains(defName)) { number++; defName = "BPLUS_MAPCAPTURE_" + number.ToString("00"); }
                    var def = new RasterImageDef { SourceFileName = relative };
                    dict.SetAt(defName, def);
                    tr.AddNewlyCreatedDBObject(def, true);
                    try { def.Load(); } catch (Exception e) { Log.Write("Capture load (relative): " + e.Message); }
                    bool loaded = false; try { loaded = def.IsLoaded; } catch { }
                    if (!loaded) { def.SourceFileName = Path.Combine(folder, name); try { def.Load(); } catch (Exception e) { Log.Write("Capture load (full path): " + e.Message); } }
                    var img = new RasterImage { ImageDefId = def.ObjectId, ShowImage = true, Orientation = new CoordinateSystem3d(origin, u, v), LayerId = layerId };
                    btr.AppendEntity(img);
                    tr.AddNewlyCreatedDBObject(img, true);
                    if (!SendToBack(tr, btr, img.ObjectId))
                    {
                        LastProblem = Ar.T("The saved map could not be put behind the drawing, so it was not kept and your work is not covered.");
                        try { img.Erase(); } catch { }
                        tr.Commit();
                        return false;
                    }
                    tr.Commit();   // deliberately not tracked: turning the live map off must not remove a capture
                }
                return true;
            }
            catch (Exception e) { Log.Write("Map capture failed: " + e.GetType().Name + ": " + e.Message); return false; }
        }

        /// <summary>Erases every live-map picture on the map layer, whoever placed it: a picture left by an earlier session, by
        /// another drawing's update, or by a build that failed halfway. Only captures (their own layer) are kept.</summary>
        static void PurgeMapLayer(Document doc)
        {
            try
            {
                if (doc == null) return;
                using (Lock(doc))
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(doc.Database.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(LayerName)) return;
                    ObjectId layerId = lt[LayerName];
                    var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    var ids = new List<ObjectId>();
                    foreach (ObjectId id in btr)
                    {
                        var img = tr.GetObject(id, OpenMode.ForRead, false) as RasterImage;
                        if (img != null && img.LayerId == layerId) ids.Add(id);
                    }
                    int n = 0;
                    foreach (var id in ids) { try { tr.GetObject(id, OpenMode.ForWrite).Erase(); n++; } catch { } }
                    tr.Commit();
                    if (n > 0) Log.Write("Removed " + n + " earlier map picture(s) from layer " + LayerName + " before drawing a new one.");
                }
            }
            catch (Exception e) { Log.Write("Earlier map pictures: " + e.Message); }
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
                    Placed(db).Add(img.ObjectId); _defs.Add(def.ObjectId);
                    tr.Commit();
                }
                return true;
            }
            catch (Exception e) { Log.Write("Test card image failed: " + e.Message); return false; }
        }

        /// <summary>Puts the map picture under everything in the drawing: no line, point or label is ever hidden by it.</summary>
        static bool SendToBack(Transaction tr, BlockTableRecord btr, ObjectId id)
        {
            try
            {
                // Draw order is only obeyed while AutoCAD sorts entities for display and regen. With SORTENTS off (a drawing or
                // a profile can carry that setting) the draw order table is ignored and a picture "sent to the back" is still
                // drawn over every line: that is the one case where moving the picture cannot work, so the setting is fixed.
                try
                {
                    long se = Convert.ToInt64(AcApp.GetSystemVariable("SORTENTS"));
                    if ((se & 4) == 0 || (se & 16) == 0)
                    {
                        AcApp.SetSystemVariable("SORTENTS", 127);
                        OrderWasRepaired = true;
                        Log.Write("Draw order sorting was off (SORTENTS=" + se + "); it was set to 127 so the map picture stays behind the drawing.");
                    }
                }
                catch (Exception e) { Log.Write("SORTENTS check: " + e.Message); }
                var dto = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                var ids = new ObjectIdCollection(); ids.Add(id);
                dto.MoveToBottom(ids);
                return true;
            }
            catch (Exception e) { Log.Write("The map picture could not be put behind the drawing: " + e.GetType().Name + ": " + e.Message); return false; }
        }

        /// <summary>Locks the drawing unless it is already locked: the save event runs inside the save's own lock.</summary>
        static IDisposable Lock(Document doc)
        {
            try { if (doc.LockMode() != DocumentLockMode.NotLocked) return null; } catch { }
            return doc.LockDocument();
        }

        static ObjectId EnsureLayer(Database db, Transaction tr) { return EnsureLayer(db, tr, LayerName, false); }

        /// <summary>The map layer does not plot; the capture layer does, so a captured map comes out in the print.</summary>
        static ObjectId EnsureLayer(Database db, Transaction tr, string name, bool plottable)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name))
            {
                var existing = lt[name];
                if (plottable)
                {
                    // A saved map has to come out in the plot, even in a drawing where an older build left the layer non-plotting.
                    try
                    {
                        var l = (LayerTableRecord)tr.GetObject(existing, OpenMode.ForRead);
                        if (!l.IsPlottable) { l.UpgradeOpen(); l.IsPlottable = true; Log.Write("Layer " + name + " was set not to plot; it plots now, so saved maps print."); }
                    }
                    catch (Exception e) { Log.Write("Layer " + name + " plot flag: " + e.Message); }
                }
                return existing;
            }
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord { Name = name, Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 8) };
            try { ltr.IsPlottable = plottable; } catch { }
            var id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
            return id;
        }
    }
}
