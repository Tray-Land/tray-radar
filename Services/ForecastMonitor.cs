using Microsoft.UI.Dispatching;

namespace TrayRadar.Services;

/// <summary>
/// Keeps the next few hours of forecast for the home location current while the flyout is visible.
/// Call <see cref="Start"/> when it shows and <see cref="Stop"/> when it hides.
/// </summary>
internal sealed class ForecastMonitor
{
    private const int HourCount = 6;

    // How often passed hours are dropped. The cache decides when that means a download.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    // Static so rebuilding the window doesn't download the forecast again.
    private static readonly ForecastCache s_cache = new(
        (url, cancellationToken) => NoaaHttp.Client.GetStringAsync(url, cancellationToken),
        () => SettingsService.ForecastAddress,
        address => SettingsService.ForecastAddress = address,
        TimeProvider.System);

    private readonly ForegroundPoller _poller;
    private string? _pointUrl = GetPointUrl();
    private bool _isStarted;

    public ForecastMonitor(DispatcherQueue dispatcher)
    {
        _poller = new ForegroundPoller(dispatcher, CheckInterval, CheckAsync);
        _poller.Failed += (_, ex) =>
        {
            System.Diagnostics.Debug.WriteLine($"Forecast check failed: {ex.Message}");
            Update([]);
        };
    }

    /// <summary>Raised on the UI thread when <see cref="Hours"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The hour in progress and those after it, or empty when there's nothing to show.</summary>
    public IReadOnlyList<ForecastHour> Hours { get; private set; } = [];

    public void Start()
    {
        _isStarted = true;
        if (SettingsService.ShowForecast)
        {
            _poller.Start();
        }
    }

    public void Stop()
    {
        _isStarted = false;
        _poller.Stop();
    }

    /// <summary>Applies the "show forecast" setting. Turned off, nothing is requested.</summary>
    public void OnSettingChanged()
    {
        if (!SettingsService.ShowForecast)
        {
            _poller.Stop();
            Update([]);
            return;
        }

        _poller.Restart();
        if (_isStarted)
        {
            _poller.Start();
        }
    }

    /// <summary>Drops the old location's forecast and gets the new one, if the home location has moved.</summary>
    public void OnLocationChanged()
    {
        string? url = GetPointUrl();
        if (url == _pointUrl)
        {
            return;
        }

        _pointUrl = url;
        Update([]);
        _poller.Restart();
    }

    private static string? GetPointUrl() =>
        SettingsService.HomeLocation is { } home ? ForecastService.BuildPointUrl(home.Lat, home.Lon) : null;

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (_pointUrl is null)
        {
            return;
        }

        IReadOnlyList<ForecastHour> hours = await s_cache.GetAsync(_pointUrl, cancellationToken);

        // The response may have arrived just before the location changed or the flyout hid.
        cancellationToken.ThrowIfCancellationRequested();
        Update(ForecastService.SelectHours(hours, DateTimeOffset.UtcNow, HourCount));
    }

    private void Update(IReadOnlyList<ForecastHour> hours)
    {
        Hours = hours;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
