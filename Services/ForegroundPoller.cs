using Microsoft.UI.Dispatching;

namespace TrayRadar.Services;

/// <summary>
/// Runs a refresh on the UI thread on an interval while something is on screen, and not at all
/// otherwise. One refresh at a time, backoff on failure, an immediate re-check when the network
/// comes back, and in-flight work is cancelled on <see cref="Stop"/>.
/// </summary>
internal sealed class ForegroundPoller
{
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private readonly TimeSpan _interval;
    private readonly Func<CancellationToken, Task> _refresh;
    private CancellationTokenSource? _inFlight;
    private int _consecutiveFailures;
    private DateTime _lastSuccessUtc;

    public ForegroundPoller(DispatcherQueue dispatcher, TimeSpan interval, Func<CancellationToken, Task> refresh)
    {
        _dispatcher = dispatcher;
        _interval = interval;
        _refresh = refresh;
        _timer = dispatcher.CreateTimer();
        _timer.IsRepeating = false; // Re-armed after each refresh, so refreshes never overlap.
        _timer.Tick += (_, _) => _ = RefreshAsync();
    }

    /// <summary>Raised on the UI thread when a refresh throws (other than by being cancelled).</summary>
    public event EventHandler<Exception>? Failed;

    public bool IsRunning { get; private set; }

    /// <summary>Starts polling, refreshing right away unless the last success is under half an interval old.</summary>
    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        ConnectivityService.NetworkStatusChanged += OnNetworkStatusChanged;
        if (DateTime.UtcNow - _lastSuccessUtc > _interval / 2)
        {
            _ = RefreshAsync();
        }
        else
        {
            Rearm();
        }
    }

    public void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        ConnectivityService.NetworkStatusChanged -= OnNetworkStatusChanged;
        _timer.Stop();
        _inFlight?.Cancel();
    }

    /// <summary>Drops any refresh in flight and starts over: now if running, otherwise on the next <see cref="Start"/>.</summary>
    public void Restart()
    {
        _lastSuccessUtc = default;
        _consecutiveFailures = 0;
        if (_inFlight is not null)
        {
            // RefreshAsync starts the next one once this has unwound.
            _inFlight.Cancel();
        }
        else if (IsRunning)
        {
            _ = RefreshAsync();
        }
    }

    private async Task RefreshAsync()
    {
        if (_inFlight is not null)
        {
            return;
        }

        _timer.Stop();
        using CancellationTokenSource cts = new();
        _inFlight = cts;
        try
        {
            await _refresh(cts.Token);
            _consecutiveFailures = 0;
            _lastSuccessUtc = DateTime.UtcNow;
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            // Stopped or restarted mid-refresh; nothing to report, whatever went wrong.
        }
        catch (Exception ex)
        {
            _consecutiveFailures++;
            Failed?.Invoke(this, ex);
        }
        finally
        {
            _inFlight = null;
            if (IsRunning && cts.IsCancellationRequested)
            {
                // Restarted, or hidden and reshown, while this refresh was unwinding: go again.
                _dispatcher.TryEnqueue(() => _ = RefreshAsync());
            }
            else if (IsRunning)
            {
                Rearm();
            }
        }
    }

    private void Rearm()
    {
        _timer.Interval = PollSchedule.NextDelay(_interval, _consecutiveFailures);
        _timer.Start();
    }

    // Raised on a background thread; a network change usually means the answer just changed.
    private void OnNetworkStatusChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(() =>
    {
        if (IsRunning)
        {
            _consecutiveFailures = 0;
            _ = RefreshAsync();
        }
    });
}
