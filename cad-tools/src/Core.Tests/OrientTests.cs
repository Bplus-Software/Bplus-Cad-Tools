using System;
using System.Collections.Generic;
using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class OrientTests
    {
        static double[] Rot(double x, double y, double deg, double s, double te, double tn)
        {
            double a = deg * Math.PI / 180; return new[] { s * (Math.Cos(a) * x - Math.Sin(a) * y) + te, s * (Math.Sin(a) * x + Math.Cos(a) * y) + tn };
        }
        static List<double[]> Local() { return new List<double[]> { new[] { 1000.0, 1000.0 }, new[] { 1250.5, 1000.0 }, new[] { 1250.5, 1180.25 }, new[] { 1000.0, 1180.25 } }; }

        [Fact] public void FitRecoversRotationAndShiftExactly()
        {
            var l = Local(); var r = new List<double[]>(); foreach (var p in l) r.Add(Rot(p[0], p[1], 30, 1, 512000, 2741000));
            var f = Orient.Fit(l, r);
            Assert.Equal(30, f.RotationDeg, 8); foreach (var x in f.Residual) Assert.True(x < 1e-6);
            Assert.Equal(1.0, f.ImpliedScale, 9);
            double e, n; f.Apply(l[2][0], l[2][1], out e, out n); Assert.Equal(r[2][0], e, 6); Assert.Equal(r[2][1], n, 6);
        }
        [Fact] public void FitKeepsScaleOneAndReportsImpliedScale()
        {
            var l = Local(); var r = new List<double[]>(); foreach (var p in l) r.Add(Rot(p[0], p[1], -12.5, 1.0006, 500000, 2700000));
            var f = Orient.Fit(l, r);
            Assert.Equal(1.0006, f.ImpliedScale, 7); Assert.Equal(-12.5, f.RotationDeg, 6);
            // scale is fixed at 1: applying the fit never stretches the plan
            double e1, n1, e2, n2; f.Apply(l[0][0], l[0][1], out e1, out n1); f.Apply(l[1][0], l[1][1], out e2, out n2);
            Assert.Equal(250.5, Math.Sqrt((e2 - e1) * (e2 - e1) + (n2 - n1) * (n2 - n1)), 9);
            Assert.True(f.Residual[0] > 0.01);
        }
        [Fact] public void TwoPointsAreExact()
        {
            var l = new List<double[]> { new[] { 0.0, 0 }, new[] { 100.0, 0 } };
            var r = new List<double[]> { new[] { 10.0, 20 }, new[] { 10.0, 120 } };
            var f = Orient.Fit(l, r); Assert.Equal(90, f.RotationDeg, 8); Assert.Equal(10, f.ShiftE, 8); Assert.Equal(20, f.ShiftN, 8);
        }
        [Fact] public void FitRejectsOnePointAndCoincidentPoints()
        {
            Assert.Throws<ArgumentException>(() => Orient.Fit(new List<double[]> { new[] { 1.0, 1 } }, new List<double[]> { new[] { 2.0, 2 } }));
            Assert.Throws<ArgumentException>(() => Orient.Fit(new List<double[]> { new[] { 1.0, 1 }, new[] { 1.0, 1 } }, new List<double[]> { new[] { 2.0, 2 }, new[] { 3.0, 3 } }));
        }
        [Fact] public void OnePointShiftOnly()
        {
            var f = Orient.FitOne(new[] { 1000.0, 1000 }, new[] { 512340.116, 2741120.882 }, 0);
            Assert.Equal(511340.116, f.ShiftE, 6); Assert.Equal(2740120.882, f.ShiftN, 6);
            double e, n; f.Apply(1000, 1000, out e, out n); Assert.Equal(512340.116, e, 6);
        }
        [Fact] public void OnePointWithRotationLandsOnTheRealPoint()
        {
            var f = Orient.FitOne(new[] { 1000.0, 1000 }, new[] { 50.0, 60 }, 40 * Math.PI / 180);
            double e, n; f.Apply(1000, 1000, out e, out n); Assert.Equal(50, e, 6); Assert.Equal(60, n, 6);
        }
        [Fact] public void PolarMoves()
        {
            double de, dn; Orient.Polar(100, 90, out de, out dn); Assert.Equal(100, de, 9); Assert.Equal(0, dn, 9);
            Orient.Polar(100, 0, out de, out dn); Assert.Equal(0, de, 9); Assert.Equal(100, dn, 9);
            Orient.Polar(10, 225, out de, out dn); Assert.Equal(-7.0710678, de, 6); Assert.Equal(-7.0710678, dn, 6);
        }
        [Theory]
        [InlineData("45-30-00", 45.5)] [InlineData("45.5", 45.5)] [InlineData("45", 45)] [InlineData("30 15 30", 30.258333333)] [InlineData("45\u00B030'00\"", 45.5)] [InlineData("0-0-0", 0)] [InlineData("359-59-59", 359.99972222)]
        public void ParseAngleGood(string s, double v) { double d; Assert.True(Orient.ParseAngle(s, out d)); Assert.Equal(v, d, 6); }
        [Theory] [InlineData("")] [InlineData("abc")] [InlineData("45-61-00")] [InlineData("45-30-61")] [InlineData("-5")] [InlineData("1-2-3-4")] [InlineData("45.5-30-00")]
        public void ParseAngleBad(string s) { double d; Assert.False(Orient.ParseAngle(s, out d)); }
        [Theory]
        [InlineData("N45-30-00E", 45.5)] [InlineData("S10W", 190)] [InlineData("N 20 W", 340)] [InlineData("S 30 E", 150)] [InlineData("n0e", 0)] [InlineData("S90E", 90)]
        public void ParseBearingGood(string s, double v) { double d; Assert.True(Orient.ParseBearing(s, out d)); Assert.Equal(v, d, 6); }
        [Theory] [InlineData("45")] [InlineData("N95E")] [InlineData("X10E")] [InlineData("N")] [InlineData("N10")]
        public void ParseBearingBad(string s) { double d; Assert.False(Orient.ParseBearing(s, out d)); }

        [Fact] public void BowditchClosedLoop()
        {
            var p = new List<double[]> { new[] { 0.0, 0 }, new[] { 100.0, 0 }, new[] { 100.0, 100 }, new[] { 0.0, 100 }, new[] { 0.02, -0.01 } };
            var r = Adjust.Bowditch(p, null);
            Assert.Equal(400.01, r.TotalLength, 3);
            Assert.Equal(0.02, r.MisE, 9); Assert.Equal(-0.01, r.MisN, 9);
            Assert.Equal(0, r.Adjusted[0][0], 12); Assert.Equal(0, r.Adjusted[4][0], 9); Assert.Equal(0, r.Adjusted[4][1], 9);
            Assert.Equal(-0.02 * 100.0 / r.TotalLength, r.Correction[1][0], 9);
            Assert.Equal(Math.Sqrt(0.02 * 0.02 + 0.01 * 0.01), r.LinearMisclosure, 9);
            Assert.True(r.Precision > 10000);
        }
        [Fact] public void BowditchOpenToKnownEnd()
        {
            var p = new List<double[]> { new[] { 0.0, 0 }, new[] { 50.0, 0 }, new[] { 100.0, 0.05 } };
            var r = Adjust.Bowditch(p, new[] { 100.0, 0.0 });
            Assert.Equal(100.0, r.Adjusted[2][0], 9); Assert.Equal(0.0, r.Adjusted[2][1], 9);
            Assert.Equal(0.0, r.Adjusted[0][1], 12); Assert.Equal(-0.025, r.Correction[1][1], 4);
        }
        [Fact] public void BowditchExactLoopHasNoCorrectionAndInfinitePrecision()
        {
            var p = new List<double[]> { new[] { 0.0, 0 }, new[] { 10.0, 0 }, new[] { 10.0, 10 }, new[] { 0.0, 0 } };
            var r = Adjust.Bowditch(p, null); Assert.True(double.IsPositiveInfinity(r.Precision)); foreach (var c in r.Correction) Assert.Equal(0, c[0] * c[0] + c[1] * c[1], 12);
        }
        [Fact] public void BowditchRejectsBadInput()
        {
            Assert.Throws<ArgumentException>(() => Adjust.Bowditch(new List<double[]> { new[] { 0.0, 0 }, new[] { 1.0, 1 } }, null));
            Assert.Throws<ArgumentException>(() => Adjust.Bowditch(new List<double[]> { new[] { 5.0, 5 }, new[] { 5.0, 5 }, new[] { 5.0, 5 } }, null));
        }
        [Fact] public void SimilarityRecoversScale()
        {
            var l = Local(); var r = new List<double[]>(); foreach (var p in l) r.Add(Rot(p[0], p[1], 0.004, 0.9999402, 12.0, -8.0));
            var f = Similarity.Fit(l, r); Assert.Equal(0.9999402, f.Scale, 9); Assert.Equal(0.004, f.RotationRad * 180 / Math.PI, 6); Assert.True(f.MaxResidual < 1e-6);
        }
        [Fact] public void SimilarityShowsResidualOfABadPoint()
        {
            var l = Local(); var r = new List<double[]>(); foreach (var p in l) r.Add(Rot(p[0], p[1], 0, 1, 0, 0)); r[2][0] += 0.2;
            var f = Similarity.Fit(l, r); Assert.Equal(2, f.MaxIndex); Assert.True(f.MaxResidual > 0.05);
        }
        [Fact] public void GridGroundEquatorKnownValues()
        {
            double R; double d = GridGround.EllipsoidDistance(0, 0, 1, 0, out R);
            Assert.Equal(6378137.0 * Math.PI / 180, d, 2); Assert.InRange(R, 6.35e6, 6.38e6);
            double g; double fac = GridGround.Factor(d, 0, 0, 1, 0, 1000, out g);
            Assert.Equal(1 + 1000 / R, fac, 9); Assert.InRange(fac, 1.000156, 1.000159);
            double d90 = GridGround.EllipsoidDistance(0, 0, 0, 1, out R); Assert.Equal(110574.3, d90, 0);
        }
    }
}
