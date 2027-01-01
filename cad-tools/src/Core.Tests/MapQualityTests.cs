using System;
using BPlus.LiveMap.Core;
using Xunit;

public class MapQualityTests
{
    // His drawing's point, E 531714 N 2369476 in UTM 37N.
    const double Lat = 21.427352, Lon = 39.30603;

    static double Mpp(double groundMetres, double screenPixels) { return groundMetres / screenPixels; }

    [Fact]
    public void EachSettingPlansItsOwnZoomForTheSameView()
    {
        // An 800 m view on a 900 px screen, which is what Raise quality used to plan from.
        double mpp = Mpp(800, 900);
        Assert.Equal(16, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.Low, 0));
        Assert.Equal(17, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.Normal, 0));
        Assert.Equal(18, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.High, 0));
        Assert.Equal(19, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.VeryHigh, 0));
    }

    [Fact]
    public void ASmallerViewCanStillReachTheTopZoom()
    {
        // Zoomed in on 150 m over 900 px: Normal already reaches 19, and nothing goes past the source's top.
        double mpp = Mpp(150, 900);
        Assert.Equal(19, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.Normal, 0));
        Assert.Equal(19, MapQuality.ZoomFor(mpp, Lat, 19, MapQuality.VeryHigh, 0));
    }

    [Fact]
    public void HigherSettingsAllowMoreTilesAndPlanMoreOfThem()
    {
        Assert.Equal(48, MapQuality.TileBudget(MapQuality.Low, 0));
        Assert.Equal(96, MapQuality.TileBudget(MapQuality.Normal, 0));
        Assert.Equal(200, MapQuality.TileBudget(MapQuality.High, 0));
        Assert.Equal(400, MapQuality.TileBudget(MapQuality.VeryHigh, 0));

        // The same 800 m box around his point, planned at each setting: a higher setting must ask for a finer zoom and a bigger
        // picture, which is more tiles, which is what makes the first draw sharp instead of needing Raise quality afterwards.
        double dLat = 400.0 / 111320.0, dLon = 400.0 / (111320.0 * Math.Cos(Lat * Math.PI / 180));
        int lastZoom = 0, lastTiles = 0;
        foreach (int q in new[] { MapQuality.Low, MapQuality.Normal, MapQuality.High })
        {
            int z = MapQuality.ZoomFor(Mpp(800, 900), Lat, 19, q, 0);
            int budget = MapQuality.TileBudget(q, 0);
            var tiles = Mercator.Cover(Lon - dLon, Lat - dLat, Lon + dLon, Lat + dLat, ref z, budget);
            Assert.Equal(MapQuality.ZoomFor(Mpp(800, 900), Lat, 19, q, 0), z);   // the budget does not pull it back down
            Assert.True(z > lastZoom, "quality " + q + " planned zoom " + z + ", not finer than " + lastZoom);
            Assert.True(tiles.Count > lastTiles, "quality " + q + " planned " + tiles.Count + " tiles, not more than " + lastTiles);
            Assert.True(tiles.Count <= budget);
            lastZoom = z; lastTiles = tiles.Count;
        }
        Assert.Equal(18, lastZoom);
        Assert.True(lastTiles > 9, "High should need more than the nine tiles Normal asks for, got " + lastTiles);
    }
}
