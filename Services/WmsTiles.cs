using System.Globalization;
using System.Xml.Linq;

namespace TrayRadar.Services;

/// <summary>Reads scan times and builds map tile addresses for NOAA's WMS server (opengeo.ncep.noaa.gov).</summary>
internal static class WmsTiles
{
    /// <summary>
    /// Reads the scan times (UTC) a layer offers from the WMS time dimension. The service doesn't
    /// interpolate between scans, so only these times are worth asking for.
    /// </summary>
    public static async Task<IReadOnlyList<DateTime>> GetTimesAsync(string endpoint, CancellationToken cancellationToken = default) =>
        ParseTimes(await NoaaHttp.Client.GetStringAsync(endpoint + "?service=WMS&version=1.3.0&request=GetCapabilities", cancellationToken));

    /// <summary>Reads the scan times (UTC) from a WMS capabilities document. Returns an empty list if it has none.</summary>
    public static IReadOnlyList<DateTime> ParseTimes(string capabilitiesXml)
    {
        string? values = XDocument.Parse(capabilitiesXml).Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "Dimension" && (string?)e.Attribute("name") == "time")
            ?.Value;
        return (values ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => DateTime.TryParse(v, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime t) ? t : (DateTime?)null)
            .OfType<DateTime>()
            .ToList();
    }

    /// <summary>
    /// Returns a WinUIEx.Maps tile URL template for a layer at a specific scan time, or the latest
    /// scan when <paramref name="time"/> is null. An empty <paramref name="style"/> is the layer's default.
    /// </summary>
    public static string BuildUrl(string endpoint, string layer, string style, DateTime? time)
    {
        string url = endpoint
            + "?service=WMS&version=1.3.0&request=GetMap"
            + "&layers=" + layer
            + "&styles=" + style
            + "&crs=EPSG:3857&bbox={bbox-epsg-3857}"
            + "&width=256&height=256&format=image/png&transparent=true";
        if (time is DateTime t)
        {
            url += "&time=" + t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }

        return url;
    }
}
