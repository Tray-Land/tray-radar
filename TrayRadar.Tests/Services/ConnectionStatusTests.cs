using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class ConnectionStatusTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Describe_EverythingLoaded_ShowsNothing(bool isOnline)
    {
        Assert.IsNull(ConnectionStatus.Describe(
            radarFailed: false, radarDelayed: false, warningAreasFailed: false, AlertProblem.None, isOnline));
    }

    [TestMethod]
    [DataRow(false, false, "CheckFailed", "Can't check for weather alerts")]
    [DataRow(false, false, "NotCovered", "Weather alerts aren't available here")]
    [DataRow(false, true, "None", "Can't update warnings on the map")]
    [DataRow(false, true, "CheckFailed", "Can't check for weather alerts")]
    [DataRow(false, true, "NotCovered", "Can't update warnings on the map")]
    [DataRow(true, false, "None", "Can't reach the radar service")]
    [DataRow(true, true, "NotCovered", "Can't reach the radar service")]
    [DataRow(true, true, "CheckFailed", "Can't reach the weather services")]
    public void Describe_ServiceProblemWhileOnline_SaysWhatIsMissing(
        bool radarFailed, bool warningAreasFailed, string alerts, string expectedTitle)
    {
        (string Title, string Message)? notice = ConnectionStatus.Describe(
            radarFailed, radarDelayed: false, warningAreasFailed, Enum.Parse<AlertProblem>(alerts), isOnline: true);

        Assert.AreEqual(expectedTitle, notice?.Title);
    }

    [TestMethod]
    [DataRow(false, false, "None", "Radar data is delayed")]
    [DataRow(false, false, "NotCovered", "Radar data is delayed")]
    [DataRow(false, false, "CheckFailed", "Can't check for weather alerts")]
    [DataRow(false, true, "None", "Can't update warnings on the map")]
    [DataRow(true, false, "None", "Can't reach the radar service")]
    public void Describe_RadarDelayed_YieldsOnlyToDataThatCouldNotBeFetched(
        bool radarFailed, bool warningAreasFailed, string alerts, string expectedTitle)
    {
        (string Title, string Message)? notice = ConnectionStatus.Describe(
            radarFailed, radarDelayed: true, warningAreasFailed, Enum.Parse<AlertProblem>(alerts), isOnline: true);

        Assert.AreEqual(expectedTitle, notice?.Title);
    }

    [TestMethod]
    [DataRow(true, false, "None")]
    [DataRow(false, true, "None")]
    [DataRow(false, false, "CheckFailed")]
    public void Describe_AnythingFailedWhileOffline_BlamesTheConnection(bool radarFailed, bool warningAreasFailed, string alerts)
    {
        (string Title, string Message)? notice = ConnectionStatus.Describe(
            radarFailed, radarDelayed: true, warningAreasFailed, Enum.Parse<AlertProblem>(alerts), isOnline: false);

        Assert.AreEqual("No internet connection", notice?.Title);
    }
}
