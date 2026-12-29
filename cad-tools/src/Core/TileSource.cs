using System.Threading;
using System.Threading.Tasks;

namespace BPlus.LiveMap.Core
{
    /// <summary>One map imagery source the live map can draw from. Google needs a billed key; Esri's
    /// static basemap tiles work with a free ArcGIS Location Platform key that needs no payment card.</summary>
    public interface ITileSource
    {
        int MaxZoom { get; }
        string Copyright { get; }
        /// <summary>The line drawn on the map, such as "Google Maps" or "Powered by Esri".</summary>
        string Attribution { get; }
        Task UpdateViewportAsync(MapKind kind, int zoom, double south, double west, double north, double east, CancellationToken ct);
        Task<TileResult> GetTileAsync(MapKind kind, TileId id, CancellationToken ct);
    }
}
