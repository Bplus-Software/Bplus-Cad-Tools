using System;
using System.Collections.Generic;
using BPlus.LiveMap.Core;
using Xunit;

namespace Core.Tests
{
    /// <summary>The composed picture the drawing is handed instead of one image per tile: tiles land at their exact pixel
    /// offsets with no seam, a missing tile stays transparent, and nothing is written outside the picture.</summary>
    public class TileCompositeTests
    {
        static byte[] Solid(int w, int h, byte b)
        {
            var a = new byte[w * h * 4];
            for (int i = 0; i < a.Length; i += 4) { a[i] = b; a[i + 1] = b; a[i + 2] = b; a[i + 3] = 255; }
            return a;
        }
        static int Pixel(byte[] img, int w, int x, int y) { return img[(y * w + x) * 4]; }

        [Fact]
        public void TwoByTwoTilesFillThePictureEdgeToEdge()
        {
            var patches = new List<TilePatch>
            {
                new TilePatch { Dx = 0,   Dy = 0,   Pixels = Solid(4, 4, 10), Width = 4, Height = 4 },
                new TilePatch { Dx = 4,   Dy = 0,   Pixels = Solid(4, 4, 20), Width = 4, Height = 4 },
                new TilePatch { Dx = 0,   Dy = 4,   Pixels = Solid(4, 4, 30), Width = 4, Height = 4 },
                new TilePatch { Dx = 4,   Dy = 4,   Pixels = Solid(4, 4, 40), Width = 4, Height = 4 },
            };
            var img = TileComposite.Compose(8, 8, patches);
            Assert.Equal(8 * 8 * 4, img.Length);
            Assert.Equal(10, Pixel(img, 8, 0, 0));
            Assert.Equal(10, Pixel(img, 8, 3, 3));
            Assert.Equal(20, Pixel(img, 8, 4, 0));
            Assert.Equal(30, Pixel(img, 8, 0, 7));
            Assert.Equal(40, Pixel(img, 8, 7, 7));
            // no transparent pixel anywhere: the four tiles cover the picture exactly
            for (int i = 3; i < img.Length; i += 4) Assert.Equal(255, img[i]);
        }

        [Fact]
        public void AMissingTileStaysTransparent()
        {
            var img = TileComposite.Compose(8, 4, new List<TilePatch> { new TilePatch { Dx = 0, Dy = 0, Pixels = Solid(4, 4, 99), Width = 4, Height = 4 } });
            Assert.Equal(99, Pixel(img, 8, 3, 3));
            Assert.Equal(0, img[(3 * 8 + 4) * 4 + 3]);
            Assert.Equal(0, img[(3 * 8 + 7) * 4 + 3]);
        }

        [Fact]
        public void APatchHangingOverTheEdgeIsClipped()
        {
            var img = TileComposite.Compose(4, 4, new List<TilePatch> { new TilePatch { Dx = -2, Dy = 2, Pixels = Solid(4, 4, 77), Width = 4, Height = 4 } });
            Assert.Equal(77, Pixel(img, 4, 0, 3));
            Assert.Equal(77, Pixel(img, 4, 1, 2));
            Assert.Equal(0, img[(1 * 4 + 1) * 4 + 3]);   // above the patch's rows
            Assert.Equal(0, img[(3 * 4 + 2) * 4 + 3]);   // right of the patch's columns
        }

        [Fact]
        public void AWholePictureFlipsWithoutMovingItsRows()
        {
            var src = new byte[] { 1, 1, 1, 255, 2, 2, 2, 255, 3, 3, 3, 255, 4, 4, 4, 255 };   // 2 x 2, row 0 then row 1
            var flip = TilePixels.FlipRows(src, 2, 2);
            Assert.Equal(new byte[] { 3, 3, 3, 255, 4, 4, 4, 255, 1, 1, 1, 255, 2, 2, 2, 255 }, flip);
            Assert.Equal(src, TilePixels.FlipRows(flip, 2, 2));
            Assert.Null(TilePixels.FlipRows(null, 2, 2));
            Assert.Null(TilePixels.FlipRows(new byte[4], 0, 2));
            Assert.Null(TilePixels.FlipRows(new byte[4], 2, 2));
        }

        [Fact]
        public void ABadPatchOrSizeIsIgnoredRatherThanThrown()
        {
            Assert.Null(TileComposite.Compose(0, 4, null));
            Assert.Null(TileComposite.Compose(-8, 4, null));
            Assert.Null(TileComposite.Compose(9000, 4, null));
            var img = TileComposite.Compose(2, 2, new List<TilePatch> { null, new TilePatch { Width = 0, Height = 0, Pixels = new byte[4] }, new TilePatch { Dx = 0, Dy = 0, Width = 4, Height = 4, Pixels = new byte[8] } });
            Assert.Equal(2 * 2 * 4, img.Length);
            for (int i = 3; i < img.Length; i += 4) Assert.Equal(0, img[i]);
            Assert.NotNull(TileComposite.Compose(2, 2, null));
        }
    }
}
