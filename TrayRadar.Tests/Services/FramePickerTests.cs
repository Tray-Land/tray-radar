using System.Globalization;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class FramePickerTests
{
    private const int MaxFrames = 10;

    // The scan times NOAA listed on 2026-12-25 at 04:21 UTC. The gaps run from 1:33 to 2:37.
    private const string RecordedScans = """
        02:22:07 02:24:10 02:26:00 02:28:06 02:29:54 02:32:01 02:34:15 02:36:14 02:37:49 02:39:59
        02:42:11 02:43:59 02:46:00 02:48:11 02:50:06 02:52:03 02:54:10 02:56:13 02:58:14 02:59:56
        03:02:01 03:03:48 03:06:08 03:08:07 03:09:56 03:12:10 03:13:59 03:15:59 03:18:03 03:19:37
        03:22:14 03:23:56 03:26:05 03:27:42 03:30:02 03:31:52 03:34:10 03:35:54 03:38:05 03:39:54
        03:42:02 03:44:01 03:45:58 03:47:59 03:50:05 03:51:58 03:54:12 03:55:59 03:58:04 03:59:50
        04:02:00 04:04:12 04:06:02 04:08:00 04:10:09 04:12:11 04:13:57 04:15:58 04:17:54 04:20:11
        """;

    // Enough scans to fill the loop, and short enough to slide along the recorded list.
    private const int WindowLength = 40;

    private static readonly DateTime[] s_scans = Times(RecordedScans);

    [TestMethod]
    public void Pick_RecordedScans_ReturnsScanNearestEachMarkPlusNewest()
    {
        IReadOnlyList<DateTime> picked = FramePicker.Pick(s_scans, MaxFrames);

        DateTime[] expected = Times(
            "03:30:02 03:35:54 03:42:02 03:47:59 03:54:12 03:59:50 04:06:02 04:12:11 04:17:54 04:20:11");
        CollectionAssert.AreEqual(expected, picked.ToArray());
    }

    [TestMethod]
    public void Pick_AsEachScanArrives_ChangesAtMostTwoFrames()
    {
        for (int start = 0; start + WindowLength < s_scans.Length; start++)
        {
            // Like NOAA's list: a new scan joins at the end as the oldest one leaves.
            IReadOnlyList<DateTime> before = FramePicker.Pick(s_scans.Skip(start).Take(WindowLength), MaxFrames);
            IReadOnlyList<DateTime> after = FramePicker.Pick(s_scans.Skip(start + 1).Take(WindowLength), MaxFrames);

            DateTime newScan = s_scans[start + WindowLength];
            CollectionAssert.AreEqual(new[] { newScan }, after.Except(before).ToArray(), $"Added at {newScan:T}");
            Assert.HasCount(1, before.Except(after), $"Removed at {newScan:T}");
        }
    }

    [TestMethod]
    public void Pick_AnyNumberOfScans_EndsWithNewestInOrder()
    {
        for (int count = 1; count <= s_scans.Length; count++)
        {
            IReadOnlyList<DateTime> picked = FramePicker.Pick(s_scans.Take(count), MaxFrames);

            Assert.AreEqual(s_scans[count - 1], picked[^1]);
            Assert.IsLessThanOrEqualTo(MaxFrames, picked.Count);
            CollectionAssert.AreEqual(picked.Distinct().Order().ToArray(), picked.ToArray());
        }
    }

    [TestMethod]
    public void Pick_NoScans_ReturnsNothing()
    {
        IReadOnlyList<DateTime> picked = FramePicker.Pick([], MaxFrames);

        Assert.IsEmpty(picked);
    }

    [TestMethod]
    public void Pick_SingleScan_ReturnsIt()
    {
        DateTime[] scans = Times("04:01:30");

        IReadOnlyList<DateTime> picked = FramePicker.Pick(scans, MaxFrames);

        CollectionAssert.AreEqual(scans, picked.ToArray());
    }

    [TestMethod]
    public void Pick_ScansWithGap_SkipsMarksWithoutScans()
    {
        DateTime[] scans = Times("03:00:05 03:02:00 03:04:10 03:06:03 03:40:20 03:41:55 03:44:00");

        IReadOnlyList<DateTime> picked = FramePicker.Pick(scans, MaxFrames);

        CollectionAssert.AreEqual(Times("03:00:05 03:06:03 03:41:55 03:44:00"), picked.ToArray());
    }

    [TestMethod]
    public void Pick_UnorderedScans_ReturnsOldestFirst()
    {
        DateTime[] scans = Times("03:12:00 03:00:00 03:06:00");

        IReadOnlyList<DateTime> picked = FramePicker.Pick(scans, MaxFrames);

        CollectionAssert.AreEqual(Times("03:00:00 03:06:00 03:12:00"), picked.ToArray());
    }

    [TestMethod]
    [DataRow("03:00 03:06 03:12", 2, "03:06 03:12 03:14", false, 2, DisplayName = "Newest follows the new scan")]
    [DataRow("03:00 03:06 03:12", 1, "03:06 03:12 03:14", false, 0, DisplayName = "Older frame stays on its scan")]
    [DataRow("03:00 03:06 03:12", 0, "03:06 03:12 03:14", false, 0, DisplayName = "Aged-out frame moves to the oldest left")]
    [DataRow("03:00 03:06 03:12", 1, "03:06 03:12 03:14", true, 0, DisplayName = "Playing loop stays on its scan")]
    [DataRow("03:00 03:06 03:12", 2, "03:06 03:12 03:14", true, 1, DisplayName = "Playing loop on the last frame doesn't skip the new one")]
    [DataRow("03:06 03:12 03:14", 2, "03:06 03:12 03:16", true, 2, DisplayName = "Playing loop doesn't repeat a frame when the last is replaced")]
    [DataRow("03:00 03:06 03:12", 1, "02:00 02:06", false, 1, DisplayName = "Only older frames left moves to the newest")]
    [DataRow("03:00 03:06", 1, "", false, -1, DisplayName = "No frames left")]
    [DataRow("", -1, "03:00 03:06", false, 1, DisplayName = "First load shows the newest")]
    [DataRow("", -1, "03:00 03:06", true, 1, DisplayName = "First load while playing shows the newest")]
    public void SelectAfterChange_FrameListChanges_ReturnsFrameToShow(
        string oldTimes, int oldIndex, string newTimes, bool isPlaying, int expected)
    {
        int selected = FramePicker.SelectAfterChange(Frames(oldTimes), oldIndex, Frames(newTimes), isPlaying);

        Assert.AreEqual(expected, selected);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SelectAfterChange_UnknownScanTime_ReturnsNewest(bool isPlaying)
    {
        int selected = FramePicker.SelectAfterChange([null], 0, Frames("03:00 03:06"), isPlaying);

        Assert.AreEqual(1, selected);
    }

    [TestMethod]
    [DataRow("03:00:00 03:06:00 03:12:00", "03:06:08", 1, DisplayName = "Scan some seconds earlier")]
    [DataRow("03:00:11 03:06:02 03:12:14", "03:06:00", 1, DisplayName = "Scan some seconds later")]
    [DataRow("03:06:00 03:12:00", "02:30:00", 0, DisplayName = "Before every frame")]
    [DataRow("03:06:00 03:12:00", "04:00:00", 1, DisplayName = "After every frame")]
    [DataRow("", "03:06:00", -1, DisplayName = "No frames")]
    public void SelectNearest_KnownScanTimes_ReturnsClosestFrame(string times, string time, int expected)
    {
        int selected = FramePicker.SelectNearest(Frames(times), Times(time)[0]);

        Assert.AreEqual(expected, selected);
    }

    [TestMethod]
    public void SelectNearest_UnknownScanTime_ReturnsNewest()
    {
        int selected = FramePicker.SelectNearest([null], Times("03:06:00")[0]);

        Assert.AreEqual(0, selected);
    }

    private static DateTime?[] Frames(string times) => [.. Times(times).Select(time => (DateTime?)time)];

    private static DateTime[] Times(string times) =>
    [
        .. times.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(time => DateTime.Parse($"2026-12-25T{time}Z", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal)),
    ];
}
