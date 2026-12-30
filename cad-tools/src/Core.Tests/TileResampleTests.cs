using System;
using BPlus.LiveMap.Core;
using Xunit;

namespace Core.Tests
{
    /// <summary>A coarser tile standing in for a finer one: each quarter of the coarse picture fills the finer tile, so a zoom
    /// can show something immediately without downloading anything.</summary>
    public class TileResampleTests
    {
        static byte[] Solid(int w, int h, byte b)
        {
            var a = new byte[w * h * 4];
            for (int i = 0; i < a.Length; i += 4) { a[i] = b; a[i + 1] = b; a[i + 2] = b; a[i + 3] = 255; }
            return a;
        }
        static byte[] Quadrants(int w, int h)
        {
            var a = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int q = (y < h / 2 ? 0 : 2) + (x < w / 2 ? 0 : 1);
                    int i = (y * w + x) * 4;
                    a[i] = (byte)(10 * (q + 1)); a[i + 1] = (byte)(10 * (q + 1)); a[i + 2] = (byte)(10 * (q + 1)); a[i + 3] = 255;
                }
            return a;
        }

        [Fact]
        public void EachQuarterComesOutWhole()
        {
            var src = Quadrants(4, 4);
            for (int q = 0; q < 4; q++)
            {
                var t = TileResample.Quadrant(src, 4, 4, q, 2, 2);
                Assert.Equal(2 * 2 * 4, t.Length);
                for (int i = 0; i < t.Length; i += 4) Assert.Equal(10 * (q + 1), t[i]);
            }
        }

        [Fact]
        public void TheStretchKeepsEveryPixelOpaque()
        {
            var t = TileResample.Quadrant(Solid(8, 8, 99), 8, 8, 3, 5, 5);
            for (int i = 3; i < t.Length; i += 4) Assert.Equal(255, t[i]);
            Assert.Equal(99, t[0]);
        }

        [Fact]
        public void UnusableInputIsRefused()
        {
            Assert.Null(TileResample.Quadrant(null, 4, 4, 0, 2, 2));
            Assert.Null(TileResample.Quadrant(new byte[8], 1, 1, 0, 2, 2));
            Assert.Null(TileResample.Quadrant(new byte[64], 4, 4, 0, 0, 2));
            Assert.Null(TileResample.Quadrant(new byte[16], 4, 4, 0, 2, 2));   // too short for 4 x 4 pixels
        }

        [Fact]
        public void TheParentAndItsQuarterAreFoundFromTheTileNumber()
        {
            Assert.Equal(new TileId(16, 41264, 28122), TileKeys.Parent(new TileId(17, 82529, 56244)));
            Assert.Equal(0, TileKeys.Quadrant(new TileId(17, 82528, 56244)));
            Assert.Equal(1, TileKeys.Quadrant(new TileId(17, 82529, 56244)));
            Assert.Equal(2, TileKeys.Quadrant(new TileId(17, 82528, 56245)));
            Assert.Equal(3, TileKeys.Quadrant(new TileId(17, 82529, 56245)));
        }
    }
}
