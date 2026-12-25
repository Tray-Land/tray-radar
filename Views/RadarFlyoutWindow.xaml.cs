using System.Drawing.Imaging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TrayRadar.Controls;
using TrayRadar.Services;
using Windows.Devices.Geolocation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Win32;
using Windows.Storage.Streams;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;
using WinRT.Interop;
using WinUIEx;
using WinUIEx.Maps;
using MapControl = WinUIEx.Maps.MapControl;
using MapElementsLayer = WinUIEx.Maps.MapElementsLayer;
using MapIcon = WinUIEx.Maps.MapIcon;

namespace TrayRadar.Views;

/// <summary>
/// Borderless radar popup shown next to the tray icon. Dismissing only hides it, so reopening soon
/// after is instant; after <see cref="CloseDelay"/> hidden it closes for real, releasing the map and
/// its tiles, and the next open builds a new window. It light-dismisses when focus leaves.
/// </summary>
public sealed partial class RadarFlyoutWindow : WindowEx
{
    private const int DefaultWidth = 420;
    private const int DefaultHeight = 520;

    // Any narrower and the toolbar cuts off the scan's age; any shorter and there is little map left.
    private const int MinFlyoutWidth = DefaultWidth;
    private const int MinFlyoutHeight = 400;

    private const uint WM_ENTERSIZEMOVE = 0x0231;
    private const uint WM_EXITSIZEMOVE = 0x0232;

    private static readonly TimeSpan RecentDismissWindow = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan DeviceLocationRefresh = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ScanAgeInterval = TimeSpan.FromSeconds(15);

    // The first open keeps the map covered until its first tiles are drawn (see WaitForFirstMapFrameAsync).
    private static readonly TimeSpan MapRevealTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MapRevealFallbackDelay = TimeSpan.FromMilliseconds(2500);

    // Static so rebuilding the window doesn't re-query the device location on every open.
    private static DateTime s_lastDeviceLocationUtc;

    private readonly HWND _hwnd;
    private readonly DispatcherQueueTimer _hideTimer;
    private readonly DispatcherQueueTimer _closeTimer;
    private readonly DispatcherQueueTimer _savedTickTimer;
    private readonly DispatcherQueueTimer _copiedTickTimer;
    private readonly DispatcherQueueTimer _scanAgeTimer;
    private readonly RadarAnimator _radar;
    private readonly WarningOverlay _warnings;
    private readonly AlertMonitor _alerts;
    private readonly ForecastMonitor _forecast;
    private readonly MapElementsLayer _pinLayer = new();
    private MapIcon? _homePin;
    private SettingsPage? _settingsPage;
    private AlertsPage? _alertsPage;

    // The page now covering the map (one of the two above), or null while the map shows.
    private Page? _coveringPage;
    private bool _isPopupVisible;
    private bool _isShowing;
    private bool _allowClose;
    private bool _isClosed;
    private bool _syncingFrameSlider;
    private bool _scrubberOpen;
    private bool _mapRevealStarted;
    private DateTime _lastDismissedAtUtc;
    private Windows.Graphics.SizeInt32 _sizeBeforeResize;

