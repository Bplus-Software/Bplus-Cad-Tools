using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;

namespace BPlus.LiveMap
{
    /// <summary>One decoded tile placed in drawing coordinates. Owns its unmanaged pixel buffer.</summary>
    sealed class PlacedTile : IDisposable
    {
        public ImageBGRA32 Image; public Point3d Origin; public Vector3d U, V; IntPtr _buf;
        public static PlacedTile From(byte[] encoded, Point3d origin, Vector3d u, Vector3d v, int opacityPercent, bool flipRows)
        { return From(encoded, null, origin, u, v, opacityPercent, flipRows); }

        /// <summary>An overlay (Esri's labels over imagery) is drawn on top of the tile before it is handed to AutoCAD.</summary>
        public static PlacedTile From(byte[] encoded, byte[] overlay, Point3d origin, Vector3d u, Vector3d v, int opacityPercent, bool flipRows)
        {
            using (var ms = new MemoryStream(encoded))
            using (var src = new Bitmap(ms))
            using (var composed = overlay == null ? null : new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
            {
                if (overlay != null)
                {
                    using (var g = Graphics.FromImage(composed)) { g.DrawImage(src, 0, 0, src.Width, src.Height); using (var oms = new MemoryStream(overlay)) using (var ov = new Bitmap(oms)) g.DrawImage(ov, 0, 0, src.Width, src.Height); }
                }
                var bmp = overlay == null ? src : composed;
                int w = bmp.Width, h = bmp.Height;
                var rect = new Rectangle(0, 0, w, h);
                var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                IntPtr buf = Marshal.AllocHGlobal(w * h * 4);
                try
                {
                    byte alpha = (byte)Math.Max(1, Math.Min(255, opacityPercent * 255 / 100));
                    var row = new byte[w * 4];
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, w * 4);
                        if (alpha != 255) for (int i = 3; i < row.Length; i += 4) row[i] = (byte)(row[i] * alpha / 255);
                        int dstRow = flipRows ? (h - 1 - y) : y;
                        Marshal.Copy(row, 0, IntPtr.Add(buf, dstRow * w * 4), w * 4);
                    }
                }
                finally { bmp.UnlockBits(data); }
                return new PlacedTile { Image = new ImageBGRA32((uint)w, (uint)h, buf), Origin = origin, U = u, V = v, _buf = buf };
            }
        }
        public void Dispose() { if (_buf != IntPtr.Zero) { Marshal.FreeHGlobal(_buf); _buf = IntPtr.Zero; } }
    }

    /// <summary>Temporary graphic (never stored in the drawing): tiles plus the Google attribution text.</summary>
    /// <summary>A custom transient must derive from EditorInput.Transient, which is the class AutoCAD provides for this;
    /// GraphicsInterface.Drawable itself has no usable constructor and constructing it with a null pointer throws.</summary>
    sealed class MapDrawable : Autodesk.AutoCAD.EditorInput.Transient
    {
        public MapDrawable() { }
        public List<PlacedTile> Tiles = new List<PlacedTile>();
        public string Attribution = ""; public Point3d AttrPos; public double AttrHeight = 1; public Vector3d AttrDir = Vector3d.XAxis;

        static bool Ok(Point3d p) { return !(double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y) || Math.Abs(p.X) > 1e12 || Math.Abs(p.Y) > 1e12); }
        static bool Ok(Vector3d v) { return !(double.IsNaN(v.X) || double.IsNaN(v.Y) || double.IsInfinity(v.X) || double.IsInfinity(v.Y)); }

        protected override int SubSetAttributes(DrawableTraits traits) { return (int)DrawableAttributes.None; }

        protected override bool SubWorldDraw(WorldDraw wd)
        {
            try
            {
                var geo = wd.Geometry;
                foreach (var t in Tiles.ToArray())
                {
                    if (t == null || !Ok(t.Origin) || !Ok(t.U) || !Ok(t.V) || t.U.Length < 1e-9 || t.V.Length < 1e-9) continue;
                    geo.Image(t.Image, t.Origin, t.U, t.V, TransparencyMode.Transparency8Bit);
                }
                if (!string.IsNullOrEmpty(Attribution) && Ok(AttrPos) && AttrHeight > 0 && !double.IsNaN(AttrHeight))
                    geo.Text(AttrPos, Vector3d.ZAxis, AttrDir, AttrHeight, 1.0, 0.0, Attribution);
            }
            catch { }
            return true;
        }

        protected override void SubViewportDraw(ViewportDraw vd) { }
    }
}
