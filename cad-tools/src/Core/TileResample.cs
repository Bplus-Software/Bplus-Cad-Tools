using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>Takes a quarter of a coarser tile and stretches it to a full tile. Used when the view needs a tile that has not
    /// been fetched yet: the coarser tile already in hand is shown straight away instead of downloading the finer one, which
    /// is what keeps a zoom from costing a full new set of pictures.</summary>
    public static class TileResample
    {
        /// <summary>Nearest-neighbour stretch of one quarter of a BGRA picture. Returns null on input that cannot be used.</summary>
        public static byte[] Quadrant(byte[] bgra, int width, int height, int quadrant, int outWidth, int outHeight)
        {
            if (bgra == null || width < 2 || height < 2 || outWidth <= 0 || outHeight <= 0) return null;
            int stride = width * 4;
            if (bgra.Length < stride * height) return null;
            int qw = width / 2, qh = height / 2;
            int x0 = (quadrant & 1) == 0 ? 0 : qw;                 // bit 0: east half
            int y0 = (quadrant & 2) == 0 ? 0 : qh;                 // bit 1: south half
            var outBuf = new byte[outWidth * outHeight * 4];
            for (int y = 0; y < outHeight; y++)
            {
                int sy = y0 + Math.Min(qh - 1, y * qh / outHeight);
                int srow = sy * stride;
                int drow = y * outWidth * 4;
                for (int x = 0; x < outWidth; x++)
                {
                    int sx = x0 + Math.Min(qw - 1, x * qw / outWidth);
                    int s = srow + sx * 4, d = drow + x * 4;
                    outBuf[d] = bgra[s]; outBuf[d + 1] = bgra[s + 1]; outBuf[d + 2] = bgra[s + 2]; outBuf[d + 3] = bgra[s + 3];
                }
            }
            return outBuf;
        }
    }
}
