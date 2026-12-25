using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class WarningAreaServiceTests
{
    [TestMethod]
    public void BuildTileUrl_WithTime_AsksForOutlinesAtThatTime()
    {
        string url = WarningAreaService.BuildTileUrl(new DateTime(2026, 12, 25, 4, 56, 37, DateTimeKind.Utc));

        Assert.StartsWith("https://opengeo.ncep.noaa.gov/geoserver/wwa/warnings/ows?", url);
        Assert.Contains("&layers=warnings&styles=wwa_warnings&", url);
        Assert.Contains("&bbox={bbox-epsg-3857}&", url);
        Assert.EndsWith("&time=2026-12-25T04:56:37.000Z", url);
    }
}
