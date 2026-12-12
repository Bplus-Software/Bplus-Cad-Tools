using System;
using System.IO;
using System.Linq;
using BPlus.LiveMap.Core;
using BPlus.LiveMap.Setup;
using Xunit;

public class ReviewTests
{
    [Fact] public void SmallPolygonAtLargeSurveyCoordinatesKeepsAreaAndCenter()
    {
        double x = 870000, y = 2700000, w = 0.125, h = 0.0625;
        var p = new[] { new[] { x, y }, new[] { x + w, y }, new[] { x + w, y + h }, new[] { x, y + h } };
        foreach (var points in new[] { p, p.Reverse().ToArray() })
        {
            Assert.Equal(w * h, Geo2D.PolygonArea(points.Select(q => q[0]).ToArray(), points.Select(q => q[1]).ToArray()), 12);
            Assert.Equal(new[] { x + w / 2, y + h / 2 }, MeasureMath.Centroid(points));
        }
    }
    [Fact] public void JoinDoesNotMergeTouchingXYAtDifferentElevations()
    {
        var a = new JPath { Elevation = 40 }; a.V.AddRange(new[] { new JV(0, 0), new JV(4, 0) });
        var b = new JPath { Elevation = 42 }; b.V.AddRange(new[] { new JV(4, 0), new JV(8, 0) });
        var separate = JoinLogic.Run(new[] { a, b }, 0.5, JoinMode.Extend);
        Assert.Equal(2, separate.Paths.Count); Assert.All(separate.Paths, p => Assert.False(p.Changed));
        b.Elevation = a.Elevation;
        var joined = Assert.Single(JoinLogic.Run(new[] { a, b }, 0.5, JoinMode.Extend).Paths);
        Assert.Equal(40, joined.Elevation); Assert.Equal(3, joined.V.Count);
    }
    [Fact] public void GridRejectsCountOverflowWithoutDrawingCells()
    {
        var p = new[] { new[] { 0d, 0 }, new[] { 10d, 0 }, new[] { 10d, 10 }, new[] { 0d, 10 } };
        var r = GridMath.Build(p, 1e-200, 1e-200, 0, false, false);
        Assert.True(r.TooMany); Assert.Empty(r.Whole);
    }
    [Fact] public void CutFillCoarsensGridEvenWhenRawCellCountWouldOverflow()
    {
        var r = CutFill.Compute((x, y) => 2, (x, y) => 0, 0, 0, 1, 1, 1e-200, (x, y) => false, 1);
        Assert.InRange(r.Cells, 100000, CutFill.MaxCells); Assert.True(r.Cell > 1e-4);
    }
    [Fact] public void ContoursRefuseInsteadOfTruncatingHugeRuns()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Contour.Levels(0, 100001, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Contour.Levels(100, 200, 1e-200));
    }
    [Fact] public void PlotScaleRejectsInfinity()
    {
        Assert.Equal(-1, PlotNaming.ParseScale("Infinity"));
        Assert.Equal(-1, PlotNaming.ParseScale("1e9999"));
    }
    [Fact] public void InterruptedFolderSwapRestoresSolePreviousInstall()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), target = Path.Combine(dir, "test.bundle");
        try
        {
            Directory.CreateDirectory(target + ".old"); Directory.CreateDirectory(target + ".new");
            File.WriteAllText(Path.Combine(target + ".old", "original"), "old");
            InstallLogic.CleanLeftovers(target);
            Assert.Equal("old", File.ReadAllText(Path.Combine(target, "original")));
            Assert.False(Directory.Exists(target + ".new")); Assert.False(Directory.Exists(target + ".old"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
