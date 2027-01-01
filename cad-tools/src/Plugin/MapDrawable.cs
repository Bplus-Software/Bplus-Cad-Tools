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
    /// <summary>A tile decoded into the exact bytes AutoCAD is handed, with no graphics object yet: this part can run on a
    /// background thread, so a redraw never freezes the drawing while a JPEG is decoded.</summary>
    sealed class PreparedTile
    {
        public byte[] Pixels; public int Width, Height;
    }

    /// <summary>One decoded tile placed in drawing coordinates. Owns its unmanaged pixel buffer.</summary>
    sealed class PlacedTile : IDisposable
    {
        public ImageBGRA32 Image; public Point3d Origin; public Vector3d U, V; IntPtr _buf;

        /// <summary>Decodes the tile (and draws the labels overlay on it when there is one) into BGRA bytes.
        /// Safe on any thread: no AutoCAD graphics object is created here.</summary>
        public static PreparedTile Prepare(byte[] encoded, byte[] overlay, int opacityPercent, bool flipRows)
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
                // The static basemap tiles service answers with 512-pixel tiles; the picture is composed on a 256-pixel grid,
                // so anything that is not 256 is scaled to it instead of spilling over the neighbouring tiles.
                if (bmp.Width != Core.TileComposite.TilePixels || bmp.Height != Core.TileComposite.TilePixels)
                {
                    var scaled = new Bitmap(Core.TileComposite.TilePixels, Core.TileComposite.TilePixels, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(bmp, 0, 0, scaled.Width, scaled.Height);
                    }
                    if (overlay != null) composed.Dispose(); else src.Dispose();
                    bmp = scaled;
                }
                int w = bmp.Width, h = bmp.Height;
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] pixels = new byte[w * h * 4];
                try
                {
                    var row = new byte[w * 4];
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, w * 4);
                        Buffer.BlockCopy(row, 0, pixels, y * w * 4, w * 4);
                    }
                }
                finally { bmp.UnlockBits(data); }
                return new PreparedTile { Pixels = Core.TilePixels.Prepare(pixels, w, h, opacityPercent, flipRows), Width = w, Height = h };
            }
        }

        /// <summary>Hands prepared pixels to AutoCAD. Must run on the drawing's own thread.</summary>
        public static PlacedTile FromPrepared(PreparedTile tile, Point3d origin, Vector3d u, Vector3d v)
        {
            IntPtr buf = Marshal.AllocHGlobal(tile.Pixels.Length);
            Marshal.Copy(tile.Pixels, 0, buf, tile.Pixels.Length);
            return new PlacedTile { Image = new ImageBGRA32((uint)tile.Width, (uint)tile.Height, buf), Origin = origin, U = u, V = v, _buf = buf };
        }

        public static PlacedTile From(byte[] encoded, Point3d origin, Vector3d u, Vector3d v, int opacityPercent, bool flipRows)
        { return From(encoded, null, origin, u, v, opacityPercent, flipRows); }

        public static PlacedTile From(byte[] encoded, byte[] overlay, Point3d origin, Vector3d u, Vector3d v, int opacityPercent, bool flipRows)
        {
            return FromPrepared(Prepare(encoded, overlay, opacityPercent, flipRows), origin, u, v);
        }

        public void Dispose()
        {
            if (Image != null) { try { Image.Dispose(); } catch { } Image = null; }
            if (_buf != IntPtr.Zero) { Marshal.FreeHGlobal(_buf); _buf = IntPtr.Zero; }
        }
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
