using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcPoly = Autodesk.AutoCAD.DatabaseServices.Polyline;

namespace BPlus.LiveMap
{
    public partial class Commands
    {
        // ---------- BPOFFSET ----------
        static bool IsLeft(Curve src, Curve off)
        {
            // true when the offset curve lies to the left of the source (looking along the source direction)
            Point3d p = off.GetPointAtParameter(off.StartParam); Point3d c = src.GetClosestPointTo(p, false);
            Vector3d t = src.GetFirstDerivative(c); return t.X * (p.Y - c.Y) - t.Y * (p.X - c.X) > 0;
        }

        static void VertexPoints(Transaction tr, Curve c, List<Point3d> pts)
        {
            var pl = c as AcPoly; var p2 = c as Polyline2d;
            if (pl != null) { for (int i = 0; i < pl.NumberOfVertices; i++) pts.Add(pl.GetPoint3dAt(i)); }
            else if (p2 != null) { foreach (ObjectId v in p2) { var pv = (Vertex2d)tr.GetObject(v, OpenMode.ForRead); if (pv.VertexType != Vertex2dType.SplineControlVertex) pts.Add(pv.Position); } }
            else if (c is Circle) { }
            else if (!c.Closed) { pts.Add(c.StartPoint); pts.Add(c.EndPoint); }
        }

        [CommandMethod("BPOFFSET", CommandFlags.UsePickSet)]
        public static void OffsetShapes()
        {
            Guard("BPOFFSET", () =>
            {
                var doc = Doc; var ed = doc.Editor; var db = doc.Database;
                var psr = Sel.Get(ed, new PromptSelectionOptions { MessageForAdding = Ar.T("\nSelect shapes to offset") }, "LWPOLYLINE,POLYLINE,LINE,ARC,CIRCLE,ELLIPSE,SPLINE");
                if (psr.Status != PromptStatus.OK) return;
                var ids = psr.Value.GetObjectIds();
                var ch = OffsetUi.Show(ids.Length); if (ch == null) return;
                int shapesDone = 0, skipped = 0, retained = 0, curves = 0, points = 0, noPts = 0;
                using (doc.LockDocument())
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                    ObjectId layO = ch.OwnLayer ? SurveyCad.EnsureLayer(tr, db, "BP-OFFSET", 4) : ObjectId.Null;
                    ObjectId layP = ch.Vertices ? SurveyCad.EnsureLayer(tr, db, "BP-OFFSET-PT", 2) : ObjectId.Null;
                    var sides = ch.Side == 2 ? new[] { true, false } : new[] { ch.Side == 0 };
                    foreach (var id in ids)
                    {
                        var src = tr.GetObject(id, OpenMode.ForRead) as Curve; if (src == null) { skipped++; continue; }
                        int made = 0, completed = 0;
                        foreach (bool left in sides)
                            for (int k = 1; k <= ch.Copies; k++)
                            {
                                DBObjectCollection res = null; double d = ch.Dist * k;
                                try
                                {
                                    res = src.GetOffsetCurves(d);
                                    if (res.Count == 0 || IsLeft(src, (Curve)res[0]) != left) { foreach (DBObject o in res) o.Dispose(); res = src.GetOffsetCurves(-d); }
                                    if (res.Count > 0 && IsLeft(src, (Curve)res[0]) != left) { foreach (DBObject o in res) o.Dispose(); res = null; }
                                }
                                catch { res = null; }
                                if (res == null || res.Count == 0) continue;
                                int before = made;
                                foreach (DBObject o in res)
                                {
                                    var c = o as Curve; if (c == null) { o.Dispose(); continue; }
                                    if (!layO.IsNull) c.LayerId = layO;
                                    ms.AppendEntity(c); tr.AddNewlyCreatedDBObject(c, true); made++; curves++;
                                    if (ch.Vertices)
                                    {
                                        var pts = new List<Point3d>(); VertexPoints(tr, c, pts);
                                        SurveyCad.PointStyle(false); foreach (var p in pts) { var pt = new DBPoint(p) { LayerId = layP }; ms.AppendEntity(pt); tr.AddNewlyCreatedDBObject(pt, true); points++; }
                                        if (pts.Count == 0) noPts++;
                                    }
                                }
                                if (made > before) completed++;
                            }
                        if (made == 0) { skipped++; continue; }
                        shapesDone++;
                        if (!ch.KeepOriginal && completed == sides.Length * ch.Copies) { src.UpgradeOpen(); src.Erase(); }
                        else if (!ch.KeepOriginal) retained++;
                    }
                    tr.Commit();
                }
                ed.WriteMessage(Ar.T("\n[B+] Offset: ") + shapesDone + Ar.T(" shape(s), ") + curves + Ar.T(" new curve(s)") + (ch.Vertices ? Ar.T(", ") + points + Ar.T(" point(s) on BP-OFFSET-PT") : "") + (skipped > 0 ? Ar.T(". Skipped (could not offset): ") + skipped : "") + (retained > 0 ? Ar.T(". Originals kept because not every requested offset was made: ") + retained : "") + (noPts > 0 ? Ar.T(". Circles have no vertices, so no points.") : "") + Ar.T(". One UNDO removes the result. Not tested in real AutoCAD yet: check the result before relying on it.") + "\n");
            });
        }
    }
}
