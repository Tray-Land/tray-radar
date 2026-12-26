using System.Net;
using Microsoft.UI.Dispatching;

namespace TrayRadar.Services;

/// <summary>
/// Keeps the weather alerts for the home location current while the flyout is visible. Call
/// <see cref="Start"/> when it shows and <see cref="Stop"/> when it hides.
/// </summary>
internal sealed class AlertMonitor
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(2);

    private readonly ForegroundPoller _poller;
    private string? _url = GetUrl();

    public AlertMonitor(DispatcherQueue dispatcher)
    {
        _poller = new ForegroundPoller(dispatcher, CheckInterval, CheckAsync);
        _poller.Failed += (_, ex) => OnCheckFailed(ex);
    }

    /// <summary>Raised on the UI thread when <see cref="Alerts"/> or <see cref="Problem"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The alerts from the last successful check, most serious first.</summary>
    public IReadOnlyList<WeatherAlert> Alerts { get; private set; } = [];

    /// <summary>Why <see cref="Alerts"/> may be missing something, if the last check didn't succeed.</summary>
    public AlertProblem Problem { get; private set; }

    public void Start() => _poller.Start();

    public void Stop() => _poller.Stop();

    /// <summary>Drops the old location's alerts and checks the new one, if the home location has moved.</summary>
    public void OnLocationChanged()
    {
        string? url = GetUrl();
        if (url == _url)
        {
            return;
        }

        _url = url;
        Update([], AlertProblem.None);
        _poller.Restart();
    }

    private static string? GetUrl() =>
        SettingsService.HomeLocation is { } home ? AlertService.BuildUrl(home.Lat, home.Lon) : null;

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (_url is null)
        {
            return;
        }

        IReadOnlyList<WeatherAlert> alerts = await AlertService.GetAlertsAsync(_url, cancellationToken);

        // The response may have arrived just before the location changed or the flyout hid.
        cancellationToken.ThrowIfCancellationRequested();
        Update(alerts, AlertProblem.None);
    }

    private void OnCheckFailed(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Weather alert check failed: {ex.Message}");

        // The service answers 400 for a point outside the United States. Keep the last alerts after
        // any other failure, because they're probably still in effect.
        bool notCovered = ex is HttpRequestException { StatusCode: HttpStatusCode.BadRequest };
        Update(notCovered ? [] : Alerts, notCovered ? AlertProblem.NotCovered : AlertProblem.CheckFailed);
    }

    private void Update(IReadOnlyList<WeatherAlert> alerts, AlertProblem problem)
    {
        Alerts = alerts;
        Problem = problem;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
