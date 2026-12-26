using System.Net;

namespace TrayRadar.Services;

/// <summary>Where a point's hourly forecast is. Worth saving, because it rarely changes.</summary>
internal sealed record ForecastAddress(string PointUrl, string HourlyUrl);

/// <summary>
/// Keeps the last forecast in memory, so showing it again soon doesn't download it again, and
/// remembers the hourly forecast's address between runs.
/// </summary>
internal sealed class ForecastCache(
    Func<string, CancellationToken, Task<string>> download,
    Func<ForecastAddress?> loadAddress,
    Action<ForecastAddress?> saveAddress,
    TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private (string PointUrl, IReadOnlyList<ForecastHour> Hours, DateTimeOffset At)? _last;

    /// <summary>Returns the forecast for a point. Throws when it can't be read and there's no recent copy.</summary>
    public async Task<IReadOnlyList<ForecastHour>> GetAsync(string pointUrl, CancellationToken cancellationToken)
    {
        if (_last is { } last && last.PointUrl == pointUrl && time.GetUtcNow() - last.At < Lifetime)
        {
            return last.Hours;
        }

        IReadOnlyList<ForecastHour> hours = await DownloadAsync(pointUrl, cancellationToken);
        _last = (pointUrl, hours, time.GetUtcNow());
        return hours;
    }

    private async Task<IReadOnlyList<ForecastHour>> DownloadAsync(string pointUrl, CancellationToken cancellationToken)
    {
        if (loadAddress() is { } saved && saved.PointUrl == pointUrl)
        {
            try
            {
                return ForecastService.ParseHours(await download(saved.HourlyUrl, cancellationToken));
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                // The Weather Service has moved this point to another part of its grid.
                saveAddress(null);
            }
        }

        string hourlyUrl = ForecastService.ParseHourlyUrl(await download(pointUrl, cancellationToken));
        saveAddress(new ForecastAddress(pointUrl, hourlyUrl));
        return ForecastService.ParseHours(await download(hourlyUrl, cancellationToken));
    }
}
