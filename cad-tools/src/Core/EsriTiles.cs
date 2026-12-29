using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BPlus.LiveMap.Core
{
    /// <summary>Esri's public ArcGIS Online basemaps: World Imagery satellite tiles, the street map, and the places-and-boundaries
    /// labels overlay for hybrid. These are plain Web Mercator 256 px tiles served from server.arcgisonline.com and need no key,
    /// no account and no card; the credit line is required. (Esri's key-based static basemap tiles service has no satellite style:
    /// its style list carries only "arcgis/imagery/labels", so a key there cannot draw imagery at all.)</summary>
    public sealed class EsriTiles : ITileSource
    {
        public const string Service = "https://server.arcgisonline.com/ArcGIS/rest/services";
        public const string Terms = "https://goto.arcgisonline.com/maps/World_Imagery";
        const int ImageryMaxZoom = 19, StreetsMaxZoom = 19;

        readonly HttpClient _http; readonly TileCache _cache; readonly UsageCounter _usage;
        public string Copyright { get; private set; }
        public string Attribution { get { return "Powered by Esri"; } }
        public int MaxZoom { get; private set; }

        public EsriTiles(TileCache cache, UsageCounter usage, HttpMessageHandler handler = null)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            _http = handler == null ? new HttpClient() : new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(20);
            _cache = cache; _usage = usage;
            MaxZoom = ImageryMaxZoom;
            Copyright = "Esri, Vantor, Earthstar Geographics, and the GIS User Community";
        }

        /// <summary>The style path for a map kind. Hybrid draws the labels overlay on top of the imagery.</summary>
        public static string Style(MapKind kind) { return kind == MapKind.Roadmap ? "World_Street_Map/MapServer/tile" : "World_Imagery/MapServer/tile"; }
        public static string OverlayStyle(MapKind kind) { return kind == MapKind.Hybrid ? "Reference/World_Boundaries_and_Places/MapServer/tile" : null; }

        /// <summary>ArcGIS Online tile address: level, row, column, with no token.</summary>
        public static string TileUrl(string style, int z, int x, int y)
        {
            return Service + "/" + style + "/" + z.ToString(CultureInfo.InvariantCulture) + "/" + y.ToString(CultureInfo.InvariantCulture)
                + "/" + x.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Esri answers with {"error":{"code":498,"message":"Invalid Token"}} on the key-based services; turn any of that into something a user can act on.</summary>
        public static string Explain(int status, string body)
        {
            string code = Regex.Match(body ?? "", "\"code\"\\s*:\\s*\"?(\\d+)\"?").Groups[1].Value;
            string msg = Regex.Match(body ?? "", "\"message\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Groups[1].Value;
            msg = Regex.Unescape(msg ?? "");
            if (status == 404) return "Esri has no imagery tile at that zoom level here. Zoom out one step and refresh.";
            if (status == 401 || status == 403 || code == "498" || code == "499")
                return "Esri refused the request (" + (code.Length > 0 ? code : status.ToString(CultureInfo.InvariantCulture)) + "). " + (msg.Length > 0 ? msg + ". " : "") + "Check the connection, then refresh the map.";
            if (status == 429) return "Esri says too many tile requests (429). Wait a minute and refresh.";
            return "Esri returned HTTP " + status + (msg.Length > 0 ? ": " + msg : "") + ".";
        }

        public Task UpdateViewportAsync(MapKind kind, int zoom, double south, double west, double north, double east, CancellationToken ct)
        {
            // The tile service has no viewport call; the credit line is fixed.
            MaxZoom = kind == MapKind.Roadmap ? StreetsMaxZoom : ImageryMaxZoom;
            return Task.FromResult(true);
        }

        public async Task<TileResult> GetTileAsync(MapKind kind, TileId id, CancellationToken ct)
        {
            TileResult result;
            byte[] cached;
            if (_cache.TryGetFresh(CacheKey(kind, id), out cached))
                result = new TileResult { Data = cached, FromCache = true, StatusCode = 200 };
            else
            {
                result = await Fetch(Style(kind), id, CacheKey(kind, id), ct).ConfigureAwait(false);
                if (result.Data == null) return result;
            }
            string overlayStyle = OverlayStyle(kind);
            if (overlayStyle == null) return result;
            byte[] overlayCache;
            if (_cache.TryGetFresh(CacheKey(kind, id, 1000), out overlayCache)) { result.Overlay = overlayCache; return result; }
            result.FromCache = false;   // half the tile still has to come from the network
            var ov = await Fetch(overlayStyle, id, CacheKey(kind, id, 1000), ct).ConfigureAwait(false);
            if (ov.Data != null) result.Overlay = ov.Data;   // a missing labels tile still shows the imagery
            return result;
        }

        async Task<TileResult> Fetch(string style, TileId id, TileId cacheKey, CancellationToken ct)
        {
            string url = TileUrl(style, id.Z, id.X, id.Y);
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

        /// <summary>Fetches one known Riyadh tile so the user can see whether the map source works before drawing anything.
        /// Returns null when it works, or a sentence to show.</summary>
        public static async Task<string> TestAsync(CancellationToken ct, HttpMessageHandler handler = null)
        {
            using (var http = handler == null ? new HttpClient() : new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(15);
                string url = TileUrl(Style(MapKind.Satellite), 12, 2579, 1757);   // Riyadh, zoom 12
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
                        if (!type.StartsWith("image", StringComparison.OrdinalIgnoreCase) || data == null || data.Length == 0)
                            return "Esri answered with " + (type.Length > 0 ? type : "no content") + " instead of an image.";
                        return null;   // null means: it works
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { return "Could not reach Esri: " + e.Message; }
            }
        }
    }
}
