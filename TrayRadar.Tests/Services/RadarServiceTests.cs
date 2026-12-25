using System.Globalization;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class RadarServiceTests
{
    [TestMethod]
    [DataRow(RadarView.Strength, "conus_bref_qcd")]
    [DataRow(RadarView.PrecipitationType, "conus_pcpn_typ")]
    public void BuildTileUrl_ForEachView_AsksForItsLayer(RadarView view, string layer)
    {
        string url = RadarService.BuildTileUrl(RadarRegion.Conus, view, null);

        Assert.StartsWith($"https://opengeo.ncep.noaa.gov/geoserver/conus/{layer}/ows?", url);
        Assert.Contains($"&layers={layer}&", url);
    }

    [TestMethod]
    [DataRow("alaska")]
    [DataRow("hawaii")]
    [DataRow("carib")]
    [DataRow("guam")]
    public void BuildTileUrl_ForEachRegion_AsksForItsMosaic(string id)
    {
        RadarRegion region = RadarRegion.All.Single(r => r.Id == id);

        string url = RadarService.BuildTileUrl(region, RadarView.PrecipitationType, null);

        Assert.StartsWith($"https://opengeo.ncep.noaa.gov/geoserver/{id}/{id}_pcpn_typ/ows?", url);
        Assert.Contains($"&layers={id}_pcpn_typ&", url);
    }

    [TestMethod]
    public void BuildTileUrl_WithUtcTime_AddsTimeInServiceFormat()
    {
        DateTime scan = new(2026, 12, 25, 4, 20, 11, DateTimeKind.Utc);

        string url = RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, scan);

        StringAssert.EndsWith(url, "&time=2026-12-25T04:20:11.000Z");
    }

    [TestMethod]
    public void BuildTileUrl_WithLocalTime_ConvertsToUtc()
    {
        DateTime scan = new(2026, 12, 25, 4, 20, 11, DateTimeKind.Utc);

        string url = RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, scan.ToLocalTime());

        Assert.AreEqual(RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, scan), url);
    }

    [TestMethod]
    [DataRow("fi-FI", DisplayName = "Finnish: periods between time parts")]
    [DataRow("ar-SA", DisplayName = "Saudi Arabia: Um Al Qura calendar")]
    [DataRow("th-TH", DisplayName = "Thai: Buddhist calendar")]
    public void BuildTileUrl_UnderOtherCulture_IsUnchanged(string culture)
    {
        DateTime scan = new(2026, 12, 25, 4, 20, 11, DateTimeKind.Utc);
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            string url = RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, scan);

            StringAssert.EndsWith(url, "&time=2026-12-25T04:20:11.000Z");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void BuildTileUrl_WithoutTime_AsksForLatestScan()
    {
        string url = RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, null);

        Assert.DoesNotContain("time=", url);
    }

    [TestMethod]
    public void BuildTileUrl_Always_KeepsBoundingBoxPlaceholder()
    {
        string url = RadarService.BuildTileUrl(RadarRegion.Conus, RadarView.Strength, null);

        Assert.Contains("&bbox={bbox-epsg-3857}&", url);
    }
}
