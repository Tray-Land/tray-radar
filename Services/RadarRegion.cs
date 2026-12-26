namespace TrayRadar.Services;

/// <summary>A rectangle of latitudes and longitudes. None of the ones used here cross the 180th meridian.</summary>
internal readonly record struct GeoBox(double West, double South, double East, double North)
{
    public bool Contains(double lat, double lon) => lat >= South && lat <= North && lon >= West && lon <= East;
}

/// <summary>One of the areas NOAA publishes a radar mosaic for.</summary>
/// <param name="Id">The region's name in NOAA's layer names and addresses.</param>
/// <param name="Coverage">
/// Where a home location is accepted. Drawn close around the land, because the mosaics reach far
/// past it (and overlap). Keep in sync with tools/Build-ZipData.ps1.
/// </param>
/// <param name="Tiles">The bounds of the mosaic, outside which there's nothing to ask for.</param>
internal sealed record RadarRegion(string Id, GeoBox Coverage, GeoBox Tiles)
{
    public static RadarRegion Conus { get; } = new("conus", new(-125.0, 24.4, -66.9, 49.5), new(-130, 20, -60, 55));

    public static RadarRegion Alaska { get; } = new("alaska", new(-176, 51, -129.9, 72), new(-176, 50, -126, 72));

    public static RadarRegion Hawaii { get; } = new("hawaii", new(-161, 18.5, -154.5, 22.5), new(-164, 15, -151, 26));

    /// <summary>Puerto Rico and the U.S. Virgin Islands.</summary>
    public static RadarRegion Caribbean { get; } = new("carib", new(-68.2, 17.5, -64.4, 18.8), new(-90, 10, -60, 25));

    /// <summary>Guam and the Northern Mariana Islands.</summary>
    public static RadarRegion Guam { get; } = new("guam", new(144.4, 13, 146.1, 15.5), new(140, 9, 150, 18));

    public static RadarRegion[] All { get; } = [Conus, Alaska, Hawaii, Caribbean, Guam];

    /// <summary>Returns the region covering a point, or null if the app doesn't cover it.</summary>
    public static RadarRegion? Find(double lat, double lon) => All.FirstOrDefault(region => region.Coverage.Contains(lat, lon));

    /// <summary>The region whose radar to show for a home location: the lower 48 if there's none.</summary>
    public static RadarRegion ForHome((double Lat, double Lon)? home) =>
        home is { } point ? Find(point.Lat, point.Lon) ?? Conus : Conus;
}
