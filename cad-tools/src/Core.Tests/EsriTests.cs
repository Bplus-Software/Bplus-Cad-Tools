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
    /// <summary>Esri static basemap tiles: style paths, URL shape, error translation, the labels overlay,
    /// the cache salt that keeps one map kind's tile out of another's slot, and the key test the dialog calls.</summary>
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
            m.Content.Headers.TryAddWithoutValidation("Content-Type", "image/png");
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

        static EsriTiles Make(Fake fake, string key, TileCache cache = null)
        {
            return new EsriTiles(ct => Task.FromResult(key), cache ?? new TileCache(), new UsageCounter(TempUsage()), fake);
        }

        [Fact]
        public void StylePaths_MatchTheServiceEndpoints()
        {
            Assert.Equal("arcgis/imagery", EsriTiles.Style(MapKind.Satellite));
            Assert.Equal("arcgis/imagery", EsriTiles.Style(MapKind.Hybrid));
            Assert.Equal("arcgis/streets", EsriTiles.Style(MapKind.Roadmap));
            Assert.Equal("arcgis/imagery/labels", EsriTiles.OverlayStyle(MapKind.Hybrid));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Satellite));
            Assert.Null(EsriTiles.OverlayStyle(MapKind.Roadmap));
        }

        [Fact]
        public void TileUrl_IsZyxWithTheToken()
        {
            string u = EsriTiles.TileUrl("arcgis/imagery", 12, 2638, 1720, "abc123");
            Assert.Equal(EsriTiles.Service + "/arcgis/imagery/static/tile/12/1720/2638?token=abc123", u);
            Assert.StartsWith("https://static-map-tiles-api.arcgis.com/arcgis/rest/services/static-basemap-tiles-service/v1/", u);
        }

        [Fact]
        public void TileUrl_EscapesTheToken()
        {
            string u = EsriTiles.TileUrl("arcgis/imagery", 3, 1, 2, "a b&c=d");
            Assert.EndsWith("?token=a%20b%26c%3Dd", u);
        }

        [Fact]
        public void Explain_TurnsEsriErrorsIntoAdvice()
        {
            string refused = EsriTiles.Explain(498, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\",\"details\":[]}}");
            Assert.Contains("498", refused);
            Assert.Contains("Invalid Token", refused);
            Assert.Contains("Settings", refused);
            Assert.Contains("498", EsriTiles.Explain(401, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\"}}"));
            Assert.Contains("499", EsriTiles.Explain(200, "{\"error\":{\"code\":499,\"message\":\"Token required\"}}"));
            Assert.Contains("too many", EsriTiles.Explain(429, ""));
            Assert.Contains("HTTP 500", EsriTiles.Explain(500, "{\"error\":{\"message\":\"boom\"}}"));
        }

        [Fact]
        public async Task NoKey_Returns401AndAsksForOneWithoutCallingEsri()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake, "");
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(12, 2638, 1720), CancellationToken.None);
            Assert.Equal(401, r.StatusCode);
            Assert.Contains("No Esri key", r.Error);
            Assert.Empty(fake.Urls);
        }

        [Fact]
        public async Task Satellite_FetchesImageryOnly()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake, "key1");
            var r = await t.GetTileAsync(MapKind.Satellite, new TileId(12, 2638, 1720), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.Null(r.Overlay);
            Assert.Single(fake.Urls);
            Assert.Contains("/arcgis/imagery/static/tile/12/1720/2638?token=key1", fake.Urls[0]);
        }

        [Fact]
        public async Task Hybrid_DrawsLabelsOverImagery()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake, "key1");
            var r = await t.GetTileAsync(MapKind.Hybrid, new TileId(12, 2638, 1720), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.NotNull(r.Overlay);
            Assert.Equal(2, fake.Urls.Count);
            Assert.Contains("/arcgis/imagery/static/tile/", fake.Urls[0]);
            Assert.Contains("/arcgis/imagery/labels/static/tile/12/1720/2638", fake.Urls[1]);
        }

        [Fact]
        public async Task Hybrid_StillShowsImageryWhenTheLabelsTileFails()
        {
            var fake = new Fake
            {
                Respond = r => r.RequestUri.ToString().Contains("/labels/") ? Text(404, "{\"error\":{\"code\":404,\"message\":\"not found\"}}") : Png()
            };
            var t = Make(fake, "key1");
            var r = await t.GetTileAsync(MapKind.Hybrid, new TileId(12, 2638, 1720), CancellationToken.None);
            Assert.NotNull(r.Data);
            Assert.Null(r.Overlay);
            Assert.Null(r.Error);
        }

        [Fact]
        public async Task OneMapKindsTileIsNeverServedAsAnothers()
        {
            var fake = new Fake { Respond = r => Png() };
            var cache = new TileCache();
            var t = Make(fake, "key1", cache);
            var id = new TileId(12, 2638, 1720);
            await t.GetTileAsync(MapKind.Satellite, id, CancellationToken.None);
            int afterSatellite = fake.Urls.Count;
            await t.GetTileAsync(MapKind.Roadmap, id, CancellationToken.None);
            Assert.Equal(afterSatellite + 1, fake.Urls.Count);
            Assert.Contains("/arcgis/streets/", fake.Urls[fake.Urls.Count - 1]);
            await t.GetTileAsync(MapKind.Satellite, id, CancellationToken.None);
            Assert.Equal(afterSatellite + 1, fake.Urls.Count);   // satellite tile still cached
        }

        [Fact]
        public async Task CachedTilesAndLabelsAreReusedWithinTheirCacheControl()
        {
            var fake = new Fake { Respond = r => Png() };
            var t = Make(fake, "key1", new TileCache(400, () => new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc)));
            var id = new TileId(12, 2638, 1720);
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
            var t = Make(new Fake { Respond = r => Png() }, "key1");
            await t.UpdateViewportAsync(MapKind.Roadmap, 18, 24.0, 46.0, 25.0, 47.0, CancellationToken.None);
            Assert.Equal(19, t.MaxZoom);
            Assert.Contains("Esri", t.Copyright);
            Assert.Equal("Powered by Esri", t.Attribution);
        }

        [Fact]
        public async Task Test_EmptyKeySaysPasteItFirst()
        {
            string err = await EsriTiles.TestAsync("  ", CancellationToken.None);
            Assert.Contains("Paste the key", err);
        }

        [Fact]
        public async Task Test_ImageAnswerMeansTheKeyWorks()
        {
            var fake = new Fake { Respond = r => Png() };
            string err = await EsriTiles.TestAsync("key1", CancellationToken.None, fake);
            Assert.Null(err);
            Assert.Contains("/arcgis/imagery/static/tile/12/1720/2638?token=key1", fake.Urls[0]);
        }

        [Fact]
        public async Task Test_RefusedKeyAndWrongProductAreExplained()
        {
            var refused = new Fake { Respond = r => Text(498, "{\"error\":{\"code\":498,\"message\":\"Invalid Token\"}}") };
            Assert.Contains("498", await EsriTiles.TestAsync("bad", CancellationToken.None, refused));

            var html = new Fake { Respond = r => { var m = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html/>") }; m.Content.Headers.TryAddWithoutValidation("Content-Type", "text/html"); return m; } };
            Assert.Contains("instead of an image", await EsriTiles.TestAsync("key1", CancellationToken.None, html));
        }
    }
}
