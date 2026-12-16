using System.Linq;
using BPlus.LiveMap;
using Xunit;

public class RibbonLayoutTests
{
    [Fact]
    public void CommandsAndPanelOrderAreUnchanged()
    {
        var panels = RibbonLayout.Create(s => s);
        Assert.Equal(new[] { "Points", "Quick design", "Coordinates", "Edit", "Measure", "Quantities", "Plot", "Output", "Settings" }, panels.Select(p => p.Title));
        string[] expected = {
            "BPIMPORT BPISOLATE BPCONNECT BPVERTS BPCONVPTS BPQAQC BPSHIFT",
            "BPPARKING BPPARKAUTO BPPROFILE BPSECTION BPCONTOUR BPGRID BPAXIS",
            "BPGMAPCS BPCONVCS BPTRAVERSE BPUNITS BPSCALEFACTOR",
            "BPOFFSET BPJOIN BPTRIM BPLABEL BPLEADER BPHATCHMERGE BPHATCHSPLIT",
            "BPAREA BPDIST BPDIMAUTO BPCHAIN BPAREAPTS BPANGLE BPPICK",
            "BPSINKS BPCUTFILL BPLENGTHS", "BPPLOT", "BPEXPORT BPCOORD", "BPSETTINGS BPUPDATE BPABOUT BPCLEAN"
        };
        Assert.Equal(expected, panels.Select(p => string.Join(" ", p.Buttons.Select(b => b.Command.Trim()))));
        Assert.Equal("BPPLOT", Assert.Single(Assert.Single(panels.Where(p => p.Large)).Buttons).Command.Trim());
        Assert.Equal(3, RibbonLayout.Rows);
    }

    [Fact]
    public void CompactLabelsRetainFullNamesAndUseTranslation()
    {
        var buttons = RibbonLayout.Create(s => s).SelectMany(p => p.Buttons).ToDictionary(b => b.Command.Trim());
        var pairs = new[] {
            ("BPVERTS", "Verts to points", "Vertices to points"),
            ("BPGMAPCS", "Coord system", "Coordinate system"),
            ("BPCONVCS", "Convert coords", "Convert coordinates"),
            ("BPDIMAUTO", "Auto dims", "Auto dimensions"),
            ("BPPICK", "Pick coords", "Pick coordinates"),
            ("BPUPDATE", "Updates", "Check updates")
        };
        var translated = RibbonLayout.Create(s => "loc:" + s).SelectMany(p => p.Buttons).ToDictionary(b => b.Command.Trim());
        foreach (var (cmd, label, full) in pairs)
        {
            Assert.Equal(label, buttons[cmd].Label);
            Assert.Equal(full, buttons[cmd].FullLabel);
            Assert.StartsWith(full + "\n", buttons[cmd].Tip);
            Assert.Equal("loc:" + label, translated[cmd].Label);
            Assert.StartsWith("loc:" + full + "\n", translated[cmd].Tip);
        }
        Assert.All(buttons.Values, b => { Assert.False(string.IsNullOrWhiteSpace(b.Label)); Assert.False(string.IsNullOrWhiteSpace(b.Tip)); });
    }

    [Theory]
    [InlineData(1, 46)]
    [InlineData(49.25, 86)]
    [InlineData(125, 161)]
    public void StackWidthKeepsIconAndTextSpace(double labelWidth, double expected) => Assert.Equal(expected, RibbonLayout.StackWidth(labelWidth));
}
