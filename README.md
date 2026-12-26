# Tray Radar

![The Tray Radar flyout open above the taskbar, showing a band of rain over New England](docs/screenshot.png)

Click the tray icon to see live NWS weather radar, pan around, then click away and the flyout closes.

Tray Radar is a WinUI 3 app that lives in the Windows notification area. It has no main window: the tray icon opens a small, always-on-top flyout anchored next to the icon, showing the NOAA radar mosaic over an Azure Maps basemap.

## Features

- **Radar:** NOAA/NWS base reflectivity mosaic (WMS from opengeo.ncep.noaa.gov), which is the same data as radar.weather.gov. The frame list refreshes every 2 minutes while the flyout is open.
- **Scan age:** the toolbar shows when the scan on screen was taken and how long ago that was, and the age keeps counting while the flyout is open. A new scan is normally 1 to 4 minutes old when it arrives. If the newest one is more than 15 minutes old, the flyout says that radar data is delayed.
- **Loop:** the toolbar's play button loops through up to 10 scans about 6 minutes apart, ending with the newest, so roughly the last hour. A slider lets you scrub to a single frame, and it stays on that scan while new ones arrive.
- **Rain or snow view:** the toolbar's snowflake button switches the radar from how strong the precipitation is to what kind it is (NOAA's precipitation type layer): snow, cold rain, rain, hail, heavy showers or tropical rain. The loop and slider work in both views, and the app remembers your choice. The type is NOAA's estimate, and it has no category for sleet or freezing rain, so those show as something else. "Tropical" describes very moist air, so it can appear far from the tropics.
- **Color key:** the ⓘ button at the lower left of the map shows or hides it, and the app remembers your choice. It's hidden until you turn it on. It explains the colors of the current view, and is included in copied images while shown. For strength it uses the FAA's words for weather radar: light (below 30 dBZ), moderate (to 40), heavy (to 50) and extreme.
- **Warnings on the map:** outlines the areas under a National Weather Service tornado (red), severe thunderstorm (yellow), flash flood (green), snow squall (purple) or special marine (orange) warning. You can turn them off in Settings.
- **Alerts at your location:** a banner shows the most serious weather alert in effect there, of any type, and how many more there are. Click it to read them all in full. With no alerts, there's no banner. Alerts are checked only while the flyout is open, so there are no notifications.
- **Next few hours:** a strip under the map shows the hour in progress and the five after it at your location: temperature and chance of precipitation, with the forecast's short description on hover. It's the National Weather Service hourly forecast, for your saved location rather than wherever you've moved the map. It's downloaded again only when it's more than 30 minutes old, is left out of copied images, and hides if it can't be fetched. The thermometer button at the lower left of the map shows or hides it, as does a switch in Settings.
- **Basemap:** Azure Maps, rendered with [WinUIEx.Maps](https://github.com/dotMorten/WinUIEx.Maps). Styles: match Windows theme, Road, Night, Grayscale, Satellite.
- **Location:** your device location or a US ZIP code. ZIP codes are looked up offline in the bundled Census ZCTA centroids.
- **Coverage:** the 50 states, Puerto Rico, the U.S. Virgin Islands, Guam and the Northern Mariana Islands. NOAA publishes a separate radar mosaic for the lower 48, Alaska, Hawaii, the Caribbean and Guam. The app shows the one for your location, so panning into another of those areas shows no radar. Adak and the Aleutians west of it are outside the Alaska mosaic. If your device moves to another area, the map goes to your new location, and your saved default view is kept for when you return.
- **Default view:** the pin button saves the current view as the one the flyout opens to. The home button returns to that view. Every open starts at the default view.
- **Light dismiss:** the flyout hides when it loses focus, and clicking the tray icon again toggles it.
- **Resizing:** drag an edge or corner of the flyout to resize it. It can get shorter than its starting size, but not narrower. It reopens next to the tray icon at that size, scaled for the display it opens on and shrunk if it wouldn't fit.
- **Tray menu:** right-click the icon for Open radar, Settings, and Exit.
- **Settings:** location, basemap style, radar opacity, showing a pin at your location, showing warnings on the map, showing the forecast, resetting the default view, and Start with Windows. Settings open as a page inside the flyout (Escape or the back button returns to the map), and About shows the app version.
- **Theme-aware tray icon:** a dark glyph on a light taskbar and a white glyph on a dark one. The icon follows the Windows (taskbar) theme, not the app theme, and switches live.
- **Single instance:** launching the app again opens the running instance's flyout instead of adding a second tray icon.
- **Offline handling:** when radar data can't be fetched, the flyout says so and retries every 30 seconds. When the connection returns, the frame layers are rebuilt so tiles that failed while offline load again. Warnings and alerts are fetched separately, so a problem with one doesn't affect the radar. The flyout says when they can't be checked, so a missing banner never hides a failed check.

## Privacy

Tray Radar makes network requests only while the flyout is open:

- **NOAA** (`opengeo.ncep.noaa.gov`) gets requests for the radar and warning tiles of the area you're viewing.
- **The National Weather Service** (`api.weather.gov`) gets your saved location, rounded to 2 decimal places (about 1 km), to look up alerts and the hourly forecast. With the forecast turned off, it's sent only for alerts.
- **Azure Maps** gets requests for the basemap tiles of the area you're viewing.

Your location and settings are stored only on your PC, and ZIP codes are looked up offline.

## Install

[<img src="docs/MSIX.svg" alt="Install TrayRadar (MSIX)" width="212">](https://github.com/Tray-Land/tray-radar/releases/latest/download/TrayRadar.appinstaller)

Download [TrayRadar.appinstaller](https://github.com/Tray-Land/tray-radar/releases/latest/download/TrayRadar.appinstaller) and open it. Windows installs the right version for your PC (x64 or ARM64), plus the Windows App Runtime if it's missing, and keeps Tray Radar up to date: it checks for a new release when the app starts and in the background.

- Requires Windows 10 1809 (build 17763) or later, x64 or ARM64.
- Installed 1.1.1 or earlier from the `.msix` files? Open the `.appinstaller` once. It upgrades the app in place, keeps your settings, and turns on automatic updates.

## Build from source

You need:

- [.NET 11 SDK](https://dotnet.microsoft.com/download).
- **Developer Mode** turned on (Settings > System > For developers), so the app can be registered with package identity.
- An [Azure Maps](https://learn.microsoft.com/azure/azure-maps/) subscription key for the basemap. It's optional: without one, the radar draws over a blank background.

### Setup

1. Copy `OAuth.resw.sample` to `OAuth.resw` in the repository root. `OAuth.resw` is gitignored.
2. Paste your Azure Maps key into the `AzureMapsKey` value in it.
3. From the repository root, build and run with package identity:

   ```powershell
   $Platform = if ($env:PROCESSOR_ARCHITECTURE -eq 'AMD64') { 'x64' } else { $env:PROCESSOR_ARCHITECTURE }
   dotnet run -c Debug -p:Platform=$Platform
   ```

   `dotnet run` goes through the `Microsoft.Windows.SDK.BuildTools.WinApp` package, which registers a loose-layout package with the [winapp CLI](https://github.com/microsoft/WinAppCli) and launches the app by AUMID. Package identity is required for settings storage (`ApplicationData`), the startup task, and resource loading.

On first run, an onboarding window asks where to center the radar. After that, the app runs from the tray only. Look in the taskbar overflow (^) if the icon is hidden.

To build without running:

```powershell
dotnet build -c Debug -p:Platform=$Platform
```

To run the tests:

```powershell
dotnet test TrayRadar.Tests
```

The tests are a plain .NET project that links in the source files that use no Windows APIs, so they run without building the app. To cover another file, add it to the links in `TrayRadar.Tests/TrayRadar.Tests.csproj`.

### Releases

1. Bump `Identity/@Version` in `Package.appxmanifest`, then commit and push.
2. From a PowerShell session that has the maintainer's `sign-msix` function, run `.\build-msix-for-gh.ps1`. It builds a signed x64 + ARM64 `.msixbundle` and the `TrayRadar.appinstaller` feed, checks them, and creates a draft GitHub release.
3. Publish the draft as the latest release without changing its tag (the feed's download addresses use it), then run `.\build-msix-for-gh.ps1 -VerifyPublished`.

`.\build-msix-for-gh.ps1 -SkipRelease -NoSign` checks the whole build without signing. The script is a copy of the one in the `winui-tray-app` skill; fix it there, not here.

## Project layout

| Path | What it holds |
|---|---|
| `App.xaml.cs` | Tray icon, context menu, single-instance mutex and "show flyout" event, crash logging |
| `Views/RadarFlyoutWindow` | The flyout: map, toolbar, frame slider, light dismiss, status messages |
| `Views/OnboardingWindow` | First-run location prompt |
| `Views/SettingsPage` | Settings page shown inside the flyout: location, map, startup, and About (with the app version) |
| `Views/AlertsPage`, `Controls/AlertCard` | Page inside the flyout with the full text of every alert |
| `Controls/AlertBanner` | The banner for alerts at your location |
| `Controls/ForecastStrip`, `Controls/ForecastCell` | The next few hours at your location, under the map |
| `Controls/ColorKey` | The key to the radar's colors, for each view |
| `Controls/LocationPicker` | Shared "device location or ZIP code" control used by onboarding and settings |
| `Controls/RadarAnimator.cs` | One tile layer per radar scan, loop playback, frame prefetch, periodic refresh |
| `Controls/WarningOverlay.cs` | The tile layer that outlines warning areas, and its refresh |
| `Services/RadarService.cs`, `Services/WarningAreaService.cs` | The radar and warning layers: which scan times to use and their tile URLs |
| `Services/WmsTiles.cs` | Reads scan times from the WMS capabilities and builds tile URLs for any layer |
| `Services/AlertService.cs`, `Services/WeatherAlert.cs` | Fetches, filters and ranks the alerts at a point, and words their times |
| `Services/AlertMonitor.cs` | Keeps the alerts for your location current while the flyout is visible |
| `Services/ForecastService.cs`, `Services/ForecastCache.cs` | Reads the hourly forecast, and keeps the last one so it isn't downloaded again too soon |
| `Services/ForecastMonitor.cs` | Keeps the forecast strip current while the flyout is visible |
| `Services/ForegroundPoller.cs`, `Services/PollSchedule.cs` | Repeats a request while the flyout is visible, backing off when it fails |
| `Services/ConnectionStatus.cs` | Words the notice for data that couldn't be fetched or is out of date |
| `Services/ScanAge.cs` | Words a scan's age, and decides when radar data counts as delayed |
| `Services/NoaaHttp.cs` | The HTTP client shared by all NOAA requests |
| `Services/FramePicker.cs` | Picks which scans become loop frames, and which frame to show after a refresh |
| `Services/LocationService.cs` | Device geolocation |
| `Services/RadarRegion.cs` | The five radar areas: where each accepts a location, and the bounds of its mosaic |
| `Services/ZipLookupService.cs` | Offline ZIP code to coordinate lookup from `Assets/Data/zcta.csv` |
| `Services/SettingsService.cs` | Typed wrapper over `ApplicationData.LocalSettings` |
| `Services/WindowPlacementService.cs` | Positions the flyout next to the tray icon, whichever edge the taskbar is on |
| `Services/SystemThemeService.cs` | Watches the registry for Windows light/dark theme changes |
| `Services/StartupService.cs` | The MSIX startup task behind "Start with Windows" |
| `Services/ConnectivityService.cs` | Network status hints used to explain failed requests |
| `Services/Secrets.cs` | Reads the Azure Maps key from the compiled `OAuth` resources |
| `NativeMethods.txt` | Win32 APIs generated by [CsWin32](https://github.com/microsoft/CsWin32) |
| `TrayRadar.Tests` | Unit tests for the code that uses no Windows APIs |
| `tools/Build-ZipData.ps1` | Regenerates the ZIP code data |
| `build-msix-for-gh.ps1` | Builds, signs and verifies a release, and drafts it on GitHub |

## How it works

**Regions.** `RadarRegion` picks the mosaic from your home location. Each region has two boxes: a tight one around the land, which decides whether a location is accepted, and the wider bounds of NOAA's mosaic, which limit the tile requests. When the region changes, the radar frames and warning outlines are replaced.

**Radar frames.** `RadarService` reads the `time` dimension from the WMS `GetCapabilities` response and keeps only listed scan times, because the service doesn't interpolate between scans. `RadarAnimator` adds one WinUIEx.Maps `TileLayer` per scan. Hidden frames stay at 0.001 opacity rather than 0, because WinUIEx.Maps skips loading tiles for fully transparent layers. That opacity is low enough to round to nothing when rendered. Playback waits until the map has drawn a new frame's tiles, or for 4 seconds if the map doesn't confirm it. That's what the buffering indicator means.

Every change to the map's layers makes the app wait for the map's render thread. Switching between the two views therefore replaces all the frames in one or two changes, not one layer at a time.

`FramePicker` takes the scan nearest each 6-minute mark on the clock, plus the newest scan. Because the marks don't move, a new scan adds one frame and leaves the others, with their tiles, in place. On a refresh, the new frame loads behind the one on screen and takes over once the map has drawn it, so the view doesn't blink.

**Warnings and alerts.** These come from two services, because neither is enough alone. The map layer covers only five short-lived warning types. Most other alerts, such as winter storm warnings, are issued for whole zones and have no shape to draw, so they appear only in the banner.

`WarningOverlay` reads the layer's update time every 2 minutes. When it changes, the new outlines load in a hidden layer and then replace the old ones. The map doesn't report tiles that fail to load, so reading the time first is also how the app notices that the service is down. If that fails, the last outlines stay up and the flyout says new warnings may be missing.

`AlertMonitor` checks `api.weather.gov` every 2 minutes. `AlertService` drops test messages and alerts that are over, then sorts the rest by severity, urgency and newest first. After a failed check, the last alerts stay up and the flyout says new ones may be missing.

Both retry after 30 seconds, then wait longer after each failure, up to 10 minutes.

**Forecast.** `api.weather.gov` takes two requests: one for a point, which gives the address of its hourly forecast, and one for that address. The address is saved and looked up again only if the location changes or the address stops working. `ForecastMonitor` checks every minute to drop hours that have passed, and `ForecastCache` downloads only when its copy is 30 minutes old.

**Flyout placement.** WinUIEx's `TrayIcon` doesn't expose its message window, so `WindowPlacementService` reads it by reflection and calls `Shell_NotifyIconGetRect` to find the icon. If that fails, for example because the icon is in the overflow area or WinUIEx internals changed, it falls back to the cursor position and the taskbar edge.

**Settings.** All settings are stored in `ApplicationData.LocalSettings`. Every read falls back to a default, so a missing or corrupt value never crashes the app.

## ZIP code data

`Assets/Data/zcta.csv` is generated from the US Census Bureau ZCTA Gazetteer. It has `zip,lat,lon` rows for ZIP code areas in the regions the app covers. To regenerate it:

```powershell
pwsh tools/Build-ZipData.ps1            # uses the 2025 Gazetteer
pwsh tools/Build-ZipData.ps1 -Year 2026 # a different year
```

The script's bounding boxes must match the `Coverage` boxes in `Services/RadarRegion.cs`.

## Troubleshooting

- **The map is blank but radar shows:** `OAuth.resw` is missing, or `AzureMapsKey` is empty. The key is compiled into the app's resources, so rebuild after adding it.
- **No radar or an offline message:** check that `opengeo.ncep.noaa.gov` is reachable. The app retries every 30 seconds.
- **"Radar data is delayed":** NOAA's server answers but has no recent scans, so there's nothing to fix on your PC, unless its clock is wrong. The notice goes away when new scans arrive.
- **"Can't check for weather alerts":** check that `api.weather.gov` is reachable. The radar keeps working without it.
- **"Weather alerts aren't available here":** your saved location is outside the United States, for example just across the Canadian border.
- **The forecast is missing:** check that it's turned on in Settings and that `api.weather.gov` is reachable. There's none for a location outside the United States.
- **"Use my device location" fails:** turn on location access in Settings > Privacy & security > Location, or enter a ZIP code.
- **The "Start with Windows" switch is disabled:** the app is running without package identity. Launch it with `dotnet run`.
- **The app crashes:** unhandled exceptions are appended to `%TEMP%\TrayRadar-crash.log`.
- **Launch fails because an old instance is running:** exit it from the tray menu, or run `taskkill /IM TrayRadar.exe /F`.
- **Remove the dev registration:** run `winapp unregister` from the repository root.

## Credits and licensing

- Radar data, warnings, weather alerts and forecast: NOAA / National Weather Service.
- Basemap: Azure Maps.
- ZIP code locations: US Census Bureau ZCTA Gazetteer.
- Map control: [WinUIEx.Maps](https://github.com/dotMorten/WinUIEx.Maps) by Morten Nielsen. Tray icon and window helpers: [WinUIEx](https://github.com/dotMorten/WinUIEx).
- The tray-only app pattern and flyout placement are adapted from [Traydio](https://github.com/TheJoeFin/Traydio).

WinUIEx.Maps is free for noncommercial use. Commercial use requires an active GitHub Sponsorship of dotMorten at $10/month or more. See the package's LICENSE.md.
