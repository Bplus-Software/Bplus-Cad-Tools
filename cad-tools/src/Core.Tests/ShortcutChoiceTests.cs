using System.Collections.Generic;
using System.Linq;
using BPlus.LiveMap.Core;
using BPlus.LiveMap;
using Xunit;

public class ShortcutChoiceTests
{
    [Fact]
    public void Civil3DWinsOverAutoCAD()
    {
        var best = ShortcutChoice.Best(new[]
        {
            new CadProduct("AutoCAD 2021", @"C:\Autodesk\AutoCAD 2021\acad.exe", "24.0.47.0"),
            new CadProduct("AutoCAD Civil 3D 2021", @"C:\Autodesk\Civil 3D 2021\acad.exe", "24.0.47.0"),
        });
        Assert.Equal("AutoCAD Civil 3D 2021", best.Name);
    }

    [Fact]
    public void Civil3DAsAutoCADComesLast()
    {
        var best = ShortcutChoice.Best(new[]
        {
            new CadProduct("Civil 3D as AutoCAD 2021", @"C:\A\acad.exe", "24.0.47.0"),
            new CadProduct("AutoCAD 2024", @"C:\B\acad.exe", "24.3.1.0"),
        });
        Assert.Equal("AutoCAD 2024", best.Name);
        Assert.Equal(1, ShortcutChoice.Rank("Civil 3D as AutoCAD 2021"));
        Assert.Equal(3, ShortcutChoice.Rank("AutoCAD Civil 3D 2021"));
        Assert.Equal(2, ShortcutChoice.Rank("AutoCAD 2021"));
    }

    [Fact]
    public void NewestWinsWithinTheSameProduct()
    {
        var best = ShortcutChoice.Best(new[]
        {
            new CadProduct("AutoCAD 2021", @"C:\A\acad.exe", "24.0.47.0"),
            new CadProduct("AutoCAD 2025", @"C:\B\acad.exe", "25.0.1.0"),
        });
        Assert.Equal("AutoCAD 2025", best.Name);
    }

    [Fact]
    public void NothingUsableGivesNull()
    {
        Assert.Null(ShortcutChoice.Best(null));
        Assert.Null(ShortcutChoice.Best(new CadProduct[0]));
        Assert.Null(ShortcutChoice.Best(new[] { new CadProduct("AutoCAD 2021", "", "24.0") }));
    }
}

public class RibbonHiddenToolsTests
{
    [Fact]
    public void ACatalogListsEveryToolWithItsPanelAndDescription()
    {
        var all = RibbonLayout.Catalog(t => t);
        Assert.True(all.Count > 40, "expected every tool, got " + all.Count);
        Assert.All(all, row => Assert.Equal(4, row.Length));
        Assert.All(all, row => Assert.False(string.IsNullOrEmpty(row[1])));
        Assert.All(all, row => Assert.False(string.IsNullOrEmpty(row[3])));
        Assert.Contains(all, row => row[1] == "BPSINKS");
    }

    [Fact]
    public void ASettingsUpdateAndAboutCannotBeHiddenEvenByASavedEntry()
    {
        // A hidden entry saved by an older version must not take away the three buttons that get a user out of a bad state.
        var hidden = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "BPSETTINGS", "BPUPDATE", "BPABOUT" };
        var shown = RibbonLayout.Create(t => t, c => hidden.Contains(c));
        foreach (var cmd in RibbonLayout.AlwaysShown)
            Assert.Contains(shown, p => p.Buttons.Any(b => b.Command.Trim() == cmd));
        Assert.True(RibbonLayout.IsAlwaysShown("BPSETTINGS"));
        Assert.True(RibbonLayout.IsAlwaysShown("BPUPDATE"));
        Assert.True(RibbonLayout.IsAlwaysShown("BPABOUT"));
        Assert.False(RibbonLayout.IsAlwaysShown("BPSINKS"));
    }

    [Fact]
    public void AHiddenToolLeavesTheRibbonAndEverythingElseStays()
    {
        var before = RibbonLayout.Create(t => t);
        var after = RibbonLayout.Create(t => t, c => c == "BPSINKS");
        int Count(RibbonLayout.Panel[] ps) { int n = 0; foreach (var p in ps) n += p.Buttons.Length; return n; }
        Assert.Equal(Count(before) - 1, Count(after));
        Assert.DoesNotContain(after, p => p.Buttons.Any(b => b.Command.Trim() == "BPSINKS"));
        Assert.Contains(after, p => p.Buttons.Any(b => b.Command.Trim() == "BPCUTFILL"));
        Assert.Equal(before.Length, after.Length);
    }
}
