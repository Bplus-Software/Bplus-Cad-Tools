using System;
using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class AxisTests
    {
        [Fact] public void LettersContinueAfterZ()
        {
            Assert.Equal("A", AxisMath.Letters(0)); Assert.Equal("Z", AxisMath.Letters(25)); Assert.Equal("AA", AxisMath.Letters(26)); Assert.Equal("AB", AxisMath.Letters(27)); Assert.Equal("BA", AxisMath.Letters(52));
        }
        [Fact] public void LabelKinds()
        {
            Assert.Equal("1", AxisMath.Label(0, 0, "1")); Assert.Equal("7", AxisMath.Label(2, 0, "5")); Assert.Equal("1", AxisMath.Label(0, 0, "abc"));
            Assert.Equal("C", AxisMath.Label(2, 1, "A")); Assert.Equal("AA", AxisMath.Label(1, 1, "Z")); Assert.Equal("B", AxisMath.Label(0, 1, "b"));
            Assert.Equal("C3", AxisMath.Label(2, 2, "C"));
        }
        [Fact] public void ParseListHandlesRepeatsAndRejectsJunk()
        {
            double[] v; Assert.True(AxisMath.ParseList("6, 6, 4.5", out v)); Assert.Equal(new[] { 6.0, 6.0, 4.5 }, v);
            Assert.True(AxisMath.ParseList("3@5, 2", out v)); Assert.Equal(new[] { 5.0, 5.0, 5.0, 2.0 }, v);
            Assert.False(AxisMath.ParseList("6, x", out v)); Assert.False(AxisMath.ParseList("0", out v)); Assert.False(AxisMath.ParseList("-3", out v)); Assert.False(AxisMath.ParseList("", out v));
            Assert.False(AxisMath.ParseList("9999@1", out v));
        }
        [Fact] public void PositionsRepeatTheLastSpacing()
        {
            var p = AxisMath.Positions(5, new[] { 6.0, 4.5 }); Assert.Equal(new[] { 0.0, 6.0, 10.5, 15.0, 19.5 }, p);
            Assert.Equal(new[] { 0.0 }, AxisMath.Positions(1, new[] { 3.0 }));
        }
        [Fact] public void PolygonPointsLieOnTheCircle()
        {
            foreach (var v in AxisMath.Polygon(10, 20, 3, 6)) Assert.Equal(3, Math.Sqrt((v[0] - 10) * (v[0] - 10) + (v[1] - 20) * (v[1] - 20)), 9);
            Assert.Equal(4, AxisMath.Polygon(0, 0, 1, 4).Length);
        }
    }
}
