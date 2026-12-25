namespace TrayRadar.Services;

/// <summary>
/// Access to the NWS/NCEP base reflectivity mosaic (the data behind radar.weather.gov),
/// served as WMS from opengeo.ncep.noaa.gov.
/// </summary>
internal static class RadarService
{
    private const string Layer = "conus_bref_qcd";
    private const string Endpoint = "https://opengeo.ncep.noaa.gov/geoserver/conus/" + Layer + "/ows";

    /// <summary>Frames in the animation loop.</summary>
    public const int FrameCount = 10;

    public const string Attribution = "Radar: NOAA / National Weather Service";
    public static readonly Uri AttributionLink = new("https://radar.weather.gov/");

    /// <summary>
    /// Returns up to <see cref="FrameCount"/> recent frame timestamps (UTC, oldest first).
    /// </summary>
    public static async Task<IReadOnlyList<DateTime>> GetFrameTimesAsync(CancellationToken cancellationToken = default) =>
        FramePicker.Pick(await WmsTiles.GetTimesAsync(Endpoint, cancellationToken), FrameCount);

    /// <summary>
    /// Builds a WinUIEx.Maps tile URL template for the radar at a specific scan time
    /// (or the latest scan when <paramref name="time"/> is null).
    /// </summary>
    public static string BuildTileUrl(DateTime? time) =>
        WmsTiles.BuildUrl(Endpoint, Layer, style: string.Empty, time);
}
