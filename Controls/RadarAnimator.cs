using System.Reflection;
using Microsoft.UI.Dispatching;
using TrayRadar.Services;
using WinUIEx.Maps;

namespace TrayRadar.Controls;

/// <summary>
/// Drives the radar overlay on a <see cref="MapControl"/>: one <see cref="TileLayer"/> per scan
/// time, with play/pause looping and periodic refresh of the frame list.
/// </summary>
/// <remarks>
/// Every frame layer stays visible at a near-zero opacity so its tiles load in the background
/// (WinUIEx.Maps skips tile acquisition for layers at opacity 0); only the current frame shows at
/// the user's opacity. Playback holds on the current frame until the map has drawn the next one's
/// tiles (see <see cref="WaitForTilesAsync"/>) or it has been prefetching for <see cref="WarmUp"/>,
/// rather than flashing to an empty map. A refresh loads new frames behind the ones on screen, and
/// they join the loop only once they've drawn.
/// </remarks>
internal sealed class RadarAnimator
{
    // Low enough to round to nothing in the 8-bit render target, so hidden frames add no ghosting.
    private const double PrefetchOpacity = 0.001;
    private static readonly TimeSpan StepInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan LastFrameHold = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan BufferingRetry = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan TileLoadTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan TileLoadFallbackDelay = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FailedRefreshRetry = TimeSpan.FromSeconds(30);

    private readonly MapControl _map;
    private readonly DispatcherQueueTimer _stepTimer;
    private readonly DispatcherQueueTimer _refreshTimer;
    private readonly List<RadarFrame> _frames = [];

    // Frames whose tiles are loading behind the ones on screen; ShowFrames moves them to _frames.
    private readonly List<RadarFrame> _incoming = [];
    private int _current = -1;
    private double _opacity = SettingsService.RadarOpacity;
    private RadarView _view = SettingsService.RadarView;
    private RadarRegion _region = RadarRegion.ForHome(SettingsService.HomeLocation);
    private bool _buffering;
    private bool _isActive;

    // Goes up when the frames are dropped; a refresh started before that no longer counts.
    private int _generation;

    // The generation being refreshed, or null when no refresh is running.
    private int? _refreshingGeneration;
    private DateTime _lastRefreshUtc;

    // The scan to show once a newly chosen view has loaded, or null for the newest.
    private DateTime? _resumeTime;

    public RadarAnimator(MapControl map)
    {
        _map = map;

        // Credit NOAA from one constant, empty layer: moving the credit between frame layers makes
        // the map rebuild its attribution text on every step, which visibly blinks.
        _map.Layers.Add(new MapElementsLayer
        {
            Attribution = RadarService.Attribution,
            AttributionLink = RadarService.AttributionLink,
        });
        DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();

        _stepTimer = queue.CreateTimer();
        _stepTimer.IsRepeating = false;
        _stepTimer.Tick += (_, _) => Step();

        _refreshTimer = queue.CreateTimer();
        _refreshTimer.Interval = RefreshInterval;
        _refreshTimer.IsRepeating = true;
        _refreshTimer.Tick += async (_, _) => await RefreshAsync();
    }

    /// <summary>Raised when the frame being displayed, or whether the loop is playing, may have changed.</summary>
    public event EventHandler? FrameChanged;

    /// <summary>
    /// Raised when <see cref="IsLoading"/>, <see cref="LastRefreshFailed"/> or <see cref="IsDelayed"/>
    /// may have changed.
    /// </summary>
    public event EventHandler? StateChanged;

    public bool IsPlaying { get; private set; }

    public int FrameCount => _frames.Count;

    /// <summary>Index of the displayed frame (oldest first), or -1 when there are no frames.</summary>
    public int CurrentIndex => _current;

    /// <summary>Scan time (UTC) of the displayed frame, or null if there is none or its time is unknown.</summary>
    public DateTime? CurrentTime => _current >= 0 && _current < _frames.Count ? _frames[_current].Time : null;

    /// <summary>True while playback is waiting for the next frame's tiles to load.</summary>
    public bool IsBuffering
    {
        get => _buffering;
        private set
        {
            if (_buffering != value)
            {
                _buffering = value;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>True while the frame list is being fetched or playback is buffering.</summary>
    public bool IsLoading => IsRefreshing || _buffering;

    /// <summary>True when the most recent attempt to fetch the frame list failed (e.g. offline).</summary>
    public bool LastRefreshFailed { get; private set; }

    /// <summary>True when the service last answered with nothing but old scans.</summary>
    public bool IsDelayed { get; private set; }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0.1, 1.0);
            ApplyVisibility();
        }
    }

