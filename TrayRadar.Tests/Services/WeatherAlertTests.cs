using System.Globalization;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class WeatherAlertTests
{
    // Friday, in the machine's own time zone, because alert times are shown in local time.
    private static readonly DateTimeOffset s_now = Local(25, 8, 0);

    private CultureInfo _originalCulture = CultureInfo.CurrentCulture;

    [TestInitialize]
    public void UseFixedCulture()
    {
        _originalCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    [TestCleanup]
    public void RestoreCulture() => CultureInfo.CurrentCulture = _originalCulture;

    [TestMethod]
    public void DescribeTiming_EndingToday_ShowsOnlyTheTime()
    {
        WeatherAlert alert = Alert(onset: Local(25, 6, 0), ends: Local(25, 19, 15));

        Assert.AreEqual("Until 19:15", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeTiming_EndingWithinAWeek_AddsTheDay()
    {
        WeatherAlert alert = Alert(onset: null, ends: Local(26, 7, 0));

        Assert.AreEqual("Until Sat 07:00", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeTiming_EndingAWeekAway_AddsTheDate()
    {
        // The same weekday next week, so the day's name alone would read as today.
        WeatherAlert alert = Alert(onset: null, ends: s_now.AddDays(7));

        Assert.AreEqual("Until Jan 1, 08:00", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeTiming_NotStartedYet_ShowsWhenItStarts()
    {
        WeatherAlert alert = Alert(onset: Local(25, 18, 0), ends: Local(26, 7, 0));

        Assert.AreEqual("18:00 to Sat 07:00", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeTiming_NotStartedYetWithNoEnd_ShowsOnlyTheStart()
    {
        WeatherAlert alert = Alert(onset: Local(25, 18, 0), ends: null);

        Assert.AreEqual("From 18:00", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeTiming_WithNoEnd_DoesNotInventOne()
    {
        WeatherAlert alert = Alert(onset: Local(25, 6, 0), ends: null);

        Assert.AreEqual("In effect now", alert.DescribeTiming(s_now));
    }

    [TestMethod]
    public void DescribeSource_WithTimeAndOffice_ShowsBoth()
    {
        WeatherAlert alert = Alert(null, null) with { Sent = Local(24, 22, 6), Sender = "NWS Gray ME" };

        Assert.AreEqual("Issued Thu 22:06 by NWS Gray ME", alert.DescribeSource(s_now));
    }

    [TestMethod]
    public void DescribeSource_WithNeither_ReturnsNull()
    {
        Assert.IsNull(Alert(null, null).DescribeSource(s_now));
    }

    [TestMethod]
    public void Reflow_WrappedParagraph_JoinsItsLines()
    {
        string? text = WeatherAlert.Reflow("Inexperienced mariners, especially those operating smaller\nvessels, should avoid navigating.");

        Assert.AreEqual("Inexperienced mariners, especially those operating smaller vessels, should avoid navigating.", text);
    }

    [TestMethod]
    [DataRow("* WHAT...Seas 9 ft.\n\n* WHERE...The coast.", DisplayName = "Paragraphs")]
    [DataRow("Details:\n- Flood stage is 10 feet.\n- It crests tonight.", DisplayName = "Dash list")]
    [DataRow("Bullets:\n* One.\n* Two.", DisplayName = "Bullets")]
    [DataRow("* Flash Flood Warning for...\nKennebec County...\nOxford County.", DisplayName = "Area list")]
    [DataRow("Location    Stage   Crest\nMercer      6.0     15.1", DisplayName = "Table")]
    public void Reflow_DeliberateBreaks_AreKept(string text)
    {
        Assert.AreEqual(text, WeatherAlert.Reflow(text));
    }

    [TestMethod]
    public void Reflow_WindowsLineEndings_AreHandled()
    {
        Assert.AreEqual("one two\n\nthree", WeatherAlert.Reflow("one\r\ntwo\r\n\r\nthree\r\n"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" \n ")]
    public void Reflow_NoText_ReturnsNull(string? text)
    {
        Assert.IsNull(WeatherAlert.Reflow(text));
    }

    private static WeatherAlert Alert(DateTimeOffset? onset, DateTimeOffset? ends) =>
        new() { Event = "Winter Storm Warning", Onset = onset, Ends = ends };

    private static DateTimeOffset Local(int day, int hour, int minute) =>
        new(new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local));
}
