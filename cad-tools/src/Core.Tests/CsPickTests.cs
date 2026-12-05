using System.Collections.Generic;
using BPlus.LiveMap.Core;
using Xunit;

namespace BPlus.LiveMap.Tests
{
    public class CsPickTests
    {
        static List<string[]> L(params string[][] e) { return new List<string[]>(e); }
        [Fact] public void DeprecatedDuplicateIsTriedLast()
        {
            var o = CsPick.Order(L(new[] { "TURK84-37N", "Deprecated as duplicate of UTM84-37N" }, new[] { "UTM84-37N", "WGS 84 / UTM zone 37N" }));
            Assert.Equal(new[] { 1, 0 }, o.ToArray());
        }
        [Fact] public void UtmStyleIdBeatsOtherCurrentEntries()
        {
            var o = CsPick.Order(L(new[] { "XYZ-37N", "Some current system" }, new[] { "UTM84-37N", "WGS 84 / UTM zone 37N" }));
            Assert.Equal(new[] { 1, 0 }, o.ToArray());
        }
        [Fact] public void OriginalOrderBreaksTies() { Assert.Equal(new[] { 0, 1 }, CsPick.Order(L(new[] { "UTM-A", "a" }, new[] { "UTM-B", "b" })).ToArray()); }
        [Fact] public void DeprecatedWordingIsDetected() { Assert.True(CsPick.IsDeprecated("Deprecated as duplicate of X")); Assert.True(CsPick.IsDeprecated("duplicate of Y")); Assert.False(CsPick.IsDeprecated("WGS 84 / UTM zone 37N")); Assert.False(CsPick.IsDeprecated(null)); }
        [Fact] public void EmptyListGivesEmptyOrder() { Assert.Empty(CsPick.Order(L())); }
    }
}