    public RadarFlyoutWindow()
    {
        InitializeComponent();
        _hwnd = (HWND)WindowNative.GetWindowHandle(this);
        AppWindow.SetIcon("Assets/AppIcon.ico");
        ConfigurePresenter();

        Activated += OnWindowActivated;
        AppWindow.Closing += OnAppWindowClosing;
        MinWidth = MinFlyoutWidth;
        MinHeight = MinFlyoutHeight;
        WindowManager.Get(this).WindowMessageReceived += OnWindowMessage;

        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(150);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => HideIfFocusLeftWindow();

        _closeTimer = DispatcherQueue.CreateTimer();
        _closeTimer.Interval = CloseDelay;
        _closeTimer.IsRepeating = false;
        _closeTimer.Tick += (_, _) => CloseIfStillHidden();

        _savedTickTimer = DispatcherQueue.CreateTimer();
        _savedTickTimer.Interval = TimeSpan.FromSeconds(1.5);
        _savedTickTimer.IsRepeating = false;
        _savedTickTimer.Tick += (_, _) => ResetSaveViewIcon();

        _copiedTickTimer = DispatcherQueue.CreateTimer();
        _copiedTickTimer.Interval = TimeSpan.FromSeconds(1.5);
        _copiedTickTimer.IsRepeating = false;
        _copiedTickTimer.Tick += (_, _) => SetCopyConfirmed(false);

        // The frame changes only when a new scan arrives, but its age goes up on its own.
        _scanAgeTimer = DispatcherQueue.CreateTimer();
        _scanAgeTimer.Interval = ScanAgeInterval;
        _scanAgeTimer.Tick += (_, _) => UpdateScanTime();

        string? key = Secrets.AzureMapsKey;
        if (key is null)
        {
            System.Diagnostics.Debug.WriteLine("TrayRadar: no Azure Maps key was provided at build time; using a blank basemap.");
        }
        else
        {
            Map.MapServiceToken = key;
        }

        _radar = new RadarAnimator(Map);
        _radar.FrameChanged += (_, _) => OnFrameChanged();
        _radar.StateChanged += (_, _) => UpdateStatus();
        ConnectivityService.NetworkStatusChanged += OnNetworkStatusChanged;
        Map.Layers.Add(_pinLayer);

        _warnings = new WarningOverlay(Map, layerAbove: _pinLayer);
        _warnings.StateChanged += (_, _) => UpdateStatus();
        _alerts = new AlertMonitor(DispatcherQueue);
        _alerts.Changed += (_, _) => OnAlertsChanged();
        _forecast = new ForecastMonitor(DispatcherQueue);
        _forecast.Changed += (_, _) => Forecast.Show(_forecast.Hours);

        Root.ActualThemeChanged += (_, _) => ApplyMapStyle();
        Map.Loaded += (_, _) => ShareBottomRowWithCredits();
        SettingsService.MapSettingChanged += OnMapSettingChanged;
        ShowRadarView(SettingsService.RadarView);
        ShowColorKey(SettingsService.ShowColorKey);
        ForecastButton.IsChecked = SettingsService.ShowForecast;
        ApplyMapStyle();
        UpdateHomePin();
    }

    /// <summary>Shows the popup, or hides it if already visible (tray-icon click behavior).</summary>
    public void Toggle()
    {
        if (_isPopupVisible)
        {
            HidePopup();
            return;
        }

        // The click that light-dismissed the popup also arrives here; don't immediately reopen.
        if (DateTime.UtcNow - _lastDismissedAtUtc < RecentDismissWindow)
        {
            return;
        }

        ShowMainPage();
        ShowPopup();
    }

    public bool IsPopupVisible => _isPopupVisible;

    /// <summary>Covers the map with the settings page.</summary>
    public void ShowSettingsPage()
    {
        if (_settingsPage is null)
        {
            _settingsPage = new SettingsPage(ShowMainPage);
            AddCoveringPage(_settingsPage);
        }

        CoverMap(_settingsPage);
        _settingsPage.OnShown();
    }

    public void ShowMainPage()
    {
        if (_coveringPage is null)
        {
            return;
        }

        _coveringPage.Visibility = Visibility.Collapsed;
        _coveringPage = null;
        if (_isPopupVisible)
        {
            Map.Focus(FocusState.Programmatic);
            _ = StartUpdatesAsync();
        }
    }

    public async void ShowPopup()
    {
        (double width, double height) = SettingsService.FlyoutSize ?? (DefaultWidth, DefaultHeight);
        WindowPlacementService.PositionNearTray(this, (int)Math.Round(width), (int)Math.Round(height));
        _hideTimer.Stop();
        _closeTimer.Stop();
        _isShowing = true;
        _isPopupVisible = true;

        // Every open starts at the user's default view.
        _ = GoToDefaultViewAsync(MapAnimationKind.None);

        AppWindow.Show(true);
        Activate();
        PInvoke.SetForegroundWindow(_hwnd);
        RevealMapOnFirstShow();

        if (_coveringPage is not null)
        {
            // Only the settings page: opening the radar always goes back to the map first.
            _settingsPage?.OnShown();
            return;
        }

        Map.Focus(FocusState.Programmatic);
        await StartUpdatesAsync();
        if (!_isClosed)
        {
            RefreshDeviceLocationIfStale();
        }
    }

