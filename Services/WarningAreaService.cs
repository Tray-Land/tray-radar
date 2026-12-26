namespace TrayRadar.Services;

/// <summary>
/// Map tiles outlining the National Weather Service's short-lived warnings: tornado, severe
/// thunderstorm, flash flood, snow squall and special marine. Other alerts, such as winter storm
/// warnings, aren't in this layer; <see cref="AlertService"/> covers those.
/// </summary>
internal static class WarningAreaService
{
    private const string Layer = "warnings";
    private const string Endpoint = "https://opengeo.ncep.noaa.gov/geoserver/wwa/" + Layer + "/ows";

    // Outlines only. The default style fills the areas, which hides the radar inside them and draws
    // severe thunderstorm and special marine warnings in the same color.
    private const string OutlineStyle = "wwa_warnings";

    /// <summary>Returns when the warnings were last updated (UTC). Throws if that can't be read.</summary>
    public static async Task<DateTime> GetLatestTimeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<DateTime> times = await WmsTiles.GetTimesAsync(Endpoint, cancellationToken);
        return times.Count > 0 ? times.Max() : throw new InvalidDataException("The warning layer lists no times.");
    }

    /// <summary>Builds a WinUIEx.Maps tile URL template for the warnings in effect at a listed time.</summary>
    public static string BuildTileUrl(DateTime time) => WmsTiles.BuildUrl(Endpoint, Layer, OutlineStyle, time);
}
