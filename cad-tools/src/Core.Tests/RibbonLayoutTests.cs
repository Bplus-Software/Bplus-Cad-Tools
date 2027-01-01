using System.Linq;
using BPlus.LiveMap;
using Xunit;

public class RibbonLayoutTests
{
    [Fact]
    public void CommandsAndPanelOrderAreUnchanged()
    {
        var panels = RibbonLayout.Create(s => s);
        Assert.Equal(new[] { "Points", "Quick design", "Coordinates", "Maps", "Edit", "Measure", "Quantities", "Plot", "Output", "Settings" }, panels.Select(p => p.Title));
        string[] expected = {
            "BPIMPORT BPISOLATE BPCONNECT BPVERTS BPCONVPTS BPQAQC BPSHIFT",
            "BPPARKING BPPARKAUTO BPPROFILE BPSECTION BPCONTOUR BPGRID BPAXIS",
            "BPGMAPCS BPCONVCS BPTRAVERSE BPUNITS BPSCALEFACTOR",
            "BPGMAP BPMAPRAISE BPMAPQUALITY BPGMAPSET BPGMAPTYPE BPGMAPOPACITY BPGMAPREFRESH BPMAPAREA BPMAPUSAGE",
            "BPOFFSET BPJOIN BPTRIM BPLABEL BPLEADER BPHATCHMERGE BPHATCHSPLIT",
            "BPAREA BPDIST BPDIMAUTO BPCHAIN BPAREAPTS BPANGLE BPPICK",
            "BPSINKS BPCUTFILL BPLENGTHS", "BPPLOT", "BPEXPORT BPCOORD", "BPSETTINGS BPUPDATE BPABOUT BPCLEAN"
        };
        Assert.Equal(expected, panels.Select(p => string.Join(" ", p.Buttons.Select(b => b.Command.Trim()))));
        Assert.Equal("BPPLOT", Assert.Single(Assert.Single(panels.Where(p => p.Large)).Buttons).Command.Trim());
        Assert.Equal(3, RibbonLayout.Rows);
    }

    [Fact]
    public void APanelLeftEmptyByHiddenToolsTakesNoTabSoFewerTabsAreUsed()
    {
        var all = RibbonLayout.Create(t => t);
        var wide = new double[all.Length];
        for (int i = 0; i < wide.Length; i++) wide[i] = 500;
        Assert.True(RibbonLayout.PackTabs(wide, 1000).Length > 1, "everything shown should need more than one tab");

        // Keep only the tools of the first two panels. Every other panel is left empty and must take no tab, so what remains
        // fits one tab instead of two. Settings stays, because Settings, Check updates and About are never hidden.
        var keep = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 2; i++) foreach (var b in all[i].Buttons) keep.Add(b.Command.Trim());
        var left = RibbonLayout.WithoutEmpty(RibbonLayout.Create(t => t, c => !keep.Contains(c)));
        Assert.True(left.Length < all.Length, "empty panels were not dropped");
        Assert.All(left, p => Assert.NotEmpty(p.Buttons));
        var widths = new double[left.Length];
        for (int i = 0; i < widths.Length; i++) widths[i] = 300;
        Assert.Equal(1, RibbonLayout.PackTabs(widths, 1000).Length);

        // Hiding everything still leaves one tab, never none.
        Assert.Single(RibbonLayout.WithoutEmpty(RibbonLayout.Create(t => t, c => true)));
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

    [Fact]
    public void TabsArePackedToTheRibbonWidth()
    {
        Assert.Equal(new[] { 3 }, RibbonLayout.PackTabs(new[] { 100.0, 100, 100 }, 1000));
        Assert.Equal(new[] { 1, 1, 1 }, RibbonLayout.PackTabs(new[] { 600.0, 600, 600 }, 1000));
        Assert.Equal(new[] { 2, 2 }, RibbonLayout.PackTabs(new[] { 300.0, 300, 300, 300 }, 700));
        Assert.Equal(new[] { 1, 1 }, RibbonLayout.PackTabs(new[] { 1200.0, 300 }, 1000));
        Assert.Empty(RibbonLayout.PackTabs(new double[0], 1000));
        Assert.Equal(new[] { 4 }, RibbonLayout.PackTabs(new[] { 500.0, 500, 500, 500 }, 0));
        Assert.Equal(new[] { 4 }, RibbonLayout.PackTabs(new[] { 500.0, 500, 500, 500 }, double.NaN));
    }

    [Fact]
    public void NoPackedTabIsWiderThanTheRibbonUnlessItHoldsOnePanel()
    {
        var widths = RibbonLayout.Create(s => s).Select(p => 80.0 + p.Buttons.Length * 55).ToList();
        double[] available = { 700, 1000, 1280, 1600, 2400 };
        foreach (var room in available)
        {
            var counts = RibbonLayout.PackTabs(widths, room);
            Assert.Equal(widths.Count, counts.Sum());
            int at = 0;
            foreach (var n in counts)
            {
                double used = widths.Skip(at).Take(n).Sum();
                if (n > 1) Assert.True(used <= room, "tab of " + n + " panels needs " + used + " but only " + room + " is free");
                at += n;
            }
        }
    }
}
