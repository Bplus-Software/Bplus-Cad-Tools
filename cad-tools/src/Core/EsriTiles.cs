using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BPlus.LiveMap.Core
{
    /// <summary>Esri imagery through an ArcGIS Location Platform API key, which is the licensed route for map tiles.
    /// Satellite comes from World Imagery on ibasemaps-api.arcgis.com; streets and the hybrid labels come from the static
    /// basemap tiles service. Both hosts are covered by one key with the "Basemaps > Static basemap tiles" privilege, and the
    /// free tier is 2,000,000 tile requests a month. (The keyless services.arcgisonline.com tiles are not licensed for
    /// commercial work, which is why this source always uses the key.)</summary>
    public sealed class EsriTiles : ITileSource
    {
        public const string ImageryService = "https://ibasemaps-api.arcgis.com/arcgis/rest/services";
        public const string TilesService = "https://static-map-tiles-api.arcgis.com/arcgis/rest/services/static-basemap-tiles-service/v1";
        public const string KeyPage = "https://location.arcgis.com/";
        /// <summary>The short video that shows how to make the key; a button beside the key field opens it.</summary>
        public const string KeyVideo = "https://youtu.be/cqYUFKL2-fE";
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
            MaxZoom = ImageryMaxZoom;
            Copyright = "Esri, Vantor, Earthstar Geographics, and the GIS User Community";
        }

        /// <summary>Satellite is World Imagery on the basemaps host; the street map is a style of the static basemap tiles service.</summary>
        public static bool IsImagery(MapKind kind) { return kind != MapKind.Roadmap; }
        public static string OverlayStyle(MapKind kind) { return kind == MapKind.Hybrid ? "arcgis/imagery/labels" : null; }

        /// <summary>The static basemap tiles service uses 512-pixel tiles, so its levels are one less than the 256-pixel
        /// scheme the imagery and this add-in's tile grid use: level 12 there covers what level 13 covers elsewhere.
        /// The level is therefore reduced by one and the 512-pixel tile is scaled down to 256 when it is decoded.</summary>
        public static int StaticLevel(int z) { return z <= 0 ? 0 : z - 1; }

        public static string TileUrl(MapKind kind, int z, int x, int y, string key)
        {
            string token = "?token=" + Uri.EscapeDataString(key ?? "");
            if (kind == MapKind.Roadmap)
                return TilesService + "/arcgis/streets/static/tile/" + StaticLevel(z).ToString(CultureInfo.InvariantCulture) + "/" + y.ToString(CultureInfo.InvariantCulture)
                    + "/" + x.ToString(CultureInfo.InvariantCulture) + token;
            return ImageryService + "/World_Imagery/MapServer/tile/" + z.ToString(CultureInfo.InvariantCulture) + "/" + y.ToString(CultureInfo.InvariantCulture)
                + "/" + x.ToString(CultureInfo.InvariantCulture) + token;
        }

        public static string OverlayUrl(int z, int x, int y, string key)
        {
            return TilesService + "/arcgis/imagery/labels/static/tile/" + StaticLevel(z).ToString(CultureInfo.InvariantCulture) + "/" + y.ToString(CultureInfo.InvariantCulture)
                + "/" + x.ToString(CultureInfo.InvariantCulture) + "?token=" + Uri.EscapeDataString(key ?? "");
        }

        /// <summary>Esri answers with {"error":{"code":498,"message":"Invalid Token"}}; turn that into something a user can act on.</summary>
        public static string Explain(int status, string body)
        {
            string code = Regex.Match(body ?? "", "\"code\"\\s*:\\s*\"?(\\d+)\"?").Groups[1].Value;
            string msg = Regex.Match(body ?? "", "\"message\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Groups[1].Value;
            msg = Regex.Unescape(msg ?? "");
            if (status == 401 || status == 403 || code == "498" || code == "499")
                return "Esri refused the key (" + (code.Length > 0 ? code : status.ToString(CultureInfo.InvariantCulture)) + "). " + (msg.Length > 0 ? msg + ". " : "")
                    + "Check the key in Settings > Live map source and key, and that it has the Basemaps > Static basemap tiles privilege.";
            if (status == 404) return "Esri has no picture at this zoom for this area (404). The map is drawn at a lower zoom instead.";
            if (status == 429) return "Esri says too many tile requests (429). Wait a minute and refresh.";
            return "Esri returned HTTP " + status + (msg.Length > 0 ? ": " + msg : "") + ".";
        }

        public Task UpdateViewportAsync(MapKind kind, int zoom, double south, double west, double north, double east, CancellationToken ct)
        {
            MaxZoom = kind == MapKind.Roadmap ? StreetsMaxZoom : ImageryMaxZoom;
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
                if (string.IsNullOrEmpty(key)) return new TileResult { StatusCode = 401, Error = "No Esri key is saved. Run BPGMAPSET and paste your key." };
                result = await Fetch(TileUrl(kind, id.Z, id.X, id.Y, key), CacheKey(kind, id), ct).ConfigureAwait(false);
                if (result.Data == null) return result;
            }
            string overlayStyle = OverlayStyle(kind);
            if (overlayStyle == null) return result;
            byte[] overlayCache;
            if (_cache.TryGetFresh(CacheKey(kind, id, 1000), out overlayCache)) { result.Overlay = overlayCache; return result; }
            result.FromCache = false;   // half the tile still has to come from the network
            if (key == null) key = await _key(ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(key)) return result;
            var ov = await Fetch(OverlayUrl(id.Z, id.X, id.Y, key), CacheKey(kind, id, 1000), ct).ConfigureAwait(false);
            if (ov.Data != null) result.Overlay = ov.Data;   // a missing labels tile still shows the imagery
            return result;
        }

        async Task<TileResult> Fetch(string url, TileId cacheKey, CancellationToken ct)
        {
            using (var resp = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                _usage.Add(1);
                if (!resp.IsSuccessStatusCode)
                {
                    string b = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new TileResult { StatusCode = (int)resp.StatusCode, Missing = (int)resp.StatusCode == 404, Error = Explain((int)resp.StatusCode, b) };
                }
                byte[] data = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (data != null) _usage.AddBytes(data.Length);
                // The imagery host answers a missing or invalid token with HTTP 200 and a JSON error body, not with 401, so a
                // successful status alone proves nothing: only an image is a tile.
                string media = resp.Content.Headers.ContentType == null ? "" : (resp.Content.Headers.ContentType.MediaType ?? "");
                if (data == null || !media.StartsWith("image", StringComparison.OrdinalIgnoreCase))
                {
                    string body = data == null ? "" : System.Text.Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 2048));
                    return new TileResult { StatusCode = (int)resp.StatusCode, Error = Explain((int)resp.StatusCode, body) };
                }
                string cc = resp.Headers.CacheControl != null ? resp.Headers.CacheControl.ToString() : null;
                if (data != null && data.Length > 0) _cache.Put(cacheKey, data, cc);
                return new TileResult { Data = data, CacheControl = cc, StatusCode = 200 };
            }
        }

        static TileId CacheKey(MapKind k, TileId id, int salt = 0) { return new TileId(id.Z + 100 * (int)k + salt, id.X, id.Y); }

        /// <summary>Fetches one known Riyadh tile so the user can see whether the key works before drawing anything.
        /// Returns null when it works, or a sentence to show.</summary>
        public static async Task<string> TestAsync(string key, CancellationToken ct, HttpMessageHandler handler = null)
        {
            if (string.IsNullOrWhiteSpace(key)) return "Paste the key first.";
            using (var http = handler == null ? new HttpClient() : new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(15);
                string url = TileUrl(MapKind.Satellite, 12, 2579, 1757, key.Trim());   // Riyadh, zoom 12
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
                            return "Esri answered with " + (type.Length > 0 ? type : "no content") + " instead of an image. The key is probably not enabled for basemap tiles.";
                        return null;   // null means: it works
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e) { return "Could not reach Esri: " + e.Message; }
            }
        }
    }
}