    private bool IsRefreshing => _refreshingGeneration == _generation;

    /// <summary>
    /// Changes what the radar shows. The new view opens on the same moment, and a playing loop keeps
    /// playing.
    /// </summary>
    public Task SetViewAsync(RadarView view) => SwitchToAsync(_region, view);

    /// <summary>Changes which area's radar mosaic is shown.</summary>
    public Task SetRegionAsync(RadarRegion region) => SwitchToAsync(region, _view);

    /// <summary>Replaces every frame with those of another mosaic.</summary>
    private async Task SwitchToAsync(RadarRegion region, RadarView view)
    {
        if (_region == region && _view == view)
        {
            return;
        }

        // With no frames yet, an earlier change is still loading: keep the moment it was going to.
        if (_frames.Count > 0)
        {
            bool isOnNewest = _current == _frames.Count - 1;
            _resumeTime = isOnNewest && !IsPlaying ? null : _frames[_current].Time;
        }

        // Drop the old frames right away, so their colors never show next to the new view's key.
        _region = region;
        _view = view;
        DropFrames();
        if (_isActive)
        {
            await ActivateAsync();
        }
    }

    /// <summary>
    /// Starts periodic refresh (call when the flyout opens), loading the latest frames right away
    /// only if the current ones are stale.
    /// </summary>
    public async Task ActivateAsync()
    {
        _isActive = true;
        TimeSpan age = DateTime.UtcNow - _lastRefreshUtc;
        if (_frames.Count > 0 && !LastRefreshFailed && age < RefreshInterval)
        {
            // Still current: refresh when they would have gone stale; RefreshAsync restores the interval.
            _refreshTimer.Interval = RefreshInterval - age;
            _refreshTimer.Start();
        }
        else
        {
            _refreshTimer.Start();
            await RefreshAsync();
        }

        // The flyout may have hidden while the refresh was in flight.
        if (_isActive && IsPlaying)
        {
            ScheduleStep(StepInterval);
        }
    }

    /// <summary>Stops all timers (call when the flyout hides).</summary>
    public void Deactivate()
    {
        _isActive = false;
        _refreshTimer.Stop();
        _stepTimer.Stop();
    }

    /// <summary>
    /// Stops all timers, abandons any refresh in flight, and drops every frame layer with its
    /// tiles (also call when the flyout closes for good).
    /// </summary>
    public void Clear()
    {
        Deactivate();
        DropFrames();
    }

    public void Play()
    {
        if (IsPlaying || _frames.Count < 2)
        {
            return;
        }

        // Continue from the frame on screen; the first step wraps to the oldest frame.
        IsPlaying = true;
        ApplyVisibility();
        ScheduleStep(StepInterval);
    }

    /// <summary>Stops playback, staying on the frame currently shown.</summary>
    public void Pause()
    {
        IsPlaying = false;
        IsBuffering = false;
        _stepTimer.Stop();
        ApplyVisibility();
    }

    /// <summary>Stops playback and returns to the newest frame.</summary>
    public void Stop()
    {
        IsPlaying = false;
        IsBuffering = false;
        _stepTimer.Stop();
        _resumeTime = null;
        _current = _frames.Count - 1;
        ApplyVisibility();
    }

    /// <summary>Stops playback and shows the frame at <paramref name="index"/> (scrubbing).</summary>
    public void ShowFrame(int index)
    {
        if (_frames.Count == 0)
        {
            return;
        }

        IsPlaying = false;
        IsBuffering = false;
        _stepTimer.Stop();
        _current = Math.Clamp(index, 0, _frames.Count - 1);
        ApplyVisibility();
    }

