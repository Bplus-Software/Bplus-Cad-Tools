using System;
using System.Collections.Generic;

namespace BPlus.LiveMap.Core
{
    /// <summary>One decoded tile and where its pixels go inside the composed image. The caller decides which end of the
    /// composed image row 0 is; every patch uses the same convention as the tile it came from.</summary>
    public sealed class TilePatch
    {
        public int Dx, Dy; public byte[] Pixels; public int Width, Height;
    }

    /// <summary>Joins the tiles of one view into a single picture. The drawing then gets one image with no seams between
    /// tiles: a row of tiles that is one pixel out of place can no longer show up as a band.</summary>
    public static class TileComposite
    {
        public const int TilePixels = 256;

        /// <summary>Pastes each patch into a transparent image of the given pixel size. A place with no tile stays fully
        /// transparent, so the drawing shows through it. Returns null when the size cannot be a picture.</summary>
        public static byte[] Compose(int width, int height, IEnumerable<TilePatch> patches)
        {
            if (width <= 0 || height <= 0 || width > 8192 || height > 8192) return null;
            int stride = width * 4;
            byte[] buf;
            try { buf = new byte[stride * height]; } catch (OutOfMemoryException) { return null; }
            if (patches == null) return buf;
            foreach (var p in patches)
            {
                if (p == null || p.Pixels == null || p.Width <= 0 || p.Height <= 0) continue;
                int pstride = p.Width * 4;
                if (p.Pixels.Length < pstride * p.Height) continue;
                for (int r = 0; r < p.Height; r++)
                {
                    int dy = p.Dy + r;
                    if (dy < 0 || dy >= height) continue;
                    int skip = p.Dx < 0 ? -p.Dx : 0;
                    int dst = p.Dx < 0 ? 0 : p.Dx;
                    int cols = p.Width - skip;
                    if (dst + cols > width) cols = width - dst;
                    if (cols <= 0) continue;
                    Buffer.BlockCopy(p.Pixels, r * pstride + skip * 4, buf, dy * stride + dst * 4, cols * 4);
                }
            }
            return buf;
        }
    }
}
