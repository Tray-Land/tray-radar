using System.Globalization;
using System.Text.Json;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

/// <summary>Uses responses saved from api.weather.gov for Denver on 2026-12-25, with the unused fields cut.</summary>
[TestClass]
public class ForecastServiceTests
{
    private static readonly TimeSpan Denver = TimeSpan.FromHours(-7);

    [TestMethod]
    public void BuildPointUrl_Location_IsRoundedWithPeriods()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.AreEqual("https://api.weather.gov/points/39.74,-104.99", ForecastService.BuildPointUrl(39.739236, -104.990251));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void ParseHourlyUrl_PointResponse_ReturnsTheAddress() =>
        Assert.AreEqual(
            "https://api.weather.gov/gridpoints/BOU/63,62/forecast/hourly",
            ForecastService.ParseHourlyUrl(Load("forecast-point.json")));

    [TestMethod]
    public void ParseHours_HourlyResponse_ReadsEveryField()
    {
        IReadOnlyList<ForecastHour> hours = ForecastService.ParseHours(Load("forecast-hourly.json"));

        Assert.HasCount(8, hours);
        Assert.AreEqual(new ForecastHour(At(13), At(14), 49, "F", 0, "Mostly Cloudy"), hours[0]);
    }

    [TestMethod]
    public void ParseHours_NoChanceGiven_IsNull()
    {
        const string json = """
            {"properties":{"periods":[{"startTime":"2026-12-25T13:00:00-07:00","endTime":"2026-12-25T14:00:00-07:00",
            "temperature":49,"temperatureUnit":"F","probabilityOfPrecipitation":{"value":null}}]}}
            """;

        Assert.IsNull(ForecastService.ParseHours(json)[0].PrecipitationChance);
    }

    [TestMethod]
    [DataRow("""{"title":"Unexpected Problem","status":500}""")]
    [DataRow("""{"properties":{}}""")]
    [DataRow("""{"properties":{"periods":[{"temperature":49}]}}""")]
    public void ParseHours_NotAForecast_Throws(string json) =>
        Assert.ThrowsExactly<JsonException>(() => ForecastService.ParseHours(json));

    [TestMethod]
    public void SelectHours_PartwayThroughAnHour_StartsWithIt()
    {
        IReadOnlyList<ForecastHour> hours = ForecastService.ParseHours(Load("forecast-hourly.json"));

        IReadOnlyList<ForecastHour> selected = ForecastService.SelectHours(hours, At(15).AddMinutes(30), 3);

        CollectionAssert.AreEqual(new[] { At(15), At(16), At(17) }, selected.Select(hour => hour.Start).ToArray());
    }

    [TestMethod]
    public void SelectHours_OnTheHour_DropsTheOneThatEnded()
    {
        IReadOnlyList<ForecastHour> hours = ForecastService.ParseHours(Load("forecast-hourly.json"));

        Assert.AreEqual(At(14), ForecastService.SelectHours(hours, At(14), 6)[0].Start);
    }

    [TestMethod]
    public void SelectHours_AllPassed_IsEmpty()
    {
        IReadOnlyList<ForecastHour> hours = ForecastService.ParseHours(Load("forecast-hourly.json"));

        Assert.IsEmpty(ForecastService.SelectHours(hours, At(13).AddDays(1), 6));
    }

    [TestMethod]
    [DataRow("en-US", "3 PM")]
    [DataRow("de-DE", "15:00")]
    public void HourLabel_Culture_UsesItsClock(string culture, string expected) =>
        Assert.AreEqual(expected, ForecastService.HourLabel(new DateTime(2026, 12, 25, 15, 0, 0), new CultureInfo(culture)));

    private static DateTimeOffset At(int hour) => new(2026, 12, 25, hour, 0, 0, Denver);

    private static string Load(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));
}
