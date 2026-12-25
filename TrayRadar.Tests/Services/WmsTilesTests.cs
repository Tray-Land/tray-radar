using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class WmsTilesTests
{
    [TestMethod]
    public void ParseTimes_ListedTimes_AreReadAsUtc()
    {
        IReadOnlyList<DateTime> times = WmsTiles.ParseTimes(Capabilities(
            """<Dimension name="time" default="2026-12-25T04:56:37Z">2026-12-25T04:54:28.000Z, 2026-12-25T04:56:37.000Z</Dimension>"""));

        DateTime[] expected = [new(2026, 12, 25, 4, 54, 28, DateTimeKind.Utc), new(2026, 12, 25, 4, 56, 37, DateTimeKind.Utc)];
        CollectionAssert.AreEqual(expected, times.ToArray());
        Assert.IsTrue(times.All(time => time.Kind == DateTimeKind.Utc));
    }

    [TestMethod]
    public void ParseTimes_UnreadableEntry_IsSkipped()
    {
        IReadOnlyList<DateTime> times = WmsTiles.ParseTimes(Capabilities("""<Dimension name="time">soon,2026-12-25T04:56:37.000Z</Dimension>"""));

        Assert.HasCount(1, times);
    }

    [TestMethod]
    [DataRow("", DisplayName = "No dimension")]
    [DataRow("""<Dimension name="time"></Dimension>""", DisplayName = "Empty list")]
    [DataRow("""<Dimension name="elevation">2026-12-25T04:56:37.000Z</Dimension>""", DisplayName = "Another dimension")]
    public void ParseTimes_NoTimes_ReturnsEmpty(string dimension)
    {
        Assert.IsEmpty(WmsTiles.ParseTimes(Capabilities(dimension)));
    }

    private static string Capabilities(string dimension) =>
        $"""<WMS_Capabilities xmlns="http://www.opengis.net/wms"><Capability><Layer>{dimension}</Layer></Capability></WMS_Capabilities>""";
}
