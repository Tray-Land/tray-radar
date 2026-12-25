using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class RadarRegionTests
{
    [TestMethod]
    [DataRow(42.36, -71.06, "conus", DisplayName = "Boston")]
    [DataRow(24.56, -81.78, "conus", DisplayName = "Key West, also inside the Caribbean mosaic")]
    [DataRow(48.99, -122.75, "conus", DisplayName = "Blaine, Washington")]
    [DataRow(61.22, -149.89, "alaska", DisplayName = "Anchorage")]
    [DataRow(55.34, -131.65, "alaska", DisplayName = "Ketchikan")]
    [DataRow(71.29, -156.79, "alaska", DisplayName = "Utqiagvik")]
    [DataRow(21.31, -157.86, "hawaii", DisplayName = "Honolulu")]
    [DataRow(19.72, -155.08, "hawaii", DisplayName = "Hilo")]
    [DataRow(18.47, -66.11, "carib", DisplayName = "San Juan")]
    [DataRow(17.74, -64.71, "carib", DisplayName = "Saint Croix")]
    [DataRow(13.48, 144.75, "guam", DisplayName = "Hagatna")]
    [DataRow(15.18, 145.75, "guam", DisplayName = "Saipan")]
    public void Find_InACoveredPlace_ReturnsItsRegion(double lat, double lon, string id)
    {
        RadarRegion? region = RadarRegion.Find(lat, lon);

        Assert.AreEqual(id, region?.Id);
    }

    [TestMethod]
    [DataRow(51.51, -0.13, DisplayName = "London")]
    [DataRow(19.43, -99.13, DisplayName = "Mexico City")]
    [DataRow(23.11, -82.37, DisplayName = "Havana, inside two mosaics")]
    [DataRow(18.47, -69.90, DisplayName = "Santo Domingo, inside the Caribbean mosaic")]
    [DataRow(-14.27, -170.70, DisplayName = "Pago Pago")]
    [DataRow(35.68, 139.69, DisplayName = "Tokyo")]
    public void Find_OutsideEveryRegion_ReturnsNull(double lat, double lon)
    {
        Assert.IsNull(RadarRegion.Find(lat, lon));
    }

    [TestMethod]
    public void ForHome_WithoutACoveredLocation_IsTheLower48()
    {
        Assert.AreSame(RadarRegion.Conus, RadarRegion.ForHome(null));
        Assert.AreSame(RadarRegion.Conus, RadarRegion.ForHome((51.51, -0.13)));
        Assert.AreSame(RadarRegion.Hawaii, RadarRegion.ForHome((21.31, -157.86)));
    }

    [TestMethod]
    public void Tiles_OfEveryRegion_HoldItsWholeCoverage()
    {
        foreach (RadarRegion region in RadarRegion.All)
        {
            Assert.IsTrue(region.Tiles.Contains(region.Coverage.South, region.Coverage.West), region.Id);
            Assert.IsTrue(region.Tiles.Contains(region.Coverage.North, region.Coverage.East), region.Id);
        }
    }
}
