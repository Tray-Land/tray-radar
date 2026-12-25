using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class ScanAgeTests
{
    private static readonly DateTime s_fetched = new(2026, 12, 25, 15, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    [DataRow(-300, "just now")]
    [DataRow(0, "just now")]
    [DataRow(59, "just now")]
    [DataRow(60, "1 min ago")]
    [DataRow(119, "1 min ago")]
    [DataRow(180, "3 min ago")]
    [DataRow(3599, "59 min ago")]
    [DataRow(3600, "1 hr ago")]
    [DataRow(7199, "1 hr ago")]
    [DataRow(93600, "26 hr ago")]
    public void Describe_AnyAge_RoundsDownToTheLargestUnit(int seconds, string expected)
    {
        Assert.AreEqual(expected, ScanAge.Describe(TimeSpan.FromSeconds(seconds)));
    }

    [TestMethod]
    [DataRow(-5, false)]
    [DataRow(4, false)]
    [DataRow(15, false)]
    [DataRow(16, true)]
    [DataRow(1500, true)]
    public void IsDelayed_NewestScanThisManyMinutesOldWhenFetched_IsTrueOnlyPast15(int minutes, bool expected)
    {
        Assert.AreEqual(expected, ScanAge.IsDelayed(s_fetched.AddMinutes(-minutes), s_fetched));
    }
}
