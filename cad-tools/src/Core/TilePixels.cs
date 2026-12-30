using System;

namespace BPlus.LiveMap.Core
{
    /// <summary>The pixel step between a decoded tile and the buffer AutoCAD is handed: optional row flip (the graphics system
    /// reads the first row as the bottom) and the map opacity. Kept out of the drawing code so it can be tested on its own.</summary>
    public static class TilePixels
    {
        /// <summary>Copies 32-bit BGRA pixels into a new buffer, flipping the rows and scaling the alpha when asked.
        /// Returns null when the input is not a whole number of pixels.</summary>
        public static byte[] Prepare(byte[] bgra, int width, int height, int opacityPercent, bool flipRows)
        {
            if (bgra == null || width <= 0 || height <= 0) return null;
            int stride = width * 4;
            if (bgra.Length < stride * height) return null;
            var outBuf = new byte[stride * height];
            int alpha = Math.Max(1, Math.Min(255, opacityPercent * 255 / 100));
            for (int y = 0; y < height; y++)
            {
                int src = y * stride;
                int dst = (flipRows ? height - 1 - y : y) * stride;
                if (alpha == 255) Buffer.BlockCopy(bgra, src, outBuf, dst, stride);
                else
                {
                    for (int i = 0; i < stride; i += 4)
                    {
                        outBuf[dst + i] = bgra[src + i];
                        outBuf[dst + i + 1] = bgra[src + i + 1];
                        outBuf[dst + i + 2] = bgra[src + i + 2];
                        outBuf[dst + i + 3] = (byte)(bgra[src + i + 3] * alpha / 255);
                    }
                }
            }
            return outBuf;
        }

        /// <summary>Returns the same picture with its rows reversed. Used for the on-screen graphic, which reads the first row
        /// as the bottom; the picture written to a file is already the right way up and must not be flipped.</summary>
        public static byte[] FlipRows(byte[] bgra, int width, int height)
        {
            if (bgra == null || width <= 0 || height <= 0) return null;
            int stride = width * 4;
            if (bgra.Length < stride * height) return null;
            var outBuf = new byte[stride * height];
            for (int y = 0; y < height; y++) Buffer.BlockCopy(bgra, y * stride, outBuf, (height - 1 - y) * stride, stride);
            return outBuf;
        }
    }
}
