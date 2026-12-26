using Microsoft.UI.Dispatching;
using TrayRadar.Services;
using WinUIEx.Maps;

namespace TrayRadar.Controls;

/// <summary>
/// Outlines the areas under a short-lived warning (such as a tornado warning) on a
/// <see cref="MapControl"/>, above the radar and below the location pin, and keeps them current
/// while the flyout is visible. Call <see cref="Start"/> when it shows and <see cref="Stop"/> when it hides.
/// </summary>
internal sealed class WarningOverlay
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TileLoadTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan TileLoadFallbackDelay = TimeSpan.FromMilliseconds(2500);

    private readonly MapControl _map;
    private readonly MapLayer _layerAbove;
    private readonly ForegroundPoller _poller;
    private bool _isActive;
    private bool _isEnabled = SettingsService.ShowWarningAreas;
    private RadarRegion _region = RadarRegion.ForHome(SettingsService.HomeLocation);
    private TileLayer? _shown;
    private DateTime? _shownTime;

    /// <param name="map">The map to draw on.</param>
    /// <param name="layerAbove">The layer already on the map that the outlines go directly below.</param>
    public WarningOverlay(MapControl map, MapLayer layerAbove)
    {
        _map = map;
        _layerAbove = layerAbove;
        _poller = new ForegroundPoller(DispatcherQueue.GetForCurrentThread(), RefreshInterval, RefreshAsync);
        _poller.Failed += (_, ex) =>
        {
            System.Diagnostics.Debug.WriteLine($"Warning areas failed: {ex.Message}");
            SetFailed(true);
        };
    }

    /// <summary>Raised on the UI thread when <see cref="LastRefreshFailed"/> changes.</summary>
    public event EventHandler? StateChanged;

    /// <summary>True when the latest warnings couldn't be read, so the outlines may be out of date or missing.</summary>
    public bool LastRefreshFailed { get; private set; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
            {
                return;
            }

            _isEnabled = value;
            if (!value)
            {
                Clear();
            }
            else if (_isActive)
            {
                _poller.Start();
            }
        }
    }

    /// <summary>Limits the warning tiles to the area whose radar is shown.</summary>
    public RadarRegion Region
    {
        set
        {
            if (_region == value)
            {
                return;
            }

            // A layer's bounds are fixed, so start over with a new one.
            _region = value;
            Clear();
            if (_isActive && _isEnabled)
            {
                _poller.Start();
            }
        }
    }

    public void Start()
    {
        _isActive = true;
        if (_isEnabled)
        {
            _poller.Start();
        }
    }

    public void Stop()
    {
        _isActive = false;
        _poller.Stop();
    }

    /// <summary>Removes the outlines and abandons any refresh in flight (also call when the flyout closes for good).</summary>
    public void Clear()
    {
        _poller.Stop();
        _poller.Restart(); // While stopped, this only makes the next start refresh right away.
        if (_shown is not null)
        {
            _map.Layers.Remove(_shown);
        }

        _shown = null;
        _shownTime = null;
        SetFailed(false);
    }

    /// <summary>
    /// Shows the latest warnings, keeping the previous ones on screen until the new ones have drawn.
    /// </summary>
    /// <remarks>
    /// The map doesn't report tiles that fail to load, so a new layer could silently replace known
    /// warnings with nothing. Reading the update time first catches the service being down.
    /// </remarks>
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        DateTime time = await WarningAreaService.GetLatestTimeAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        SetFailed(false);
        if (time == _shownTime)
        {
            return;
        }

        TileLayer layer = RadarAnimator.CreateHiddenLayer(WarningAreaService.BuildTileUrl(time), _region.Tiles);
        _map.Layers.Insert(_map.Layers.IndexOf(_layerAbove), layer);
        if (_shown is not null)
        {
            await RadarAnimator.WaitForTilesAsync(_map, TileLoadTimeout, TileLoadFallbackDelay);
            if (cancellationToken.IsCancellationRequested)
            {
                _map.Layers.Remove(layer);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        layer.Opacity = 1;
        if (_shown is not null)
        {
            _map.Layers.Remove(_shown);
        }

        _shown = layer;
        _shownTime = time;
    }

    private void SetFailed(bool failed)
    {
        if (LastRefreshFailed != failed)
        {
            LastRefreshFailed = failed;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
