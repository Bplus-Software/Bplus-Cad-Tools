using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BPlus.LiveMap.Core
{
    /// <summary>Esri ArcGIS static basemap tiles: pre-rendered PNG imagery and streets, Web Mercator,
    /// 512 px tiles, zoom 0-22. One free ArcGIS Location Platform key covers it; the free tier needs no card.
    /// Satellite is World Imagery; Hybrid is World Imagery with Esri's own labels overlay; Roadmap is streets.</summary>
    public sealed class EsriTiles : ITileSource
    {
        public const string Service = "https://static-map-tiles-api.arcgis.com/arcgis/rest/services/static-basemap-tiles-service/v1";
        public const string SignUp = "https://location.arcgis.com/sign-up/";
        public const string KeyPage = "https://location.arcgis.com/";
        const int ImageryMaxZoom = 19, StreetsMaxZoom = 19;

        readonly Func<CancellationToken, Task<string>> _key; readonly HttpClient _http; readonly TileCache _cache; readonly UsageCounter _usage;
        public string Copyright { get; private set; }
        public string Attribution { get { return "Powered by Esri"; } }
        public int MaxZoom { get; private set; }

        public EsriTiles(Func<CancellationToken, Task<string>> keyProvider, TileCache cache, UsageCounter usage, HttpMessageHandler handler = null)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            _http = handler == null ? new HttpClient() : new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(20);
            _key = keyProvider; _cache = cache; _usage = usage;
            MaxZoom = ImageryMaxZoom; Copyright = "";
        }

        /// <summary>The style path for a map kind. Hybrid draws the labels overlay on top of the imagery.</summary>
        public static string Style(MapKind kind) { return kind == MapKind.Roadmap ? "arcgis/streets" : "arcgis/imagery"; }
        public static string OverlayStyle(MapKind kind) { return kind == MapKind.Hybrid ? "arcgis/imagery/labels" : null; }

        public static string TileUrl(string style, int z, int x, int y, string key)
        {
            return Service + "/" + style + "/static/tile/" + z.ToString(CultureInfo.InvariantCulture) + "/" + y.ToString(CultureInfo.InvariantCulture)
                + "/" + x.ToString(CultureInfo.InvariantCulture) + "?token=" + Uri.EscapeDataString(key ?? "");
        }

        /// <summary>Esri answers with {"error":{"code":498,"message":"Invalid Token"}}; turn that into something a user can act on.</summary>
        public static string Explain(int status, string body)
        {
            string code = Regex.Match(body ?? "", "\"code\"\\s*:\\s*\"?(\\d+)\"?").Groups[1].Value;
            string msg = Regex.Match(body ?? "", "\"message\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Groups[1].Value;
            msg = Regex.Unescape(msg ?? "");
            if (status == 401 || status == 403 || code == "498" || code == "499")
                return "Esri refused the key (" + (code.Length > 0 ? code : status.ToString(CultureInfo.InvariantCulture)) + "). " + (msg.Length > 0 ? msg + ". " : "") + "Check the key in Settings > Live Map source and key, and that the key is active.";
            if (status == 429) return "Esri says too many tile requests (429). Wait a minute and refresh.";
            return "Esri returned HTTP " + status + (msg.Length > 0 ? ": " + msg : "") + ".";
        }

        public Task UpdateViewportAsync(MapKind kind, int zoom, double south, double west, double north, double east, CancellationToken ct)
        {
            // The static tile service has no viewport call; the copyright line is fixed.
            MaxZoom = kind == MapKind.Roadmap ? StreetsMaxZoom : ImageryMaxZoom;
            if (string.IsNullOrEmpty(Copyright)) Copyright = "Esri, Maxar, Earthstar Geographics, and the GIS User Community";
            return Task.FromResult(true);
        }

        public async Task<TileResult> GetTileAsync(MapKind kind, TileId id, CancellationToken ct)
        {
            string key = null;
            TileResult result;
            byte[] cached;
            if (_cache.TryGetFresh(CacheKey(kind, id), out cached))
                result = new TileResult { Data = cached, FromCache = true, StatusCode = 200 };
            else
            {
                key = await _key(ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(key)) return new TileResult { StatusCode = 401, Error = "No Esri key is saved. Run BPGMAPSET and paste your free ArcGIS key." };
                result = await Fetch(Style(kind), id, key, CacheKey(kind, id), ct).ConfigureAwait(false);
                if (result.Data == null) return result;
            }
            string overlayStyle = OverlayStyle(kind);
            if (overlayStyle == null) return result;
            byte[] overlayCache;
            if (_cache.TryGetFresh(CacheKey(kind, id, 1000), out overlayCache)) { result.Overlay = overlayCache; return result; }
            result.FromCache = false;   // half the tile still has to come from the network
            if (key == null) key = await _key(ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(key)) return result;
            var ov = await Fetch(overlayStyle, id, key, CacheKey(kind, id, 1000), ct).ConfigureAwait(false);
            if (ov.Data != null) result.Overlay = ov.Data;   // a missing labels tile still shows the imagery
            return result;
        }

        async Task<TileResult> Fetch(string style, TileId id, string key, TileId cacheKey, CancellationToken ct)
        {
            string url = TileUrl(style, id.Z, id.X, id.Y, key);
            using (var resp = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                _usage.Add(1);
                if (!resp.IsSuccessStatusCode)
                {
                    string b = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new TileResult { StatusCode = (int)resp.StatusCode, Error = Explain((int)resp.StatusCode, b) };
                }
                byte[] data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                string cc = resp.Headers.CacheControl != null ? resp.Headers.CacheControl.ToString() : null;
                if (data != null && data.Length > 0) _cache.Put(cacheKey, data, cc);
                return new TileResult { Data = data, CacheControl = cc, StatusCode = 200 };
            }
        }

        static TileId CacheKey(MapKind k, TileId id, int salt = 0) { return new TileId(id.Z + 100 * (int)k + salt, id.X, id.Y); }

        /// <summary>Fetches one known tile so the user can see whether the key works before drawing anything.</summary>
        public static async Task<string> TestAsync(string key, CancellationToken ct, HttpMessageHandler handler = null)
        {
            if (string.IsNullOrWhiteSpace(key)) return "Paste the key first.";
            using (var http = handler == null ? new HttpClient() : new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(15);
                string url = TileUrl(Style(MapKind.Satellite), 12, 2638, 1720, key.Trim());   // Riyadh, zoom 12
                try
                {
                    using (var resp = await http.GetAsync(url, ct).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            string b = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            return Explain((int)resp.StatusCode, b);
                        }
                        string type = resp.Content.Headers.ContentType == null ? "" : resp.Content.Headers.ContentType.MediaType;
                        byte[] data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (!type.StartsWith("image", StringComparison.OrdinalIgnoreCase))
                            return "Esri answered with " + (type.Length > 0 ? type : "no content type") + " instead of an image. The key is probably not enabled for basemaps.";
                        return null;   // null means: it works
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { return "Could not reach Esri: " + e.Message; }
            }
        }
    }
}
