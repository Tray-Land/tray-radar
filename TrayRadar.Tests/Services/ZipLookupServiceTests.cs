using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class ZipLookupServiceTests
{
    [TestMethod]
    [DataRow("53202")]
    [DataRow("00501")]
    public void IsWellFormed_FiveDigits_ReturnsTrue(string zip)
    {
        bool result = ZipLookupService.IsWellFormed(zip);

        Assert.IsTrue(result);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "Null")]
    [DataRow("", DisplayName = "Empty")]
    [DataRow("5320", DisplayName = "Too short")]
    [DataRow("53202-1234", DisplayName = "ZIP+4")]
    [DataRow("5320a", DisplayName = "Letter")]
    [DataRow(" 5320", DisplayName = "Space")]
    [DataRow("５３２０２", DisplayName = "Full-width digits")]
    public void IsWellFormed_AnythingElse_ReturnsFalse(string? zip)
    {
        bool result = ZipLookupService.IsWellFormed(zip);

        Assert.IsFalse(result);
    }
}
