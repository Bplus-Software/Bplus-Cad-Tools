using System;
using System.Collections.Generic;
using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class GridTests
    {
        static List<double[]> Rect(double w, double h) { return new List<double[]> { new[] { 0.0, 0 }, new[] { w, 0 }, new[] { w, h }, new[] { 0, h } }; }
        [Fact] public void ExactRectangleGivesWholeCells()
        {
            var r = GridMath.Build(Rect(40, 20), 10, 10, 0, false, true);
            Assert.Equal(8, r.Whole.Count);
            Assert.Empty(r.Crossing);
        }
        [Fact] public void RaggedEdgeSplitsWholeAndCrossing()
        {
            var off = GridMath.Build(Rect(45, 25), 10, 10, 0, false, false); var on = GridMath.Build(Rect(45, 25), 10, 10, 0, true, false);
            Assert.Equal(8, off.Whole.Count); Assert.Empty(off.Crossing);
            Assert.Equal(8, on.Whole.Count); Assert.Equal(7, on.Crossing.Count);
        }
        [Fact] public void NodesAreOnlyInsideBoundary()
        {
            var r = GridMath.Build(Rect(45, 25), 10, 10, 0, true, true);
            foreach (var n in r.Nodes) { Assert.True(n[0] >= -1e-9 && n[0] <= 45 + 1e-9 && n[1] >= -1e-9 && n[1] <= 25 + 1e-9); }
            Assert.Equal(5 * 3, r.Nodes.Count);
        }
        [Fact] public void LShapeSkipsTheNotch()
        {
            var l = new List<double[]> { new[] { 0.0, 0 }, new[] { 30.0, 0 }, new[] { 30.0, 10 }, new[] { 10.0, 10 }, new[] { 10.0, 30 }, new[] { 0.0, 30 } };
            var r = GridMath.Build(l, 10, 10, 0, true, false);
            Assert.Equal(5, r.Whole.Count); Assert.Empty(r.Crossing);
        }
        [Fact] public void RotatedGridKeepsSpacing()
        {
            var r = GridMath.Build(Rect(100, 100), 10, 10, 30, true, false);
            Assert.True(r.Whole.Count > 0);
            var c = r.Whole[0]; double d = Math.Sqrt(Math.Pow(c[1][0] - c[0][0], 2) + Math.Pow(c[1][1] - c[0][1], 2));
            Assert.Equal(10, d, 9);
            double ang = Math.Atan2(c[1][1] - c[0][1], c[1][0] - c[0][0]) * 180 / Math.PI; Assert.Equal(30, ang, 6);
        }
        [Fact] public void TooManyCellsIsRefused()
        {
            var r = GridMath.Build(Rect(10000, 10000), 1, 1, 0, false, false); Assert.True(r.TooMany); Assert.Empty(r.Whole);
        }
    }
}
