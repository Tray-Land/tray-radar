namespace TrayRadar.Services;

/// <summary>
/// Access to the NWS/NCEP radar mosaics (the data behind radar.weather.gov), served as WMS from
/// opengeo.ncep.noaa.gov: base reflectivity and precipitation type.
/// </summary>
internal static class RadarService
{
    /// <summary>Frames in the animation loop.</summary>
    public const int FrameCount = 10;

    public const string Attribution = "Radar: NOAA / National Weather Service";
    public static readonly Uri AttributionLink = new("https://radar.weather.gov/");

    /// <summary>
    /// Returns up to <see cref="FrameCount"/> recent frame timestamps (UTC, oldest first). Each view
    /// has its own, because the two mosaics' scan times differ by some seconds.
    /// </summary>
    public static async Task<IReadOnlyList<DateTime>> GetFrameTimesAsync(RadarView view, CancellationToken cancellationToken = default) =>
        FramePicker.Pick(await WmsTiles.GetTimesAsync(Endpoint(view), cancellationToken), FrameCount);

    /// <summary>
    /// Builds a WinUIEx.Maps tile URL template for the radar at a specific scan time
    /// (or the latest scan when <paramref name="time"/> is null).
    /// </summary>
    public static string BuildTileUrl(RadarView view, DateTime? time) =>
        WmsTiles.BuildUrl(Endpoint(view), Layer(view), style: string.Empty, time);

    private static string Layer(RadarView view) => view == RadarView.PrecipitationType ? "conus_pcpn_typ" : "conus_bref_qcd";

    private static string Endpoint(RadarView view) => $"https://opengeo.ncep.noaa.gov/geoserver/conus/{Layer(view)}/ows";
}
