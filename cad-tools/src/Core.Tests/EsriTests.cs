using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BPlus.LiveMap.Core;
using Xunit;

namespace Core.Tests
{
    /// <summary>Esri's ArcGIS Online basemaps: the tile addresses (no key at all), the labels overlay, the cache salt that keeps
    /// one map kind's tile out of another's slot, error translation, and the connection test the dialog calls.</summary>
    public class EsriTests
    {
        sealed class Fake : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public Func<HttpRequestMessage, HttpResponseMessage> Respond;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            { lock (Urls) Urls.Add(r.RequestUri.ToString()); return Task.FromResult(Respond(r)); }
        }

        static HttpResponseMessage Png(string cacheControl = "max-age=3600")
        {
            var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1, 2, 3, 4 }) };
            m.Content.Headers.TryAddWithoutValidation("Content-Type", "image/jpeg");
            if (cacheControl != null) m.Headers.TryAddWithoutValidation("Cache-Control", cacheControl);
            return m;
        }
        static HttpResponseMessage Text(int code, string body)
        {
            var m = new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(body) };
            m.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
            return m;
        }
        static string TempUsage() { return Path.Combine(Path.GetTempPath(), "esri-usage-" + Guid.NewGuid().ToString("N") + ".txt"); }

        static EsriTiles Make(Fake fake, TileCache cache = null)
        {
            return new EsriTiles(cache ?? new TileCache(), new UsageCounter(TempUsage()), fake);
        }

        [Fact]
        public void StylePaths_MatchTheArcGisOnlineServices()
        {
            Assert.Equal("World_Imagery/MapServer/tile", EsriTiles.Style(MapKind.Satellite));
            Assert.Equal("World_Imagery/MapServer/tile", EsriTiles.Style(MapKind.Hybrid));
            Assert.Equal("World_Street_Map/MapServer/tile", EsriTiles.Style(MapKind.Roadmap));
            Assert.Equal("Reference/World_Boundaries_and_Places/MapServer/tile", EsriTiles.OverlayStyle(MapKind.Hybrid));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Satellite));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Roadmap));
        }

        [Fact]
        public void TileUrl_IsLevelRowColumnWithNoToken()
        {
            string u = EsriTiles.TileUrl("World_Imagery/MapServer/tile", 12, 2579, 1757);
            Assert.Equal("https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/12/1757/2579", u);
            Assert.DoesNotContain("token", u);
            Assert.DoesNotContain("?", u);
        }

        [Fact]
        public void Explain_TurnsEsriErrorsIntoAdvice()
        {
            Assert.Contains("zoom", EsriTiles.Explain(404, "{\"error\":{\"code\":404,\"message\":\"Path not found.\"}}"));
            Assert.Contains("498", EsriTiles.Explain(401, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\"}}"));
            Assert.Contains("too many", EsriTiles.Explain(429, ""));
            Assert.Contains("HTTP 500", EsriTiles.Explain(500, "{\"error\":{\"message\":\"boom\"}}"));
        }

        [Fact]
        public async Task Satellite_FetchesImageryWithNoKeyAtAll()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.Null(r.Overlay);
            Assert.Single(fake.Urls);
            Assert.Equal("https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/12/1757/2579", fake.Urls[0]);
        }

        [Fact]
        public async Task Roadmap_FetchesTheStreetMap()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake);
            await t.GetTileAsync(MapKind.Roadmap, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.Contains("/World_Street_Map/MapServer/tile/12/1757/2579", fake.Urls[0]);
        }

        [Fact]
        public async Task Hybrid_DrawsLabelsOverImagery()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Hybrid, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.NotNull(r.Overlay);
            Assert.Equal(2, fake.Urls.Count);
            Assert.Contains("/World_Imagery/", fake.Urls[0]);
            Assert.Contains("/Reference/World_Boundaries_and_Places/MapServer/tile/12/1757/2579", fake.Urls[1]);
        }

        [Fact]
        public async Task Hybrid_StillShowsImageryWhenTheLabelsTileFails()
        {
            var fake = new Fake
            {
                Respond = r => r.RequestUri.ToString().Contains("World_Boundaries") ? Text(404, "{\"error\":{\"code\":404,\"message\":\"Path not found.\"}}") : Png()
            };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Hybrid, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.Null(r.Overlay);
            Assert.Null(r.Error);
        }

        [Fact]
        public async Task OneMapKindsTileIsNeverServedAsAnothers()
        {
            var fake = new Fake { Respond = r => Png() };
            var cache = new TileCache();
            var t = Make(fake, cache);
            var id = new TileId(12, 2579, 1757);
            await t.GetTileAsync(MapKind.Satellite, id, CancellationToken.None);
            int afterSatellite = fake.Urls.Count;
            await t.GetTileAsync(MapKind.Roadmap, id, CancellationToken.None);
            Assert.Equal(afterSatellite + 1, fake.Urls.Count);
            await t.GetTileAsync(MapKind.Satellite, id, CancellationToken.None);
            Assert.Equal(afterSatellite + 1, fake.Urls.Count);   // the satellite tile is still cached
        }

        [Fact]
        public async Task CachedTilesAndLabelsAreReusedWithinTheirCacheControl()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake, new TileCache(400, () => new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc)));
            var id = new TileId(12, 2579, 1757);
            await t.GetTileAsync(MapKind.Hybrid, id, CancellationToken.None);
            Assert.Equal(2, fake.Urls.Count);
            var second = await t.GetTileAsync(MapKind.Hybrid, id, CancellationToken.None);
            Assert.Equal(2, fake.Urls.Count);
            Assert.True(second.FromCache);
            Assert.NotNull(second.Overlay);
        }

        [Fact]
        public async Task Viewport_SetsTheZoomCeilingAndTheEsriCredit()
        {
            var t = Make(new Fake { Respond = r => Png() });
            await t.UpdateViewportAsync(MapKind.Roadmap, 18, 24.0, 46.0, 25.0, 47.0, CancellationToken.None);
            Assert.Equal(19, t.MaxZoom);
            Assert.Contains("Esri", t.Copyright);
            Assert.Equal("Powered by Esri", t.Attribution);
        }

        [Fact]
        public async Task Test_FetchesOneRealRiyadhTile()
        {
            var fake = new Fake { Respond = r => Png() };
            string err = await EsriTiles.TestAsync(CancellationToken.None, fake);
            Assert.Null(err);
            Assert.Equal("https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/12/1757/2579", fake.Urls[0]);
        }

        [Fact]
        public async Task Test_ExplainsAFailure()
        {
            var missing = new Fake { Respond = r => Text(404, "{\"error\":{\"code\":404,\"message\":\"Path not found.\"}}") };
            Assert.Contains("zoom", await EsriTiles.TestAsync(CancellationToken.None, missing));

            var html = new Fake { Respond = r => { var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html/>") }; m.Content.Headers.TryAddWithoutValidation("Content-Type", "text/html"); return m; } };
            Assert.Contains("instead of an image", await EsriTiles.TestAsync(CancellationToken.None, html));
        }
    }
}