    public void HidePopup()
    {
        if (!_isPopupVisible)
        {
            return;
        }

        _isPopupVisible = false;
        _lastDismissedAtUtc = DateTime.UtcNow;
        _hideTimer.Stop();
        _savedTickTimer.Stop();
        ResetSaveViewIcon();
        _copiedTickTimer.Stop();
        SetCopyConfirmed(false);
        StopUpdates();
        AppWindow.Hide();

        _closeTimer.Stop();
        _closeTimer.Start();
    }

    /// <summary>
    /// Closes the window for real: stops its timers, abandons async work in flight, and
    /// unsubscribes from app-lifetime events so nothing keeps the window or its map alive.
    /// </summary>
    public void CloseWindow()
    {
        if (_isClosed)
        {
            return;
        }

        HidePopup();
        _isClosed = true;
        _closeTimer.Stop();
        _radar.Clear();
        _warnings.Clear();

        foreach (Page page in new Page?[] { _settingsPage, _alertsPage }.OfType<Page>())
        {
            Root.Children.Remove(page);
        }

        _settingsPage = null;
        _alertsPage = null;
        _coveringPage = null;

        SettingsService.MapSettingChanged -= OnMapSettingChanged;
        ConnectivityService.NetworkStatusChanged -= OnNetworkStatusChanged;
        Activated -= OnWindowActivated;
        AppWindow.Closing -= OnAppWindowClosing;
        WindowManager.Get(this).WindowMessageReceived -= OnWindowMessage;

        _allowClose = true;
        Close();
    }

    /// <summary>Adds a page that covers the whole flyout, the forecast included.</summary>
    private void AddCoveringPage(Page page)
    {
        Grid.SetRowSpan(page, Root.RowDefinitions.Count);
        Root.Children.Add(page);
    }

    /// <summary>Shows a page over the map; nothing refreshes behind it.</summary>
    private void CoverMap(Page page)
    {
        if (_coveringPage is not null)
        {
            _coveringPage.Visibility = Visibility.Collapsed;
        }

        _coveringPage = page;
        page.Visibility = Visibility.Visible;
        StopUpdates();
    }

    private Task StartUpdatesAsync()
    {
        // The age went stale while the timer was stopped.
        UpdateScanTime();
        _scanAgeTimer.Start();
        _alerts.Start();
        _warnings.Start();
        _forecast.Start();
        return _radar.ActivateAsync();
    }

    private void StopUpdates()
    {
        _scanAgeTimer.Stop();
        _alerts.Stop();
        _warnings.Stop();
        _forecast.Stop();
        _radar.Deactivate();
    }

    private void ConfigurePresenter()
    {
        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsResizable = true;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(true, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;

        unsafe
        {
            DWM_WINDOW_CORNER_PREFERENCE corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
            _ = PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        }
    }

    // Only a resize by the user is saved. Sizes the app sets, such as to fit a small display or
    // for a new DPI, don't go through the sizing loop these messages bracket.
    private void OnWindowMessage(object? sender, WinUIEx.Messaging.WindowMessageEventArgs args)
    {
        if (args.Message.MessageId == WM_ENTERSIZEMOVE)
        {
            _sizeBeforeResize = AppWindow.Size;
        }
        else if (args.Message.MessageId == WM_EXITSIZEMOVE)
        {
            Windows.Graphics.SizeInt32 size = AppWindow.Size;
            if (size.Width != _sizeBeforeResize.Width || size.Height != _sizeBeforeResize.Height)
            {
                double scale = PInvoke.GetDpiForWindow(_hwnd) / 96.0;
                SettingsService.FlyoutSize = (size.Width / scale, size.Height / scale);
            }
        }
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_allowClose)
        {
            args.Cancel = true;
            HidePopup();
        }
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _isShowing = false;
            _hideTimer.Stop();
            return;
        }

        if (_isShowing || !_isPopupVisible)
        {
            return;
        }

