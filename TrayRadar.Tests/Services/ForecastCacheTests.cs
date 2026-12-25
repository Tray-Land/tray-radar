using System.Net;
using TrayRadar.Services;

namespace TrayRadar.Tests.Services;

[TestClass]
public class ForecastCacheTests
{
    private const string Point = "https://api.weather.gov/points/39.74,-104.99";
    private const string Hourly = "https://api.weather.gov/gridpoints/BOU/63,62/forecast/hourly";

    private readonly List<string> _requests = [];
    private readonly Clock _clock = new();
    private ForecastAddress? _saved;
    private HttpStatusCode? _hourlyError;

    [TestMethod]
    public async Task GetAsync_FirstTime_LooksUpAndSavesTheAddress()
    {
        await CreateCache().GetAsync(Point, default);

        CollectionAssert.AreEqual(new[] { Point, Hourly }, _requests);
        Assert.AreEqual(new ForecastAddress(Point, Hourly), _saved);
    }

    [TestMethod]
    public async Task GetAsync_Soon_DownloadsNothing()
    {
        ForecastCache cache = CreateCache();
        await cache.GetAsync(Point, default);
        _requests.Clear();
        _clock.Now += ForecastCache.Lifetime - TimeSpan.FromSeconds(1);

        await cache.GetAsync(Point, default);

        Assert.IsEmpty(_requests);
    }

    [TestMethod]
    public async Task GetAsync_Expired_DownloadsOnlyTheHours()
    {
        ForecastCache cache = CreateCache();
        await cache.GetAsync(Point, default);
        _requests.Clear();
        _clock.Now += ForecastCache.Lifetime;

        await cache.GetAsync(Point, default);

        CollectionAssert.AreEqual(new[] { Hourly }, _requests);
    }

    [TestMethod]
    public async Task GetAsync_AnotherPoint_LooksItUp()
    {
        const string other = "https://api.weather.gov/points/44.31,-69.78";
        ForecastCache cache = CreateCache();
        await cache.GetAsync(Point, default);
        _requests.Clear();

        await cache.GetAsync(other, default);

        CollectionAssert.AreEqual(new[] { other, Hourly }, _requests);
    }

    [TestMethod]
    public async Task GetAsync_SavedAddressIsGone_LooksItUpAgain()
    {
        const string old = "https://api.weather.gov/gridpoints/BOU/1,1/forecast/hourly";
        _saved = new ForecastAddress(Point, old);

        await CreateCache().GetAsync(Point, default);

        CollectionAssert.AreEqual(new[] { old, Point, Hourly }, _requests);
        Assert.AreEqual(new ForecastAddress(Point, Hourly), _saved);
    }

    [TestMethod]
    public async Task GetAsync_ExpiredAndFailing_ThrowsAndKeepsTheAddress()
    {
        ForecastCache cache = CreateCache();
        await cache.GetAsync(Point, default);
        _clock.Now += ForecastCache.Lifetime;
        _hourlyError = HttpStatusCode.InternalServerError;

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => cache.GetAsync(Point, default));
        Assert.AreEqual(new ForecastAddress(Point, Hourly), _saved);
    }

    private ForecastCache CreateCache() => new(Download, () => _saved, address => _saved = address, _clock);

    private Task<string> Download(string url, CancellationToken cancellationToken)
    {
        _requests.Add(url);
        if (url.Contains("/points/", StringComparison.Ordinal))
        {
            return Task.FromResult(Load("forecast-point.json"));
        }

        HttpStatusCode? error = url == Hourly ? _hourlyError : HttpStatusCode.NotFound;
        return error is null
            ? Task.FromResult(Load("forecast-hourly.json"))
            : Task.FromException<string>(new HttpRequestException("Failed", null, error));
    }

    private static string Load(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 25, 20, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
