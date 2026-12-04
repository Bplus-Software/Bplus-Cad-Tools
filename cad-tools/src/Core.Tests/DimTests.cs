using System;
using System.Collections.Generic;
using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class DimTests
    {
        static List<double[]> V(params double[][] p) { return new List<double[]>(p); }
        static List<double[]> Rect(bool ccw) { return ccw ? V(new[] { 0.0, 0, 0 }, new[] { 10.0, 0, 0 }, new[] { 10.0, 5, 0 }, new[] { 0.0, 5, 0 }) : V(new[] { 0.0, 0, 0 }, new[] { 0.0, 5, 0 }, new[] { 10.0, 5, 0 }, new[] { 10.0, 0, 0 }); }
        [Fact] public void RectangleNormalsPointOutwardBothDirections()
        {
            foreach (bool ccw in new[] { true, false })
            {
                var s = DimMath.Sides(Rect(ccw), true, 0.1, true); Assert.Equal(4, s.Count);
                foreach (var x in s) { double mx = (x.X1 + x.X2) / 2, my = (x.Y1 + x.Y2) / 2; double bx = mx + x.Nx * 0.5, by = my + x.Ny * 0.5; Assert.True(bx < 0 || bx > 10 || by < 0 || by > 5, "normal points inside"); }
            }
        }
        [Fact] public void KindsAreHorizontalVerticalAndAligned()
        {
            var s = DimMath.Sides(V(new[] { 0.0, 0, 0 }, new[] { 10.0, 0, 0 }, new[] { 10.0, 5, 0 }), true, 0.1, true);
            Assert.Equal(1, s[0].Kind); Assert.Equal(2, s[1].Kind); Assert.Equal(0, s[2].Kind); Assert.Equal(Math.Sqrt(125), s[2].Len, 9);
        }
        [Fact] public void CollinearVerticesMergeAndShortSidesAreSkipped()
        {
            var v = V(new[] { 0.0, 0, 0 }, new[] { 4.0, 0, 0 }, new[] { 10.0, 0, 0 }, new[] { 10.0, 5, 0 }, new[] { 10.05, 5, 0 }, new[] { 0.0, 5, 0 });
            var s = DimMath.Sides(v, true, 0.1, true); Assert.Equal(4, s.Count); Assert.Equal(10, s[0].Len, 9);
            var s2 = DimMath.Sides(v, true, 0.1, false); Assert.Equal(5, s2.Count);
        }
        [Fact] public void LShapeNotchSidesFaceTheEmptyCorner()
        {
            var l = V(new[] { 0.0, 0, 0 }, new[] { 12.0, 0, 0 }, new[] { 12.0, 5, 0 }, new[] { 7.0, 5, 0 }, new[] { 7.0, 10, 0 }, new[] { 0.0, 10, 0 });
            var s = DimMath.Sides(l, true, 0.1, true); Assert.Equal(6, s.Count);
            Assert.True(s[2].Ny > 0.9); // the step at y = 5 is dimensioned above it (in the notch)
            Assert.True(s[3].Nx > 0.9); // the inner vertical at x = 7 is dimensioned on its right (in the notch)
            Assert.True(DimMath.HasFullSide(s, true, 12)); Assert.False(DimMath.HasFullSide(s, false, 12));
        }
        [Fact] public void BulgeArcHasRightCentreRadiusAndMid()
        {
            double cx, cy, r, mx, my, al; DimMath.BulgeArc(0, 0, 2, 0, 1, out cx, out cy, out r, out mx, out my, out al); // half circle, counter-clockwise, below the chord
            Assert.Equal(1, cx, 9); Assert.Equal(0, cy, 9); Assert.Equal(1, r, 9); Assert.Equal(Math.PI, al, 9); Assert.Equal(1, mx, 9); Assert.Equal(-1, my, 9);
            DimMath.BulgeArc(0, 0, 2, 0, -1, out cx, out cy, out r, out mx, out my, out al); Assert.Equal(1, my, 9);
        }
        [Fact] public void OpenPolylineHasNoWrapSide() { Assert.Equal(2, DimMath.Sides(V(new[] { 0.0, 0, 0 }, new[] { 3.0, 0, 0 }, new[] { 3.0, 4, 0 }), false, 0.1, true).Count); }
    }
}