        // Debounce: focus can bounce briefly while XAML popups (tooltips, menus) open.
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void CloseIfStillHidden()
    {
        if (!_isPopupVisible)
        {
            CloseWindow();
        }
    }

    private void HideIfFocusLeftWindow()
    {
        if (!ShouldRemainVisible(PInvoke.GetForegroundWindow()))
        {
            HidePopup();
        }
    }

    private bool ShouldRemainVisible(HWND foreground)
    {
        if (foreground == _hwnd || PInvoke.GetAncestor(foreground, GET_ANCESTOR_FLAGS.GA_ROOT) == _hwnd)
        {
            return true;
        }

        // Keep open while one of our own transient XAML popups or menus has focus.
        Span<char> className = stackalloc char[256];
        int length = PInvoke.GetClassName(foreground, className);
        if (length <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> name = className[..length];
        return name.SequenceEqual("Xaml_WindowedPopupClass") || name.SequenceEqual("#32768");
    }

    private async Task GoToDefaultViewAsync(MapAnimationKind animation)
    {
        (double Lat, double Lon)? center = SettingsService.DefaultCenter;

        // A view saved before the device moved to another region would open on a map with no radar.
        // It stays saved for when the device comes back.
        RadarRegion region = RadarRegion.ForHome(SettingsService.HomeLocation);
        if (center is not { } saved || !region.Tiles.Contains(saved.Lat, saved.Lon))
        {
            center = SettingsService.HomeLocation;
        }

        if (center is not { } c)
        {
            return;
        }

        Geopoint point = new(new BasicGeoposition { Latitude = c.Lat, Longitude = c.Lon });
        await Map.TrySetViewAsync(point, SettingsService.DefaultZoom, 0, 0, animation);
    }

    private void SaveCurrentViewAsDefault()
    {
        if (Map.Center is not { } center)
        {
            return;
        }

        SettingsService.DefaultCenter = (center.Position.Latitude, center.Position.Longitude);
        SettingsService.DefaultZoom = Map.ZoomLevel;
        SaveViewIcon.Glyph = ""; // checkmark
        _savedTickTimer.Stop();
        _savedTickTimer.Start();
    }

    private void ResetSaveViewIcon() => SaveViewIcon.Glyph = "";

    private void OnMapSettingChanged(object? sender, MapSetting setting)
    {
        switch (setting)
        {
            case MapSetting.Style:
                ApplyMapStyle();
                break;
            case MapSetting.RadarView:
                ShowRadarView(SettingsService.RadarView);
                _ = _radar.SetViewAsync(SettingsService.RadarView);
                break;
            case MapSetting.Opacity:
                _radar.Opacity = SettingsService.RadarOpacity;
                break;
            case MapSetting.Pin:
                UpdateHomePin();
                break;
            case MapSetting.WarningAreas:
                _warnings.IsEnabled = SettingsService.ShowWarningAreas;
                break;
            case MapSetting.Forecast:
                ForecastButton.IsChecked = SettingsService.ShowForecast;
                _forecast.OnSettingChanged();
                break;
            case MapSetting.View:
                ShowHomeRegion();
                UpdateHomePin();
                _alerts.OnLocationChanged();
                _forecast.OnLocationChanged();
                if (_isPopupVisible)
                {
                    _ = GoToDefaultViewAsync(MapAnimationKind.Default);
                }

                break;
        }
    }

    /// <summary>Switches the radar and warnings to the home location's region, if it changed.</summary>
    private void ShowHomeRegion()
    {
        RadarRegion region = RadarRegion.ForHome(SettingsService.HomeLocation);
        _warnings.Region = region;
        _ = _radar.SetRegionAsync(region);
    }

    /// <summary>Matches the toolbar button and the color key to the radar view.</summary>
    private void ShowRadarView(RadarView view)
    {
        RainOrSnowButton.IsChecked = view == RadarView.PrecipitationType;
        RadarKey.Show(view);
    }

    private void ShowColorKey(bool show)
    {
        ColorKeyButton.IsChecked = show;
        RadarKey.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ColorKeyButton_Click(object sender, RoutedEventArgs e)
    {
        bool show = ColorKeyButton.IsChecked == true;
        SettingsService.ShowColorKey = show;
        ShowColorKey(show);
    }

    private void ForecastButton_Click(object sender, RoutedEventArgs e) =>
        SettingsService.ShowForecast = ForecastButton.IsChecked == true;

    /// <summary>
    /// Puts the map's credits on the same row as the corner buttons, wrapping in the width beside
    /// them, and keeps the color key above both. The map control has no setting for this, so it
    /// moves the credits box in the control's template.
    /// </summary>
    private void ShareBottomRowWithCredits()
    {
        if (FindDescendant(Map, "PART_AttributionContainer") is not { } credits)
        {
            System.Diagnostics.Debug.WriteLine("TrayRadar: the map's credits weren't found; the corner buttons may cover them.");
            return;
        }

        void Arrange()
        {
            double left = CornerButtons.Margin.Left + CornerButtons.ActualWidth + 4;
            credits.Margin = new Thickness(left, 4, 4, 4);

            // Two lines of credits are taller than the buttons.
            double row = Math.Max(credits.ActualHeight, CornerButtons.ActualHeight);
            RadarKey.Margin = new Thickness(8, 8, 8, row + 8);
        }

        credits.SizeChanged += (_, _) => Arrange();
        CornerButtons.SizeChanged += (_, _) => Arrange();
        Arrange();
    }

    private static FrameworkElement? FindDescendant(DependencyObject parent, string name)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement element && element.Name == name)
            {
                return element;
            }

            if (FindDescendant(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void ApplyMapStyle()
    {
        if (Secrets.AzureMapsKey is null)
        {
            Map.MapStyle = MapStyle.Blank;
            MapCover.RequestedTheme = ElementTheme.Light;
            return;
        }

        bool dark = Root.ActualTheme == ElementTheme.Dark;
        MapStyle style = SettingsService.BasemapStyle switch
        {
            BasemapStyle.Road => MapStyle.Road,
            BasemapStyle.Night => MapStyle.Night,
            BasemapStyle.Grayscale => dark ? MapStyle.GrayscaleDark : MapStyle.GrayscaleLight,
            BasemapStyle.Satellite => MapStyle.SatelliteWithRoads,
            _ => dark ? MapStyle.Night : MapStyle.Road,
        };

        // Match the cover to the basemap's overall tone so the reveal doesn't flash either way.
        bool darkMap = style is MapStyle.Night or MapStyle.GrayscaleDark or MapStyle.SatelliteWithRoads;
        MapCover.RequestedTheme = darkMap ? ElementTheme.Dark : ElementTheme.Light;
        if (Map.MapStyle == style)
        {
            // Such as a Windows theme change with a basemap that doesn't follow it.
            return;
        }

        Map.MapStyle = style;

        // A style change makes the map clear to light gray again, so cover it until tiles redraw.
        if (_mapRevealStarted)
        {
            _mapRevealStarted = false;
            MapCoverFadeOut.Stop();
            MapCover.Opacity = 1;
            MapCover.Visibility = Visibility.Visible;
            RevealMapOnFirstShow();
        }
    }

    private async void RevealMapOnFirstShow()
    {
        if (_mapRevealStarted)
        {
            return;
        }

        _mapRevealStarted = true;
        await WaitForFirstMapFrameAsync();
        if (!_isClosed)
        {
            MapCoverFadeOut.Begin();
        }
    }

    // WinUIEx.Maps clears to light gray (#F0F0F0) until tiles arrive, so wait for the first frame.
    private Task WaitForFirstMapFrameAsync() =>
        RadarAnimator.WaitForTilesAsync(Map, MapRevealTimeout, MapRevealFallbackDelay);

    private void MapCoverFadeOut_Completed(object sender, object e) => MapCover.Visibility = Visibility.Collapsed;

    private void UpdateHomePin()
    {
        if (!SettingsService.ShowLocationPin || SettingsService.HomeLocation is not { } home)
        {
            if (_homePin is not null)
            {
                _pinLayer.MapElements.Remove(_homePin);
                _homePin = null;
            }

            return;
        }

        Geopoint point = new(new BasicGeoposition { Latitude = home.Lat, Longitude = home.Lon });
        if (_homePin is null)
        {
            FontIcon pinVisual = new()
            {
                Glyph = "", // Location
                FontSize = 24,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.DeepSkyBlue),
            };
            _homePin = new MapIcon(pinVisual, point) { NormalizedAnchorPoint = new Point(0.5, 0.5) };
            _pinLayer.MapElements.Add(_homePin);
        }
        else
        {
            _homePin.Location = point;
        }
    }

    private async void RefreshDeviceLocationIfStale()
    {
        if (SettingsService.LocationMode != LocationMode.Device
            || DateTime.UtcNow - s_lastDeviceLocationUtc < DeviceLocationRefresh)
        {
            return;
        }

        s_lastDeviceLocationUtc = DateTime.UtcNow;
        (double Lat, double Lon)? point = await LocationService.TryGetDeviceLocationAsync(TimeSpan.FromSeconds(10));
        if (point is { } p && RadarRegion.Find(p.Lat, p.Lon) is { } region)
        {
            // Only the pin and the alerts move; the saved default view is the user's choice. A new
            // region is the exception, because its radar is nowhere near that view.
            bool changedRegion = region != RadarRegion.ForHome(SettingsService.HomeLocation);
            SettingsService.HomeLocation = p;
            if (!_isClosed)
            {
                UpdateHomePin();
                _alerts.OnLocationChanged();
                _forecast.OnLocationChanged();
                if (changedRegion)
                {
                    ShowHomeRegion();
                    if (_isPopupVisible)
                    {
                        _ = GoToDefaultViewAsync(MapAnimationKind.Default);
                    }
                }
            }
        }
    }

    private void OnNetworkStatusChanged(object? sender, EventArgs e)
    {
        // Raised on a background thread; recheck right away rather than waiting for the next refresh.
        DispatcherQueue.TryEnqueue(() =>
        {
            // The radar is paused behind a page; going back to the map refreshes old data.
            if (_isPopupVisible && _coveringPage is null)
            {
                _ = _radar.RefreshAsync();
            }
        });
    }

    private void UpdateStatus()
    {
        LoadingRing.IsActive = _radar.IsLoading;
        (string Title, string Message)? notice = ConnectionStatus.Describe(
            _radar.LastRefreshFailed, _radar.IsDelayed, _warnings.LastRefreshFailed, _alerts.Problem, ConnectivityService.IsInternetAvailable);
        if (notice is { } text)
        {
            ConnectionBar.Title = text.Title;
            ConnectionBar.Message = text.Message;
        }

        ConnectionBar.IsOpen = notice is not null;
    }

    private void OnAlertsChanged()
    {
        AlertBar.Show(_alerts.Alerts);
        UpdateStatus();
    }

    private void AlertBar_DetailsRequested(object? sender, EventArgs e)
    {
        if (_alertsPage is null)
        {
            _alertsPage = new AlertsPage(ShowMainPage);
            AddCoveringPage(_alertsPage);
        }

        CoverMap(_alertsPage);
        _alertsPage.OnShown(_alerts.Alerts);
    }

    private void OnFrameChanged()
    {
        PlayIcon.Glyph = _radar.IsPlaying ? "" : "";
        ToolTipService.SetToolTip(PlayButton, _radar.IsPlaying ? "Pause loop" : "Play loop");
        AutomationProperties.SetName(PlayButton, _radar.IsPlaying ? "Pause radar loop" : "Play radar loop");
        UpdateFrameSlider();
        UpdateScanTime();
    }

    /// <summary>Shows when the displayed frame was scanned, and how long ago that is by now.</summary>
    private void UpdateScanTime()
    {
        if (_radar.CurrentTime is not DateTime scanUtc)
        {
            // No frames yet, or one whose scan time couldn't be read.
            FrameTimeRun.Text = _radar.FrameCount == 0 ? "Loading…" : "Latest radar";
            FrameDetailRun.Text = string.Empty;
            AutomationProperties.SetName(FrameTimeText, FrameTimeRun.Text);
            LiveDot.Opacity = 1;
            return;
        }

        TimeSpan age = DateTime.UtcNow - scanUtc;
        string time = $"{scanUtc.ToLocalTime():t}";
        string detail = _radar.IsBuffering ? "loading…" : ScanAge.Describe(age);
        FrameTimeRun.Text = time;
        FrameDetailRun.Text = $"· {detail}";
        AutomationProperties.SetName(FrameTimeText, $"Radar scan from {time}, {detail}");

        // Dim the dot for older frames so the loop position is visible at a glance.
        LiveDot.Opacity = age < TimeSpan.FromMinutes(10) ? 1 : 0.35;
    }

    private void UpdateFrameSlider()
    {
        int count = _radar.FrameCount;
        bool show = count > 1 && _scrubberOpen;
        FrameScrubber.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            return;
        }

        _syncingFrameSlider = true;
        FrameSlider.Maximum = count - 1;
        FrameSlider.Value = _radar.CurrentIndex;
        _syncingFrameSlider = false;
    }

    private void FrameSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_syncingFrameSlider)
        {
            _radar.ShowFrame((int)Math.Round(e.NewValue));
        }
    }

    private void HideScrubberButton_Click(object sender, RoutedEventArgs e)
    {
        // Only this button closes the scrubber; it also returns to the newest frame.
        _scrubberOpen = false;
        _radar.Stop();
        Map.Focus(FocusState.Programmatic);
    }

    private void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_radar.IsPlaying)
        {
            _radar.Pause();
        }
        else
        {
            _scrubberOpen = true;
            _radar.Play();
        }
    }

    private void RainOrSnowButton_Click(object sender, RoutedEventArgs e) =>
        SettingsService.RadarView = RainOrSnowButton.IsChecked == true ? RadarView.PrecipitationType : RadarView.Strength;

    private async void RecenterButton_Click(object sender, RoutedEventArgs e) =>
        await GoToDefaultViewAsync(MapAnimationKind.Default);

    private void SaveViewButton_Click(object sender, RoutedEventArgs e) => SaveCurrentViewAsDefault();

    private async void CopyImageButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await CopyMapImageToClipboardAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Copy as image failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Copies what the user sees (map + radar, without the toolbar, corner buttons or forecast) to the clipboard as a PNG.
    /// The map is GPU-rendered and invisible to RenderTargetBitmap, so the window is read from the screen.
    /// </summary>
    private async Task CopyMapImageToClipboardAsync()
    {
        // Hide the controls and let the compositor present a frame without them.
        Overlay.Opacity = 0;
        CornerButtons.Opacity = 0;
        try
        {
            await Task.Delay(120);

            System.Drawing.Point origin = default;
            PInvoke.ClientToScreen(_hwnd, ref origin);
            Windows.Graphics.SizeInt32 size = AppWindow.ClientSize;

            // The forecast is below the map and isn't part of the picture.
            if (Forecast.Visibility == Visibility.Visible)
            {
                size.Height -= (int)Math.Round(Forecast.ActualHeight * Root.XamlRoot.RasterizationScale);
            }

            using System.Drawing.Bitmap bitmap = new(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(origin.X, origin.Y, 0, 0, new System.Drawing.Size(size.Width, size.Height));
            }

            InMemoryRandomAccessStream stream = new();
            using (MemoryStream png = new())
            {
                bitmap.Save(png, ImageFormat.Png);
                Stream output = stream.AsStreamForWrite();
                await output.WriteAsync(png.ToArray());
                await output.FlushAsync();
            }

            DataPackage package = new();
            package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
            Clipboard.SetContent(package);
            Clipboard.Flush();
            SetCopyConfirmed(true);
            _copiedTickTimer.Stop();
            _copiedTickTimer.Start();
        }
        finally
        {
            Overlay.Opacity = 1;
            CornerButtons.Opacity = 1;
        }
    }

    private void SetCopyConfirmed(bool confirmed)
    {
        CopyIcon.Opacity = confirmed ? 0 : 1;
        CopiedIcon.Opacity = confirmed ? 1 : 0;
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => App.Current.ShowSettings();

    private void Escape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_coveringPage is not null)
        {
            ShowMainPage();
        }
        else
        {
            HidePopup();
        }
    }
}
