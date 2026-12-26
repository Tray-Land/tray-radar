using System.Globalization;
using System.Text.Json;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

/// <summary>Uses responses saved from api.weather.gov on 2026-12-25, with the unused fields cut to keep them short.</summary>
[TestClass]
public class AlertServiceTests
{
    [TestMethod]
    public void Parse_SeveralAlerts_PutsTheMostSeriousFirst()
    {
        IReadOnlyList<WeatherAlert> alerts = AlertService.Parse(Load("alerts-several.json"));

        // Severity first, then urgency, then the newest. Unknown severity goes above Minor.
        string[] expected =
        [
            "Blizzard Warning",
            "Flash Flood Warning",
            "Flood Warning",
            "Flood Warning",
            "Flood Watch",
            "Wind Advisory",
            "Civil Emergency Message",
            "Small Craft Advisory",
        ];
        CollectionAssert.AreEqual(expected, alerts.Select(alert => alert.Event).ToArray());
    }

    [TestMethod]
    public void Parse_TestMessage_IsLeftOut()
    {
        string json = Load("alerts-several.json");
        Assert.Contains("Test Message", json);

        Assert.IsFalse(AlertService.Parse(json).Any(alert => alert.Event == "Test Message"));
    }

    [TestMethod]
    public void Parse_CancelledAlert_IsLeftOut()
    {
        string json = Load("alerts-several.json");
        Assert.Contains("Freeze Watch", json);

        Assert.IsFalse(AlertService.Parse(json).Any(alert => alert.Event == "Freeze Watch"));
    }

    [TestMethod]
    public void Parse_Alert_ReadsEveryField()
    {
        WeatherAlert alert = AlertService.Parse(Load("alerts-several.json")).First(a => a.Event == "Flash Flood Warning");

        Assert.AreEqual(AlertSeverity.Severe, alert.Severity);
        Assert.AreEqual(AlertUrgency.Immediate, alert.Urgency);
        Assert.AreEqual("NWS Gray ME", alert.Sender);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 24, 23, 34, 0, TimeSpan.FromHours(-5)), alert.Sent);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 24, 23, 34, 0, TimeSpan.FromHours(-5)), alert.Onset);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 25, 7, 15, 0, TimeSpan.FromHours(-5)), alert.Ends);
        Assert.IsNotNull(alert.Description);
        Assert.IsNotNull(alert.Instruction);
    }

    [TestMethod]
    [DataRow("FFWGYX\\n\\nThe National Weather Service", "The National Weather Service", DisplayName = "Routing code")]
    [DataRow("Storms\\nare moving in.", "Storms are moving in.", DisplayName = "An ordinary 6-letter word")]
    [DataRow("FFWGYX", "FFWGYX", DisplayName = "Nothing after the code")]
    public void Parse_Description_DropsOnlyARoutingCodeLine(string description, string expected)
    {
        WeatherAlert alert = AlertService.Parse(
            """{"features":[{"properties":{"status":"Actual","description":"DESCRIPTION"}}]}""".Replace("DESCRIPTION", description)).Single();

        Assert.AreEqual(expected, alert.Description);
    }

    [TestMethod]
    public void Parse_NoEndGiven_LeavesItUnknown()
    {
        // The message itself always expires, which isn't when the flood ends.
        Assert.IsTrue(AlertService.Parse(Load("alerts-several.json")).Any(a => a.Event == "Flood Warning" && a.Ends is null));
    }

    [TestMethod]
    public void Parse_NoActiveAlerts_ReturnsEmpty()
    {
        Assert.IsEmpty(AlertService.Parse(Load("alerts-none.json")));
    }

    [TestMethod]
    [DataRow("""{"title":"Service Unavailable","status":503}""", DisplayName = "Error document")]
    [DataRow("""{"features":null}""", DisplayName = "No list")]
    [DataRow("""{"features":[{"properties":null}]}""", DisplayName = "Alert without details")]
    [DataRow("null", DisplayName = "Null")]
    [DataRow("", DisplayName = "Empty")]
    [DataRow("<html></html>", DisplayName = "Not JSON")]
    public void Parse_AnythingElse_ThrowsInsteadOfLookingLikeNoAlerts(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => AlertService.Parse(json));
    }

    [TestMethod]
    public void Parse_OutOfBoundsResponse_Throws()
    {
        string json = Load("alerts-out-of-bounds.json");

        Assert.ThrowsExactly<JsonException>(() => AlertService.Parse(json));
    }

    [TestMethod]
    public void Parse_UnfamiliarSeverity_KeepsTheAlert()
    {
        IReadOnlyList<WeatherAlert> alerts = AlertService.Parse(
            """{"features":[{"properties":{"status":"Actual","severity":"Dire","urgency":"Soon"}}]}""");

        Assert.HasCount(1, alerts);
        Assert.AreEqual("Weather alert", alerts[0].Event);
        Assert.AreEqual(AlertSeverity.Unknown, alerts[0].Severity);
        Assert.AreEqual(AlertUrgency.Unknown, alerts[0].Urgency);
    }

    [TestMethod]
    public void BuildUrl_PreciseLocation_IsRoundedToTwoDecimals()
    {
        string url = AlertService.BuildUrl(39.123456, -94.567891);

        Assert.AreEqual("https://api.weather.gov/alerts/active?point=39.12,-94.57", url);
    }

    [TestMethod]
    public void BuildUrl_UnderCultureWithDecimalCommas_IsUnchanged()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.AreEqual("https://api.weather.gov/alerts/active?point=39.12,-94.5", AlertService.BuildUrl(39.12, -94.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static string Load(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));
}
