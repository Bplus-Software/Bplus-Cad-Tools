using BPlus.LiveMap.Core;
using Xunit;

public class CsVerifyTests
{
    static int Epsg(string s) => s.Contains("32637") || s.Contains("UTM84-37N") ? 32637 : 0;

    [Theory]
    [InlineData("UTM84-37N", "UTM84-37N", null, 32637, true)]
    [InlineData("  utm84-37n  ", "UTM84-37N", null, 32637, true)]
    [InlineData("<CoordinateSystem><EPSG>32637</EPSG></CoordinateSystem>", "UTM84-37N", null, 32637, true)]
    [InlineData("<a>\n  <b/>\n</a>", "X", "<a><b/></a>", 0, true)]
    [InlineData("", "UTM84-37N", null, 32637, false)]
    [InlineData("TURK84-37N", "UTM84-37N", null, 32637, false)]
    [InlineData("<EPSG>32636</EPSG>", "UTM84-37N", null, 32637, false)]
    [InlineData(null, "UTM84-37N", null, 32637, false)]
    public void StoredDefinitionMustMeanTheChosenSystem(string stored, string id, string xml, int epsg, bool ok)
        => Assert.Equal(ok, CsVerify.Same(stored, id, xml, epsg, Epsg));
}
