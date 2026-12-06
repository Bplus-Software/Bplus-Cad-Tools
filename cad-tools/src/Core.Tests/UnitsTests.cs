using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class UnitsTests
    {
        [Fact] public void Factors() { Assert.Equal(0.0254, UnitsMath.Factor(1), 12); Assert.Equal(0.3048, UnitsMath.Factor(2), 12); Assert.Equal(1.0, UnitsMath.Factor(6), 12); Assert.Equal(0.001, UnitsMath.Factor(4), 12); Assert.Equal(0.0, UnitsMath.Factor(0)); }
        [Fact] public void SurveyFoot() { Assert.InRange(UnitsMath.Factor(21), 0.3048006, 0.3048007); }
        [Fact] public void InchesToMetersRoundTrip() { Assert.Equal(1000.0 * 0.0254, 25.4, 9); Assert.Equal(39.37, 1 / UnitsMath.Factor(1), 2); }
        [Fact] public void ScaledCheck() { Assert.True(UnitsMath.Scaled(100, 2.54, 0.0254)); Assert.False(UnitsMath.Scaled(100, 100, 0.0254)); Assert.True(UnitsMath.Scaled(0, 0, 0.0254)); }
        [Fact] public void Names() { Assert.Equal("Inches", UnitsMath.Name(1)); Assert.Equal("Meters", UnitsMath.Name(6)); Assert.Equal("Unitless", UnitsMath.Name(0)); }
        [Fact] public void SettingsSaveKeepsBackupAndRecoversFromBrokenFile()
        {
            var p = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bpk" + System.Guid.NewGuid().ToString("N"), "s.txt");
            var k = new KvFile(p); k.Set("a", "1"); k.Save(); k.Set("a", "2"); k.Save();
            Assert.Equal("2", new KvFile(p).Get("a")); Assert.True(System.IO.File.Exists(p + ".bak")); Assert.False(System.IO.File.Exists(p + ".tmp"));
            System.IO.File.WriteAllText(p, "");   // a truncated file
            var r = new KvFile(p); Assert.Equal("1", r.Get("a")); Assert.NotEqual("", r.LoadNote);
        }
    }
}
