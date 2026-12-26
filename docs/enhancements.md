# Enhancement tracker

Planned fixes and features for Tray Radar, with enough detail to start any item in a fresh session.

Last updated: 2026-12-25. Written against commit `d8e58c7` (version 1.2.1). The line numbers under FEAT-4 are from before it was built.

## How to use this file

1. Pick an item from the status table. Fixes come first unless the user says otherwise.
2. Read its section, then check that the code still matches. Line numbers date from the commit above, so search for the method name if they have moved.
3. Set the item to **In progress** when you start.
4. When it's finished, set it to **Done**, add the commit or PR, and tick its checklist. Do this in the same commit as the code.
5. Add a line to the [session log](#session-log), including anything you learned that would change another item.

IDs are permanent. Don't renumber or reuse them.

Statuses: **To do**, **In progress**, **Done**, **Needs decision** (waiting on the user), **Dropped** (say why).

## Status

| ID | Item | Size | Status | Commit or PR |
|---|---|---|---|---|
| [FIX-1](#fix-1-refreshing-replaces-every-radar-frame) | Refreshing replaces every radar frame | Small | Done | "Keep radar frames and map position across changes" |
| [FIX-2](#fix-2-refreshing-undoes-scrubbing) | Refreshing undoes scrubbing | Small | Done | "Keep radar frames and map position across changes" |
| [FIX-3](#fix-3-changing-any-map-setting-resets-the-map) | Changing any map setting resets the map | Small | Done | "Keep radar frames and map position across changes" |
| [TEST-1](#test-1-add-a-test-project) | Add a test project | Small | Done | "Keep radar frames and map position across changes" |
| [FEAT-1](#feat-1-severe-weather-warnings) | Severe weather warnings | Medium | Done | "Show weather warnings and alerts" |
| [FEAT-2](#feat-2-rain-or-snow-view) | Rain or snow view | Small | Done | "Add a rain or snow view and a color key" |
| [FEAT-3](#feat-3-next-few-hours) | Next few hours | Medium | Done | "Show the next few hours of forecast" |
| [FEAT-4](#feat-4-alaska-hawaii-puerto-rico-and-guam) | Alaska, Hawaii, Puerto Rico and Guam | Medium | Done | "Cover Alaska, Hawaii, Puerto Rico and Guam" |
| [FEAT-5](#feat-5-tray-icon-that-shows-rain-at-your-location) | Tray icon that shows rain at your location | Medium | Needs decision | |
| [POL-1](#pol-1-color-key) | Color key | Small | Done | "Add a rain or snow view and a color key" |
| [POL-2](#pol-2-scan-age-and-delayed-data-notice) | Scan age and delayed-data notice | Small | Done | "Show the scan's age and when radar data is delayed" |
| [POL-3](#pol-3-keyboard-shortcuts) | Keyboard shortcuts | Small | To do | |
| [POL-4](#pol-4-readme-catch-up) | README catch-up | Small | To do | |
| [POL-5](#pol-5-small-cleanups) | Small cleanups | Small | Done | "Keep radar frames and map position across changes" |

**Suggested order** (a proposal, not yet agreed with the user):

1. FEAT-1.
2. POL-1 and FEAT-2 together, because the rain or snow view needs its own color key.
3. POL-2, POL-3 and POL-4 whenever convenient.
4. FEAT-3, then FEAT-4.
5. FEAT-5 only after its decision is made.

## Open decisions

| Decision | Affects | Why it's open |
|---|---|---|
| May the app make network requests while the flyout is closed? | FEAT-5, and any warning notification | `CLAUDE.md` says network work runs only while the flyout is visible. The `winui-tray-app` skill allows an exception for state shown on the tray icon, if the user turns it on and the reason is written down. |

## Rules that apply to every item

- Load the `winui-tray-app` skill before changing the flyout, tray icon, polling, settings or packaging.
- Anything the flyout starts must stop in both `HidePopup` and `CloseWindow`.
- Release builds are trimmed. Parse JSON with source-generated `System.Text.Json` contexts, and check new features in a Release build.
- Put pure logic in classes that use no Windows APIs, so tests can cover it.
- Format numbers in URLs with `CultureInfo.InvariantCulture`.
- Update `README.md` when a feature changes.
- Check UI changes in the running app, in light and dark themes.

---

## Fixes

### FIX-1: Refreshing replaces every radar frame

**Problem.** NOAA publishes a scan about every 2 minutes, and the app refreshes every 2 minutes. `RadarService.GetFrameTimesAsync` (`Services/RadarService.cs:53`) walks back from the newest scan and picks frames 6 minutes apart. Each new scan shifts the starting point, so the whole set of picks changes.

**Evidence.** Measured on a real list of 60 scans: the picks before and after one new scan had 0 of 10 frames in common.

**Effect.**

- Tiles for all 10 frames are downloaded again on nearly every refresh.
- A playing loop stalls for about 4 seconds (`RadarAnimator.WarmUp`) while the new frames load.
- `ReplaceFrames` removes the old layers before the new ones have tiles, so the still view probably blinks. This comes from reading the code and hasn't been seen in the running app.

**Approach.**

1. Move the picking into a pure class, such as `Services/FramePicker.cs`, that takes the scan times and returns the picks.
2. Divide time into fixed 6-minute slots (UTC ticks divided by 6 minutes). Keep the first scan in each slot, plus the newest scan overall, and return the last 10.
3. In `ReplaceFrames`, keep the outgoing newest frame visible until the incoming one has drawn. `WaitForTilesAsync` already provides that signal.

Simulated on the same scan list over 6 consecutive scans, step 2 added exactly 1 new frame each time.

The gap before the newest frame will vary from about 2 to 6 minutes. That's expected.

**Outcome.** Step 2 changed: `FramePicker` takes the scan *nearest* each 6-minute mark, not the first one in each slot. NOAA's scans land within seconds of even minutes, on either side of a mark, so "first in slot" gave frames alternating about 4 and 8 minutes apart. "Nearest" is just as stable and keeps them about 6 minutes apart. For step 3, new frames load in `_incoming` behind the current ones and join the loop once the map has drawn them.

**Done when**

- [x] One new scan changes at most two frames, proven by a test.
- [x] The newest scan is always the last frame.
- [x] Empty lists, a single scan and lists with gaps are tested.
- [x] The still view doesn't blink across a refresh in the running app.
- [x] The loop plays through a refresh with no long stall.
- [x] The README's description of the loop is still correct.

### FIX-2: Refreshing undoes scrubbing

**Problem.** `RadarAnimator.ReplaceFrames` (`Controls/RadarAnimator.cs:358`) selects the newest frame whenever the loop isn't playing. If you pause or scrub to an older frame, the next refresh that finds a new scan moves you to the newest one.

There's a related slip while playing: `_current` is an index, so removing old frames from the front makes it point at a different scan.

**Approach.** Before changing the list, remember the time of the frame on screen and whether it was the newest.

- If it was the newest and the loop isn't playing, move to the new newest frame, as now.
- Otherwise find the same scan time in the new list, or the closest one if it has aged out.

Depends on FIX-1. Until that's fixed, the frame being viewed nearly always disappears on refresh.

**Done when**

- [x] Pausing on an older frame survives a refresh.
- [x] Viewing the newest frame still follows new scans.
- [x] A playing loop doesn't skip or repeat a frame at a refresh.
- [x] The "which frame next" logic is tested.

### FIX-3: Changing any map setting resets the map

**Problem.** Every map setting raises the same `SettingsService.MapSettingsChanged` event. `RadarFlyoutWindow.OnMapSettingsChanged` (`Views/RadarFlyoutWindow.xaml.cs:362`) then does everything: reapplies the map style, covers the map until it redraws, updates the pin, and animates back to the default view.

**Effect.** Changing the opacity, the pin or the basemap loses the place you had panned to. Dragging the opacity slider repeats all of that work on every step.

**Approach.** Say what changed when raising the event, for example with an enum of `Style`, `Opacity`, `Pin` and `View`, and handle only that part.

| Change | Should do |
|---|---|
| Basemap style | Apply the style and cover the map until it redraws |
| Opacity | Set `_radar.Opacity` |
| Location pin | Update the pin |
| New location, or reset default view | Update the pin and go to the default view |

`ApplyMapStyle` also runs when the Windows theme changes. It should return early if the resulting style is the same.

**Done when**

- [x] Pan the map, change the opacity, go back: the view hasn't moved.
- [x] The same is true for the pin and the basemap.
- [x] A new ZIP code and "Reset default view" still move the map.
- [x] The map isn't covered again when only the opacity changes.

### TEST-1: Add a test project

**Problem.** The repo has no tests, although `AGENTS.md` requires them.

**Approach.** Create `TrayRadar.Tests` with MSTest, and link in the source files that use no Windows APIs. This is the skill's "linked files" option, and it avoids building the WinUI app to run tests.

**Watch out.** `TrayRadar.csproj` sits in the repo root, so it compiles every `.cs` file below it by default. The `DefaultItemExcludes` line in it keeps the test folder out of the app build. Also add the project to `TrayRadar.slnx`.

**Good first targets**

- The frame picker from FIX-1.
- `ZipLookupService.IsWellFormed`. This file uses no Windows APIs, so it can be linked as is.
- `RadarService.BuildTileUrl`, including its time format.

**Done when**

- [x] `dotnet test` passes from the repo.
- [x] The app still builds in Debug and Release.
- [x] The README explains how to run the tests.

---

## Features

### FEAT-1: Severe weather warnings

**Why.** Radar shows where the storm is. Warnings say whether it's dangerous.

This has two parts that cover different things, and each is useful alone.

#### Part A: warning areas on the map

NOAA serves these from the same server as the radar, as map tiles in the same format.

- Endpoint: `https://opengeo.ncep.noaa.gov/geoserver/wwa/warnings/ows`, layer `warnings`.
- **It covers only five short-lived warning types:** tornado, severe thunderstorm, flash flood, snow squall and special marine. Winter storm, wind and ordinary flood warnings aren't in it.
- It has scan times like the radar does, so warnings could later follow the loop. Start with the latest only.
- Styles offered: `wwa_warnings_fill`, `wrn_no_outline`, `wwa_warnings`.
- Severe thunderstorm and special marine warnings are drawn in nearly the same yellow.

Approach: add one `TileLayer` above the radar frames and below the pin, plus a "Show warnings" setting that's on by default. Refresh it with the radar. The time isn't part of the URL when asking for the latest, so confirm that a refresh really fetches new tiles.

#### Part B: a banner for alerts at your location

- Request: `https://api.weather.gov/alerts/active?point={lat},{lon}`. No key is needed.
- It's tiny when nothing is active (227 bytes in testing).
- It covers every alert type, including winter storms. Most alerts are issued by zone and have no shape to draw (615 of 771 when checked), so they can only appear here, not on the map.
- Useful fields: `event`, `headline`, `severity`, `urgency`, `ends`, `expires`, `description`, `instruction`.

Approach: show an `InfoBar` in the flyout's overlay, near the existing `ConnectionBar`. Show the most severe alert, say how many more there are, and open the full text on click. Check on opening and then every 2 minutes while visible.

**Privacy.** Part B sends the saved location to the National Weather Service. Round it to 2 decimal places (about 1 km) and mention it in the README.

**Not included.** Notifications while the flyout is closed. That needs the open decision above.

**Outcome.** Four things differ from the approach above:

- Warning areas use the `wwa_warnings` style, which draws outlines only. The fill style hides the radar and gives severe thunderstorm and special marine warnings the same color. As outlines, they're yellow and orange.
- Tiles do include a time. The map doesn't report tiles that fail to load, so `WarningOverlay` reads the layer's latest time first. That shows whether the service is up, and a new time means a new address, so new tiles are fetched.
- The overlay refreshes on its own 2-minute timer, not with the radar, so a radar failure doesn't hold it up.
- The banner is one large button (`Controls/AlertBanner`), not an `InfoBar`. An `InfoBar` with an action button would take three rows at this width.

`api.weather.gov` answers 400 for a point outside the United States. The app's lower-48 box includes places such as Toronto, so the flyout says that alerts aren't available there.

**Done when**

- [x] Warning areas show on the map and can be turned off.
- [x] The pin stays on top, and the radar stays readable underneath.
- [x] An active alert shows a banner, and no alert shows nothing.
- [x] Several alerts at once are handled.
- [x] A failed alert request doesn't affect the radar and never looks like "no alerts".
- [x] All requests stop when the flyout hides.
- [x] Alert parsing and ranking are tested with saved JSON.
- [x] The README and the About credits are updated.

### FEAT-2: Rain or snow view

**Why.** In winter, the most common question is whether it's rain or snow. The current radar can't answer it.

**Data.** `https://opengeo.ncep.noaa.gov/geoserver/conus/conus_pcpn_typ/ows`, layer `conus_pcpn_typ`. It returned 60 scans at about the same spacing as the radar. The scan times are close but not identical, so read its own list.

| Code | Color | Meaning |
|---|---|---|
| WS | Dark blue | Steady rain |
| CS | Cyan | Cool steady rain |
| S | Gray | Snow |
| C | Red | Heavy showers or thunderstorms |
| H | Purple | Hail |
| ST | Bright green | Tropical and steady rain mix |
| CT | Dark green | Tropical and heavy shower mix |

The codes and colors come from NOAA's own legend. The [NWS radar FAQ](https://www.weather.gov/radarfaq) confirms the meanings: warm stratiform (WS), cool stratiform (CS), convective (C), tropical mixes (ST, CT), hail and snow.

**Watch out**

- **It shows type but not strength.** Make it a second view to switch to, not a replacement.
- Snow is gray and rain is blue, which is the opposite of what many people expect. It needs a color key (POL-1).
- There's no category for sleet or freezing rain.

**Approach.** Let `RadarService` take the layer as a parameter, and add a toolbar toggle or a setting. Switching rebuilds the frames through the existing `ClearFrames` and `RefreshAsync`. The toolbar already has five buttons in a 420-pixel flyout, so check the fit.

**Outcome.** A toolbar toggle switches views. `RadarAnimator.SetViewAsync` drops the old frames at once, so old colors never show beside the new key, then reopens on the same moment and keeps a playing loop playing. The sixth button fits because the time text no longer starts with "Radar". The two tropical types share one entry in the key, and the key says that sleet and freezing rain aren't shown separately.

Two bugs turned up. Adding a map layer can let a call from an accessibility tool in, so the view can change in the middle of `LoadFrames`; it now checks for that. And the 30-second retry after a failed refresh really took 2 minutes, because a running `DispatcherQueueTimer` ignores a new `Interval` until `Start` is called again.

**Follow-up (2026-12-25).** Switching views froze the app for up to 1.9 seconds with the old frames still showing, and then the loop held on one frame for about 4 more. Each layer added or removed waits for the map's render thread, and a switch made 20 such changes. `RadarAnimator.ChangeLayers` now makes them as one change by replacing the map's layer collection, and the loop moves on as soon as `WaitForTilesAsync` says the tiles are drawn.

**Done when**

- [x] You can switch between the two views, and the loop and slider work in both.
- [x] The color key matches the current view.
- [x] The choice is remembered.

### FEAT-3: Next few hours

**Why.** Radar shows now and the last hour. People also want to know what's next.

**Data.** National Weather Service, no key needed, in two steps:

1. `https://api.weather.gov/points/{lat},{lon}` returns a `forecastHourly` address. It changes rarely, so save it with the location.
2. That address returns 156 hourly entries (about 160 KB, 0.4 seconds in testing).

Useful fields: `startTime`, `temperature`, `temperatureUnit`, `probabilityOfPrecipitation.value`, `shortForecast`, `isDaytime`.

**Approach.** Add a thin strip at the bottom of the flyout with the next 5 or 6 hours: time, chance of rain and temperature. Keep the forecast in memory for about 30 minutes, and skip hours that have already passed. Don't cover the map credits, which must stay visible.

The forecast is for the saved location, not wherever the map has been panned to, so label it.

**Privacy.** The same rounding and README note as FEAT-1.

**Outcome.** The strip has its own row under the map, so it can't cover the credits or the color key, and copied images stop at the map's bottom edge. It shows six hours, starting with the one in progress. `ForecastCache` is static, because the window is rebuilt after a minute hidden. The lookup address is saved, and looked up again if it starts answering 404. `api.weather.gov/points` answers 404 (not 400, as alerts do) outside the United States, and the strip just stays hidden. The map gets shorter when the strip first appears. A button beside the color key's, at the lower left of the map, shows or hides the strip. The map's credits share that row and wrap beside the buttons. `ShareBottomRowWithCredits` does this by setting the margin of `PART_AttributionContainer` in the map control's template, so check it after upgrading WinUIEx.Maps.

**Done when**

- [x] The strip shows the right hours in local time.
- [x] It can be turned off.
- [x] Reopening the flyout soon after doesn't download the forecast again.
- [x] A failed request hides the strip and leaves the radar alone.
- [x] Parsing and hour selection are tested with saved JSON.

### FEAT-4: Alaska, Hawaii, Puerto Rico and Guam

**Why.** It removes the app's biggest stated limit. All four radar feeds are live in the same format, with 60 scans each.

**Data.** The address pattern is `geoserver/{region}/{region}_bref_qcd/ows`. The matching `{region}_pcpn_typ` layers for FEAT-2 also respond.

| Region | West | East | South | North |
|---|---|---|---|---|
| `conus` | -130 | -60 | 20 | 55 |
| `alaska` | -176 | -126 | 50 | 72 |
| `hawaii` | -164 | -151 | 15 | 26 |
| `carib` | -90 | -60 | 10 | 25 |
| `guam` | 140 | 150 | 9 | 18 |

**Approach.** Add a small region type holding the name and bounds, and choose it from the saved location. Check the lower 48 first, because the `carib` box overlaps southern Florida.

**Places that assume the lower 48**

- `Services/RadarService.cs:12` (`Layer`, `Endpoint`)
- `Controls/RadarAnimator.cs:31` (`ConusBounds`)
- `Services/LocationService.cs:13` (`IsInConus`)
- `Controls/LocationPicker.xaml.cs:39` and `:74`
- `Views/RadarFlyoutWindow.xaml.cs:469`
- `Views/OnboardingWindow.xaml:35` (notice text)
- `Views/SettingsPage.xaml:110` (About text)
- `tools/Build-ZipData.ps1:43` (filter), then regenerate `Assets/Data/zcta.csv`
- `README.md`

**Check first.** Whether the Census ZIP file includes Puerto Rico and Guam. If Guam is missing, those users can still use their device location.

**Outcome.** The Census file includes Puerto Rico, the U.S. Virgin Islands, Guam and the Northern Marianas, so all of them have ZIP lookup (489 rows added). `Services/RadarRegion.cs` holds two boxes per region, because the mosaic bounds in the table are too wide to decide coverage (they take in Havana and Toronto, for example). Tight boxes around the land decide that, and the table's bounds limit the tiles. Alerts and the forecast needed no changes: both answered for every region. A device that moves to another region skips a saved default view outside the new mosaic, without erasing it. Adak (ZIP 99546) is just west of the Alaska mosaic, so it isn't covered. The location picker's status text didn't wrap, which cut off the longer "outside coverage" message; it does now.

**Done when**

- [x] A ZIP code or device location in each region opens on working radar.
- [x] Changing region replaces the frames without a restart.
- [x] Region selection is tested, including Key West and points outside every region.
- [x] Locations with no coverage still get a clear message.

### FEAT-5: Tray icon that shows rain at your location

**Status: needs a decision.** This requires requests while the flyout is closed. See [Open decisions](#open-decisions).

**Why.** You'd know it's raining nearby without clicking anything.

**Data.** NOAA can report the value at a single point, using a `GetFeatureInfo` request in a response of about 250 bytes. Use the precipitation type layer from FEAT-2: in testing, a dry point came back fully transparent and a wet point returned the rain color. The normal radar layer also picks up very faint echoes that aren't rain reaching the ground.

**If approved**

- Off by default, with a setting that explains it checks in the background.
- Its own small service, not `RadarAnimator`. Check about every 10 minutes, and back off when requests fail.
- Swap between a few ready-made icons, each in a light and a dark taskbar version. `App.TrayIconPath` already chooses by theme.
- Put the detail in the tooltip, for example "Tray Radar: snow at your location" (127 characters at most).
- Compare idle memory before and after.
- Update the network rule in `CLAUDE.md` and the README to describe the exception.

A warning notification could follow on the same basis, using the alert request from FEAT-1. Copy the approach in tray-times' `NotificationService.cs`.

**Done when**

- [ ] With the setting off, the app makes no requests while the flyout is closed.
- [ ] The icon is right in both taskbar themes and after a theme change.
- [ ] The icon returns to normal when data is old or unavailable.

---

## Polish

### POL-1: Color key

Nothing explains what the radar colors mean.

NOAA publishes the scale as an image (add `request=GetLegendGraphic&format=image/png&layer=conus_bref_qcd` to the radar address). It's 500 pixels wide with a dark background, so drawing a matching gradient in XAML will look better and follow the theme.

Use words such as "light" and "heavy" rather than only dBZ numbers. Place it so it doesn't cover the map credits. Consider keeping it in copied images: `CopyMapImageToClipboardAsync` hides only the `Overlay` panel.

**Outcome.** `Controls/ColorKey` sits above the map credits and stays in copied images. NOAA's legend image is wrong for heavy rain, so the colors up to 64 dBZ were read off map tiles by comparing them with NOAA's raw grid for the same scan (`mrms.ncep.noaa.gov/2D/MergedBaseReflectivityQC`). Colors above that come from the image. The words are the FAA's: light below 30 dBZ, moderate to 40, heavy to 50, then extreme.

- [x] The key is readable in both themes and over every basemap.
- [x] Screen readers get a useful description.

**Later change.** The key is now hidden until the ⓘ toggle at the lower left of the map is checked, and the choice is saved (`SettingsService.ShowColorKey`). The toggle is left out of copied images.

### POL-2: Scan age and delayed-data notice

The toolbar shows only a clock time. If NOAA stops publishing but its server still answers, the only hint is that the green dot dims after 10 minutes (`UpdateScanTime` in `Views/RadarFlyoutWindow.xaml.cs`).

- Show the age next to the time, such as "10:52 PM · 3 min ago". Space is tight, so the word "Radar" may have to go.
- The text updates only when the frame changes, so it needs a slow timer that stops when the flyout hides.
- When the newest scan is more than about 15 minutes old, show a "Radar data is delayed" notice.

**Outcome.** The time is bold and the age is smaller and gray, because the two at full size don't fit beside six buttons. "12:08 AM · 58 min ago" now just fits. Longer time formats and large text cut the age short, not the time. A 15-second timer in the flyout keeps the age current.

"Delayed" compares the newest scan with the time it was *fetched*, not with the present (`ScanAge.IsDelayed`). Otherwise, waking the PC or coming back from a long stay in Settings would blame NOAA for scans the app just hadn't asked for yet. A failed alert or warning check takes the notice's place, because the toolbar already shows the radar's age.

- [x] The age stays correct while the flyout is left open.
- [x] The notice shows for old data and clears on recovery.
- [x] The age text is tested.

### POL-3: Keyboard shortcuts

The app itself handles only Escape. Add Space to play or pause, and comma and period to step back and forward.

- The map control has its own keyboard handling, so leave the arrow keys alone.
- **Escape doesn't hide the flyout while the map has focus**, which it does right after opening. It works from a toolbar button. The same happens in commit `1fd153f`, so it predates FEAT-1. The map control probably handles the key first, so new shortcuts may hit the same problem. Fix Escape here too.
- Ignore the shortcuts while the settings or alerts page is open, or typing in its controls will trigger them.
- Make sure Space still presses a focused button.

- [ ] The shortcuts, including Escape, work right after opening, with no click first.
- [ ] Tooltips mention them, and so does the README.

### POL-4: README catch-up

- [ ] Add "Copy as image" to the feature list. It shipped in 1.1.0 but isn't mentioned.
- [ ] Retake `docs/screenshot.png`, which is from before that button existed. Wait until any toolbar changes from other items are in.

### POL-5: Small cleanups

- [x] `OnNetworkStatusChanged` (`Views/RadarFlyoutWindow.xaml.cs:480`) refreshes the radar even when the settings page covers it. Skip it then; going back to the map already refreshes old data.
- [x] `Properties/PublishProfiles/win-x86.pubxml` is left over. The app ships only x64 and ARM64.

---

## Service reference

Checked on 2026-12-24 with neutral test locations. None of these need a key.

| Purpose | Address | Result |
|---|---|---|
| Radar scan times | `opengeo.ncep.noaa.gov/geoserver/conus/conus_bref_qcd/ows` (`GetCapabilities`) | 8 KB, 60 scans covering 2 hours |
| Radar tile | Same address, `GetMap` | 48 KB for the one tile tested |
| Precipitation type | `.../geoserver/conus/conus_pcpn_typ/ows` | Same format, 60 scans |
| Warning areas | `.../geoserver/wwa/warnings/ows` | Same format, five warning types |
| Value at one point | Either radar layer, `GetFeatureInfo` with `info_format=application/json` | About 250 bytes: a color, or fully transparent for nothing. Past scan times work on the radar layer |
| Alerts at a point | `api.weather.gov/alerts/active?point=` | 227 bytes when none are active |
| All US alerts | `api.weather.gov/alerts/active` | 4 MB. Don't use this in the app |
| Forecast lookup | `api.weather.gov/points/{lat},{lon}` | 4 KB |
| Hourly forecast | The `forecastHourly` address from the lookup | About 160 KB, 156 hours |

## Session log

| Date | What happened |
|---|---|
| 2026-12-24 | Reviewed the code, tested the services and wrote this file. No items started. The app wasn't run, so effects described above come from the code and from service responses. |
| 2026-12-24 | Did TEST-1, FIX-1, FIX-2, FIX-3 and POL-5. Checked in the running app with simulated new scans every 15 seconds: one new frame per refresh, no blink at 30 fps, and scrubbing and panning kept. Not checked in the app: the network-change half of POL-5, and a Windows theme change. For later items: `dotnet test TrayRadar.Tests` runs the tests, and new pure classes need a link in its `.csproj`. To check the UI while another copy is running, build a copy of the source with a different `Identity/@Name` and different mutex and event names in `App.xaml.cs`. |
| 2026-12-24 | Did FEAT-1. Checked in the running app with live alerts in Maine, in both themes, and in the trimmed Release package. Also checked with simulated failures and a local tile server: outlines swap with no gap, known warnings and alerts stay up during an outage, and nothing is requested after hiding. Not checked: a real loss of network, and Narrator reading the banner aloud. For later items: `ForegroundPoller` runs any "only while visible" request with backoff (FEAT-3). `WmsTiles` reads times and builds addresses for any NOAA layer (FEAT-2, FEAT-4). `NoaaHttp` is the shared HTTP client. FEAT-3 will also get errors for places outside the US. POL-3 now includes an Escape bug. A plain `dotnet publish` folder crashes at startup because `Assets` is missing. To check a Release build, unpack the `.msix` instead. |
| 2026-12-24 | Did FEAT-2 and POL-1, on top of the uncommitted FEAT-1. Checked in the running app: both views in light and dark, the key over every basemap, switching while paused and while playing, 20 quick switches, the choice kept after a restart, nothing running after hiding, and a simulated outage. The trimmed Release build ran too, but was built just before the last two small fixes (retry timer, key margin). Not checked: high contrast, large text sizes, Narrator reading aloud, and colors above 64 dBZ. For later items: POL-2 has room for the age now that the toolbar shows only the time. FEAT-4 can add a region to `RadarService.Layer` and `Endpoint`. To test without the flyout closing, turn off `HideIfFocusLeftWindow` in the test copy. |
| 2026-12-25 | Fixed the freeze and the held frame when switching between the radar and rain or snow views (see the follow-up under FEAT-2). Checked in a test copy, old code against new. A press froze the app for 1.6 to 1.8 seconds before and about 0.4 after, and the old view stayed up for about 0.25 seconds instead of up to 1.8. Also checked with random switching, hiding, zooming and outages, with button presses arriving during a switch, against NOAA's real tiles, and in the trimmed Release package. The two views were never on screen together, before or after the fix. The first switch to a view still waits for its tiles to download. For later items: change map layers in one go through `RadarAnimator.ChangeLayers`, never in a loop. |
| 2026-12-25 | Did POL-2, on top of the uncommitted FEAT-1, FEAT-2 and POL-1. Checked in a test copy with recent scans hidden, to act as if NOAA had stopped publishing: the notice shows, gives way to an outage, stays through playing and switching views, and clears on recovery. Also checked: light and dark, wide time formats, the age moving on with no refresh, and no timer ticks while hidden or behind Settings. The trimmed Release package ran too. Not checked: high contrast, large text sizes, Narrator reading aloud, and waking from sleep. For later items: the toolbar text has no room left. Give each named element in XAML its own line, or the build fails with WMC0610. A second `winapp run` closes the running copy, so to open a test copy's flyout, start `shell:AppsFolder\<package family name>!App` instead. |
| 2026-12-25 | Did FEAT-3. Checked in a test copy: hours in local time, light and dark, turning it off, copying as image, no new download after the window closed and reopened, a simulated failure and recovery, and a change of ZIP code. The trimmed Release package ran too. Not checked: high contrast, large text sizes, Narrator reading aloud, the smallest flyout height, and a place outside the United States in the app. For later items: the flyout's root grid now has two rows, so anything that covers it must span both (`AddCoveringPage`). FEAT-4 should need no forecast changes, because the forecast takes any point the Weather Service covers. |
| 2026-12-25 | Did FEAT-4. Checked in a test copy: ZIP codes in Honolulu, Anchorage, San Juan, Guam, the Virgin Islands and Boston, switching between them without a restart, a simulated device move from Boston to Honolulu with a saved view, the out-of-coverage message, and rain or snow with the loop in Hawaii. The trimmed Release package ran too. Not checked: a real device outside the lower 48, warning outlines in the new regions (none seen), and dark theme. For later items: the test copy stays in device-location mode after picking it, so switch back to a ZIP before screenshots, or they show where the PC is. |
