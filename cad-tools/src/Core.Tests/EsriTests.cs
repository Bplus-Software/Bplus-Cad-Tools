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
    /// <summary>Esri through an ArcGIS Location Platform key: World Imagery on the basemaps host for satellite, the static basemap
    /// tiles service for streets and for the hybrid labels overlay, the key on every request, the cache salt that keeps one map
    /// kind's tile out of another's slot, error translation, and the key test the dialog calls.</summary>
    public class EsriTests
    {
        sealed class Fake : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public Func<HttpRequestMessage, HttpResponseMessage> Respond;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            { lock (Urls) Urls.Add(r.RequestUri.ToString()); return Task.FromResult(Respond(r)); }
        }

        static HttpResponseMessage Image(string cacheControl = "max-age=3600")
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

        static EsriTiles Make(Fake fake, string key = "key1", TileCache cache = null)
        {
            return new EsriTiles(ct => Task.FromResult(key), cache ?? new TileCache(), new UsageCounter(TempUsage()), fake);
        }

        [Fact]
        public void SatelliteComesFromWorldImageryAndStreetsFromTheTilesService()
        {
            Assert.True(EsriTiles.IsImagery(MapKind.Satellite));
            Assert.True(EsriTiles.IsImagery(MapKind.Hybrid));
            Assert.False(EsriTiles.IsImagery(MapKind.Roadmap));
            Assert.Equal("arcgis/imagery/labels", EsriTiles.OverlayStyle(MapKind.Hybrid));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Satellite));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Roadmap));
        }

        [Fact]
        public async Task AJsonErrorWithStatus200IsAKeyProblem_NotATile()
        {
            // Measured against the live host: no token answers 200 with {"error":{"code":499,"message":"Token Required."}}.
            var fake = new Fake { Respond = r => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"error\":{\"code\":499,\"message\":\"Token Required.\"}}", System.Text.Encoding.UTF8, "text/plain") } };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(19, 400000, 300000), CancellationToken.None);
            Assert.Null(r.Data);
            Assert.False(r.Missing);
            Assert.Contains("refused the key", r.Error);
        }

        [Fact]
        public void TheStaticServiceLevelIsOneLessThanTheImageryLevel()
        {
            // 512-pixel tiles: level 11 there covers what level 12 covers on the 256-pixel imagery grid.
            Assert.Equal(11, EsriTiles.StaticLevel(12));
            Assert.Equal(0, EsriTiles.StaticLevel(0));
            Assert.Equal(18, EsriTiles.StaticLevel(19));
        }

        [Fact]
        public async Task A404MeansNoPictureHere_NotAKeyProblem()
        {
            var fake = new Fake { Respond = r => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"Not Found\"}}") } };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(19, 400000, 300000), CancellationToken.None);
            Assert.Null(r.Data);
            Assert.True(r.Missing);
            Assert.Contains("404", r.Error);
            Assert.Contains("lower zoom", r.Error);
        }

        [Fact]
        public void TileUrls_CarryTheKeyAndTheRightHost()
        {
            Assert.Equal("https://ibasemaps-api.arcgis.com/arcgis/rest/services/World_Imagery/MapServer/tile/12/1757/2579?token=abc",
                EsriTiles.TileUrl(MapKind.Satellite, 12, 2579, 1757, "abc"));
            Assert.Equal("https://ibasemaps-api.arcgis.com/arcgis/rest/services/World_Imagery/MapServer/tile/12/1757/2579?token=abc",
                EsriTiles.TileUrl(MapKind.Hybrid, 12, 2579, 1757, "abc"));
            // The static basemap tiles service uses 512-pixel tiles, so its level is one less than the 256-pixel scheme the
            // imagery uses for the same ground: level 11 there covers what level 12 covers on World Imagery.
            Assert.Equal("https://static-map-tiles-api.arcgis.com/arcgis/rest/services/static-basemap-tiles-service/v1/arcgis/streets/static/tile/11/1757/2579?token=abc",
                EsriTiles.TileUrl(MapKind.Roadmap, 12, 2579, 1757, "abc"));
            Assert.Equal("https://static-map-tiles-api.arcgis.com/arcgis/rest/services/static-basemap-tiles-service/v1/arcgis/imagery/labels/static/tile/11/1757/2579?token=abc",
                EsriTiles.OverlayUrl(12, 2579, 1757, "abc"));
        }

        [Fact]
        public void TileUrl_EscapesTheKey()
        {
            Assert.EndsWith("?token=a%20b%26c%3Dd", EsriTiles.TileUrl(MapKind.Satellite, 3, 1, 2, "a b&c=d"));
        }

        [Fact]
        public void Explain_TurnsEsriErrorsIntoAdvice()
        {
            string refused = EsriTiles.Explain(498, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\",\"details\":[]}}");
            Assert.Contains("498", refused);
            Assert.Contains("Static basemap tiles", refused);
            Assert.Contains("404", EsriTiles.Explain(404, "{\"error\":{\"code\":404,\"message\":\"The requested URL was not found.\"}}"));
            Assert.Contains("too many", EsriTiles.Explain(429, ""));
            Assert.Contains("HTTP 500", EsriTiles.Explain(500, "{\"error\":{\"message\":\"boom\"}}"));
        }

        [Fact]
        public async Task NoKey_Returns401AndAsksForOneWithoutCallingEsri()
        {
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake, "");
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.Equal(401, r.StatusCode);
            Assert.Contains("No Esri key", r.Error);
            Assert.Empty(fake.Urls);
        }

        [Fact]
        public async Task Satellite_FetchesWorldImageryOnly()
        {
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.Null(r.Overlay);
            Assert.Single(fake.Urls);
            Assert.Contains("/World_Imagery/MapServer/tile/12/1757/2579?token=key1", fake.Urls[0]);
        }

        [Fact]
        public async Task Roadmap_FetchesTheStreetsStyle()
        {
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake);
            await t.GetTileAsync(MapKind.Roadmap, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.Contains("/arcgis/streets/static/tile/11/1757/2579?token=key1", fake.Urls[0]);
        }

        [Fact]
        public async Task Hybrid_DrawsLabelsOverImagery()
        {
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake);
            var r = await t.GetTileAsync(MapKind.Hybrid, new TileId(12, 2579, 1757), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.NotNull(r.Overlay);
            Assert.Equal(2, fake.Urls.Count);
            Assert.Contains("/World_Imagery/", fake.Urls[0]);
            Assert.Contains("/arcgis/imagery/labels/static/tile/11/1757/2579", fake.Urls[1]);
        }

        [Fact]
        public async Task Hybrid_StillShowsImageryWhenTheLabelsTileFails()
        {
            var fake = new Fake
            {
                Respond = r => r.RequestUri.ToString().Contains("/labels/") ? Text(404, "{\"error\":{\"code\":404,\"message\":\"not found\"}}") : Image()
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
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake, "key1", new TileCache());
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
            var fake = new Fake { Respond = r => Image() };
            var t = Make(fake, "key1", new TileCache(400, () => new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc)));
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
            var t = Make(new Fake { Respond = r => Image() });
            await t.UpdateViewportAsync(MapKind.Roadmap, 18, 24.0, 46.0, 25.0, 47.0, CancellationToken.None);
            Assert.Equal(19, t.MaxZoom);
            Assert.Contains("Esri", t.Copyright);
            Assert.Equal("Powered by Esri", t.Attribution);
        }

        [Fact]
        public async Task Test_EmptyKeySaysPasteItFirst()
        {
            Assert.Contains("Paste the key", await EsriTiles.TestAsync("  ", CancellationToken.None));
        }

        [Fact]
        public async Task Test_AsksForOneRiyadhImageryTile()
        {
            var fake = new Fake { Respond = r => Image() };
            Assert.Null(await EsriTiles.TestAsync("key1", CancellationToken.None, fake));
            Assert.Equal("https://ibasemaps-api.arcgis.com/arcgis/rest/services/World_Imagery/MapServer/tile/12/1757/2579?token=key1", fake.Urls[0]);
        }

        [Fact]
        public async Task Test_ExplainsARefusedKeyAndAWrongProduct()
        {
            var refused = new Fake { Respond = r => Text(498, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\"}}") };
            Assert.Contains("498", await EsriTiles.TestAsync("bad", CancellationToken.None, refused));

            var html = new Fake { Respond = r => { var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html/>") }; m.Content.Headers.TryAddWithoutValidation("Content-Type", "text/html"); return m; } };
            Assert.Contains("instead of an image", await EsriTiles.TestAsync("key1", CancellationToken.None, html));
        }
    }

    public class TilePixelTests
    {
        [Fact]
        public void RowsFlipOnlyWhenAsked()
        {
            var src = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            Assert.Equal(src, TilePixels.Prepare(src, 1, 2, 100, false));
            Assert.Equal(new byte[] { 5, 6, 7, 8, 1, 2, 3, 4 }, TilePixels.Prepare(src, 1, 2, 100, true));
        }

        [Fact]
        public void OpacityScalesAlphaAndKeepsColour()
        {
            var src = new byte[] { 10, 20, 30, 255 };
            Assert.Equal(new byte[] { 10, 20, 30, 127 }, TilePixels.Prepare(src, 1, 1, 50, false));
            Assert.Equal(src, TilePixels.Prepare(src, 1, 1, 100, false));
        }

        [Fact]
        public void ShortOrEmptyInputIsRefused()
        {
            Assert.Null(TilePixels.Prepare(new byte[] { 1, 2, 3 }, 1, 1, 100, false));
            Assert.Null(TilePixels.Prepare(null, 1, 1, 100, false));
            Assert.Null(TilePixels.Prepare(new byte[4], 0, 1, 100, false));
        }
    }
}
