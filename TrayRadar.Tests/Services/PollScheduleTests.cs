using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class PollScheduleTests
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(2);

    [TestMethod]
    [DataRow(0, 120, DisplayName = "Success: the normal interval")]
    [DataRow(1, 30)]
    [DataRow(2, 60)]
    [DataRow(3, 120)]
    [DataRow(5, 480)]
    [DataRow(6, 600, DisplayName = "Capped at 10 minutes")]
    [DataRow(1000, 600, DisplayName = "No overflow")]
    public void NextDelay_AfterFailures_RetriesSoonThenBacksOff(int failures, int expectedSeconds)
    {
        Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), PollSchedule.NextDelay(s_interval, failures));
    }
}
