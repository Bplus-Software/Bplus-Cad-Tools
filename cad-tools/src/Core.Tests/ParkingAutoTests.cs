using System;
using System.Linq;
using BPlus.LiveMap.Core;
using Xunit;

public class ParkingAutoTests
{
    static double[] Rect(double x, double y, double w, double h) { return new[] { x, y, x + w, y, x + w, y + h, x, y + h }; }

    static bool Overlap(double[] a, double[] b)
    {
        // two convex quads overlap if any corner of one is strictly inside the other (shrunk slightly) or centres are closer than the smallest size
        Func<double[], double[]> cen = q => new[] { (q[0] + q[2] + q[4] + q[6]) / 4, (q[1] + q[3] + q[5] + q[7]) / 4 };
        var ca = cen(a); var cb = cen(b);
        for (int pass = 0; pass < 2; pass++)
        {
            var q = pass == 0 ? a : b; var o = pass == 0 ? b : a; var c = pass == 0 ? cb : ca; var cq = pass == 0 ? ca : cb;
            // test the other quad's centre and its corners pulled 5% towards its centre
            var pts = new System.Collections.Generic.List<double[]> { c };
            for (int k = 0; k < 4; k++) pts.Add(new[] { c[0] + (o[k * 2] - c[0]) * 0.95, c[1] + (o[k * 2 + 1] - c[1]) * 0.95 });
            foreach (var pt in pts) if (In(pt[0], pt[1], q)) return true;
        }
        return false;
    }
    static bool In(double x, double y, double[] q)
    {
        bool pos = false, neg = false;
        for (int k = 0; k < 4; k++) { int j = (k + 1) % 4; double cr = (q[j * 2] - q[k * 2]) * (y - q[k * 2 + 1]) - (q[j * 2 + 1] - q[k * 2 + 1]) * (x - q[k * 2]); if (cr > 1e-9) pos = true; if (cr < -1e-9) neg = true; }
        return !(pos && neg);
    }

    [Fact]
    public void Rectangle90_FillsAndKeepsRules()
    {
        var p = ParkingMath.Defaults()[1];
        var r = ParkingAuto.Run(new AutoParkInput { Boundary = Rect(0, 0, 60, 40), Stall = p, Aisle = 6, Setback = 0.5, Angle = 0, Accessible = 2 });
        Assert.True(r.Stalls.Count >= 30, "count " + r.Stalls.Count);
        Assert.Equal(2, r.AccessibleCount);
        foreach (var s in r.Stalls) for (int k = 0; k < 4; k++) { Assert.InRange(s.C[k * 2], 0.5 - 1e-6, 59.5 + 1e-6); Assert.InRange(s.C[k * 2 + 1], 0.5 - 1e-6, 39.5 + 1e-6); }
        for (int i = 0; i < r.Stalls.Count; i++) for (int j = i + 1; j < r.Stalls.Count; j++) Assert.False(Overlap(r.Stalls[i].C, r.Stalls[j].C), "overlap " + i + "," + j);
        foreach (var s in r.Stalls.Where(x => x.Accessible)) { double w = Math.Sqrt(Math.Pow(s.C[2] - s.C[0], 2) + Math.Pow(s.C[3] - s.C[1], 2)); Assert.InRange(w, 3.59, 3.61); }
    }

    [Fact]
    public void Obstacle_IsAvoided_AndAutoAngleWorksOnRotatedLot()
    {
        var p = ParkingMath.Defaults()[2];
        var lot = new[] { 0.0, 0, 50, 20, 40, 60, -10, 40 };
        var obs = Rect(18, 22, 8, 8);
        var inp = new AutoParkInput { Boundary = lot, Stall = p, Aisle = 3.5, Setback = 0.5, Accessible = 2 }; inp.Obstacles.Add(obs);
        var r = ParkingAuto.Run(inp);
        Assert.True(r.Stalls.Count > 10, "count " + r.Stalls.Count);
        foreach (var s in r.Stalls) for (int k = 0; k < 4; k++) Assert.False(s.C[k * 2] > 18 && s.C[k * 2] < 26 && s.C[k * 2 + 1] > 22 && s.C[k * 2 + 1] < 30);
        for (int i = 0; i < r.Stalls.Count; i++) for (int j = i + 1; j < r.Stalls.Count; j++) Assert.False(Overlap(r.Stalls[i].C, r.Stalls[j].C), "overlap " + i + "," + j);
    }

    [Fact]
    public void TooSmall_GivesNone()
    {
        var r = ParkingAuto.Run(new AutoParkInput { Boundary = Rect(0, 0, 4, 4), Stall = ParkingMath.Defaults()[1], Angle = 0 });
        Assert.Empty(r.Stalls);
    }
}
