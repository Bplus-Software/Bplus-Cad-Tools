using System;
using System.IO;
using BPlus.LiveMap.Core;
using Xunit;

namespace Core.Tests
{
    /// <summary>The map's monthly figures: requests and bytes are counted for the month they were spent in, and the byte
    /// figure is what the allowance is checked against.</summary>
    public class UsageTests
    {
        static string Temp() { return Path.Combine(Path.GetTempPath(), "usage-" + Guid.NewGuid().ToString("N") + ".txt"); }

        [Fact]
        public void BytesAndRequestsAreCountedPerMonth()
        {
            string p = Temp();
            var now = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
            var u = new UsageCounter(p, () => now);
            u.Add(16); u.AddBytes(400000);
            Assert.Equal(16, u.ThisMonth);
            Assert.Equal(400000, u.BytesThisMonth);
            Assert.Equal(0.4, u.MegabytesThisMonth);

            var next = new UsageCounter(p, () => new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc));
            Assert.Equal(0, next.ThisMonth);
            Assert.Equal(0, next.BytesThisMonth);

            next.AddBytes(1048576);
            Assert.Equal(1.0, next.MegabytesThisMonth);
            File.Delete(p);
        }

        [Fact]
        public void NothingIsCountedForAnEmptyOrNegativeRead()
        {
            string p = Temp();
            var u = new UsageCounter(p, () => new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
            u.AddBytes(0); u.AddBytes(-5);
            Assert.Equal(0, u.BytesThisMonth);
            File.Delete(p);
        }
    }
}