    /// <summary>Re-reads the available scan times and reconciles the frame layers.</summary>
    public async Task RefreshAsync()
    {
        if (IsRefreshing)
        {
            return;
        }

        int generation = _generation;
        _refreshingGeneration = generation;
        StateChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            IReadOnlyList<DateTime> times;
            bool failed = false;
            try
            {
                times = await RadarService.GetFrameTimesAsync(_region, _view);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Radar capabilities failed: {ex.Message}");
                failed = true;
                times = [];
            }

            if (generation != _generation)
            {
                return;
            }

            if (!failed)
            {
                _lastRefreshUtc = DateTime.UtcNow;
                IsDelayed = times.Count > 0 && ScanAge.IsDelayed(times[^1], _lastRefreshUtc);
            }

            // Back online: rebuild every frame layer so tiles that failed while offline are requested
            // again instead of staying blank.
            bool rebuild = LastRefreshFailed && !failed;
            LastRefreshFailed = failed;
            _refreshTimer.Interval = failed ? FailedRefreshRetry : RefreshInterval;
            if (_isActive)
            {
                // A running timer finishes its old interval first, so start it over.
                _refreshTimer.Start();
            }

            List<DateTime?> wanted = [.. times.Select(t => (DateTime?)t)];
            if (wanted.Count == 0)
            {
                // Couldn't read the scan times: keep what's there, or fall back to the service's
                // default (latest) scan.
                wanted = _frames.Count == 0 ? [null] : FrameTimes();
            }

            // Swap right away when there's no good radar on screen to keep showing.
            bool showAtOnce = _frames.Count == 0 || rebuild;
            if (!LoadFrames(wanted, reuseExisting: !rebuild))
            {
                return;
            }

            if (showAtOnce)
            {
                ShowFrames(wanted);
            }

            if (!failed)
            {
                // Stay "loading" until the map has actually drawn the radar tiles, not just the frame list.
                bool drawn = await WaitForTilesAsync(_map, TileLoadTimeout, TileLoadFallbackDelay);
                if (generation != _generation)
                {
                    return;
                }

                if (drawn)
                {
                    // Every layer has its tiles, so the loop needn't sit out the rest of the warm-up.
                    DateTime now = DateTime.UtcNow;
                    _frames.ForEach(frame => frame.ReadyUtc = now);
                    _incoming.ForEach(frame => frame.ReadyUtc = now);
                }

                if (!showAtOnce)
                {
                    ShowFrames(wanted);
                }
            }
        }
        finally
        {
            // If the frames were dropped meanwhile, a newer refresh may be running; leave its state alone.
            if (generation == _generation)
            {
                _refreshingGeneration = null;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    /// Creates a layer for NOAA tiles that loads as soon as it's on the map but can't be seen until
    /// its opacity is raised.
    /// </summary>
    internal static TileLayer CreateHiddenLayer(string tileUrl, GeoBox bounds) => new(new TileLayerOptions
    {
        TileUrl = tileUrl,
        TileSize = 256,
        MaxSourceZoom = 12,
        Bounds = new TileLayerBounds(bounds.West, bounds.South, bounds.East, bounds.North),
    })
    {
        FadeDuration = TimeSpan.Zero,
        Opacity = PrefetchOpacity,
    };

    /// <summary>
    /// Waits until the map has drawn the tiles for its current view, or <paramref name="timeout"/>.
    /// Returns true only when the map confirmed it.
    /// </summary>
    /// <remarks>
    /// WinUIEx.Maps has no public tile-loaded signal. Its internal CaptureRenderedFrameAsync waits
    /// for the current tile wave and a completed GPU frame, so use it when present and fall back to
    /// a fixed delay otherwise.
    /// </remarks>
    internal static async Task<bool> WaitForTilesAsync(MapControl map, TimeSpan timeout, TimeSpan fallbackDelay)
    {
        using CancellationTokenSource cts = new(timeout);
        try
        {
            MethodInfo? capture = typeof(MapControl).GetMethod("CaptureRenderedFrameAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            if (capture?.Invoke(map, [cts.Token]) is Task frame)
            {
                await frame.WaitAsync(cts.Token);
                return true;
            }

            await Task.Delay(fallbackDelay);
        }
        catch (Exception ex)
        {
            // Timed out (e.g. offline) or the internal API changed: stop waiting on whatever is there.
            System.Diagnostics.Debug.WriteLine($"Map tile wait ended early: {ex.Message}");
        }

        return false;
    }

    private List<DateTime?> FrameTimes() => [.. _frames.Select(frame => frame.Time)];

    /// <summary>Abandons any refresh in flight and takes every frame off the map.</summary>
    private void DropFrames()
    {
        _generation++;
        _stepTimer.Stop();
        IsBuffering = false;
        RadarFrame[] dropped = [.. _frames, .. _incoming];
        _frames.Clear();
        _incoming.Clear();
        _current = -1;

        // Last, because it can let another view change in (see ChangeLayers).
        ChangeLayers(added: [], removed: dropped);
    }

    /// <summary>
    /// Adds a hidden layer, which starts loading its tiles, for each wanted scan that needs one.
    /// Returns false if the frames were dropped meanwhile, so the wanted scans no longer apply.
    /// </summary>
    private bool LoadFrames(IReadOnlyList<DateTime?> wanted, bool reuseExisting)
    {
        int generation = _generation;
        DateTime readyUtc = DateTime.UtcNow + WarmUp;
        List<RadarFrame> added = [];
        foreach (DateTime? time in wanted)
        {
            if (!reuseExisting || !_frames.Exists(frame => frame.Time == time))
            {
                TileLayer layer = CreateHiddenLayer(RadarService.BuildTileUrl(_region, _view, time), _region.Tiles);
                added.Add(new RadarFrame(time, layer) { ReadyUtc = readyUtc });
            }
        }

        // First, so a view change let in by ChangeLayers drops these frames too.
        _incoming.AddRange(added);
        ChangeLayers(added, removed: []);
        return generation == _generation;
    }

    /// <summary>
    /// Adds frames to the map below all its other layers, so pins stay on top, and removes others.
    /// </summary>
    /// <remarks>
    /// Every change to the map's layers waits for its render thread, for up to about 0.2 seconds
    /// over a detailed basemap. Changing ten layers one by one froze the app for two seconds, with
    /// the old frames still showing. Replacing the whole collection is a single change, but it makes
    /// the map draw the location pin again, so a lone frame is added or removed directly.
    /// <para>
    /// Calls from accessibility tools, such as pressing the view button, are let in during the wait,
    /// so the frames can be dropped before this returns.
    /// </para>
    /// </remarks>
    private void ChangeLayers(IReadOnlyCollection<RadarFrame> added, IReadOnlyCollection<RadarFrame> removed)
    {
        if (added.Count + removed.Count <= 1)
        {
            foreach (RadarFrame frame in added)
            {
                _map.Layers.Insert(0, frame.Layer);
            }

            foreach (RadarFrame frame in removed)
            {
                _map.Layers.Remove(frame.Layer);
            }

            return;
        }

        HashSet<MapLayer> removedLayers = [.. removed.Select(frame => frame.Layer)];
        MapLayerCollection layers = [];
        layers.AddRange(added.Select(frame => frame.Layer));
        layers.AddRange(_map.Layers.Where(layer => !removedLayers.Contains(layer)));
        _map.Layers = layers;
    }

    /// <summary>Makes the wanted scans (oldest first) the loop's frames and drops the layers of all others.</summary>
    private void ShowFrames(IReadOnlyList<DateTime?> wanted)
    {
        List<RadarFrame> frames = [];
        foreach (DateTime? time in wanted)
        {
            // Prefer the incoming layer: after an outage it replaces one whose tiles may have failed.
            RadarFrame? frame = _incoming.Find(f => f.Time == time) ?? _frames.Find(f => f.Time == time);
            if (frame is not null)
            {
                frames.Add(frame);
            }
        }

        List<RadarFrame> retired = [.. _frames.Except(frames)];
        _current = _resumeTime is DateTime resume
            ? FramePicker.SelectNearest(wanted, resume)
            : FramePicker.SelectAfterChange(FrameTimes(), _current, wanted, IsPlaying);
        _resumeTime = null;
        _frames.Clear();
        _frames.AddRange(frames);
        _incoming.Clear();

        if (_frames.Count < 2 && IsPlaying)
        {
            Stop();
        }
        else
        {
            ApplyVisibility();
        }

        // Last, so the frame that takes over is already showing when the old one goes.
        ChangeLayers(added: [], removed: retired);
    }

    private void Step()
    {
        if (!IsPlaying || _frames.Count == 0)
        {
            return;
        }

        int next = (_current + 1) % _frames.Count;
        bool buffering = DateTime.UtcNow < _frames[next].ReadyUtc;
        if (buffering)
        {
            if (!IsBuffering)
            {
                IsBuffering = true;
                ApplyVisibility();
            }

            ScheduleStep(BufferingRetry);
            return;
        }

        IsBuffering = false;
        _current = next;
        ApplyVisibility();
        ScheduleStep(_current == _frames.Count - 1 ? LastFrameHold : StepInterval);
    }

    private void ScheduleStep(TimeSpan interval)
    {
        _stepTimer.Interval = interval;
        _stepTimer.Start();
    }

    private void ApplyVisibility()
    {
        // Each opacity change republishes the map's render plan, and the map renders on its own
        // thread. Raise the new frame before lowering the old one so no rendered plan lacks radar.
        if (_current >= 0 && _current < _frames.Count)
        {
            _frames[_current].Layer.Opacity = _opacity;
        }

        for (int i = 0; i < _frames.Count; i++)
        {
            if (i != _current)
            {
                _frames[i].Layer.Opacity = PrefetchOpacity;
            }
        }

        FrameChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>One radar scan (null time if unknown) and the map layer that draws it.</summary>
    private sealed class RadarFrame(DateTime? time, TileLayer layer)
    {
        public DateTime? Time { get; } = time;

        public TileLayer Layer { get; } = layer;

        /// <summary>When the frame's tiles can be assumed loaded, so the loop may show it.</summary>
        public DateTime ReadyUtc { get; set; }
    }
}
