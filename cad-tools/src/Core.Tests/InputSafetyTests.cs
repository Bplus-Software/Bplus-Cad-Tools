using System;
using System.IO;
using System.Text;
using BPlus.LiveMap.Core;
using Xunit;

public class InputSafetyTests
{
    [Theory]
    [InlineData("E,N\n39,21\nNaN,21\n", "Line 3")]
    [InlineData("E,N\n500000,2400000\n", "Line 2")]
    [InlineData("E,N\n39\n", "Line 2")]
    [InlineData("E,N,Note\n39,21,\"unclosed\n", "Line 2")]
    public void InvalidRowsFailInsteadOfProducingMixedOutput(string text, string line)
    {
        var e=Assert.Throws<FormatException>(() => CoordConvert.ConvertText(text, CoordSys.FromEpsg(4326), CoordSys.FromEpsg(32637), 1,2,out _,out _));
        Assert.Contains(line, e.Message);
    }
    [Fact] public void QuotedNotesSurviveConversion()
    {
        var txt = "E,N,Note\n\"39\",\"21\",\"pipe; 10, label \"\"A\"\"\"\n";
        string result = CoordConvert.ConvertText(txt,CoordSys.FromEpsg(4326),CoordSys.FromEpsg(32637),1,2,out int n,out int ignored);
        Assert.Equal(1,n); Assert.Equal(1,ignored);
        Assert.Contains("500000.000,2322147.638,\"pipe; 10, label \"\"A\"\"\"",result);
    }
    [Theory]
    [InlineData("NaN,21,10")]
    [InlineData("39,21,Infinity")]
    [InlineData("39,91,2")]
    public void KmlRefusesInvalidCoordinates(string coord)
    {
        using var bytes=new MemoryStream(Encoding.UTF8.GetBytes("<kml><Placemark><Point><coordinates>"+coord+"</coordinates></Point></Placemark></kml>"));
        Assert.Throws<InvalidDataException>(()=>Kml.Read(bytes,false));
    }
    [Theory]
    [InlineData("NaN","25")]
    [InlineData("2322000","incorrect")]
    public void SdrRejectsInvalidRecordButKeepsGoodRecord(string north, string z)
    {
        string Row(string n, string height) => "08TP"+"1".PadRight(16)+n.PadRight(16)+"500000".PadRight(16)+height.PadRight(16);
        var result=Sdr.Parse(new[]{Row(north,z),Row("2322000","25")});
        Assert.Single(result.Problems); var point=Assert.Single(result.Points); Assert.Equal(25,point.Z);
    }
}
