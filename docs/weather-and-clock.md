# Slideshow configuration, geography and on-screen clock

Android 0.6.1 / manager 0.6.1 provide the following optional presentation settings. The launcher is unchanged.

## Settings organization

**Photo libraries** is now **Slideshow configuration**. It contains photo duration, sizing,
order, On This Day settings, fades and countdown, followed by attached library switches.
Display & sound retains brightness and volume. The side navigation remains fixed; only
the attached-library list scrolls within its allotted area.

## Geographic and weather

Choose Geographic → Search location. Type a city, town or postal code and tap Search.
Select a matching place to save its latitude, longitude and name together; the name appears
in the weather widget and remains editable through Enter coordinates. In the manager, search
and select a match, then Save settings. Search alone never changes the saved place.

Alternatively, choose Enter coordinates and enter latitude/longitude manually.
Add an optional location label and Save location.
Then enable Show weather on screen. No location is inferred automatically, and the new
overlay is initially off. GPS and photograph EXIF coordinates are not read.

Weather shows current temperature, a locally drawn weather icon/description and daily
forecast high/low where available. Feels like, humidity and wind are optional and initially off. Fahrenheit
uses mph; Celsius uses km/h. Weather text size is 14–40, configurable from frame and manager.

The frame calls only its authenticated controller weather endpoint. The controller calls
Open-Meteo's fixed HTTPS forecast endpoint using the saved coordinates, without any Immich key,
frame token or proxy header. Coordinates are rounded to four decimal places for the shared
cache. Daily high/low use the location's local day, independently of the frame clock timezone.
See ../THIRD_PARTY_NOTICES.md for data attribution and historical map-source provenance.

Successful forecasts are shared/cached for 15 minutes. Failed refreshes retry after one
minute; the frame checks its controller roughly once a minute and on reconnect. Upstream
requests are bounded to three concurrent requests, 100 per minute and 9,000 per rolling day
per controller process. The cache has at most128 locations. The free provider is for personal,
non-commercial use; check provider terms before commercial distribution or a larger deployment.

**Failure behavior:** no weather is shown after a failed refresh, unavailable response,
location mismatch or detected network loss. Old weather is not substituted. Geographic
settings shows the error and offers Check weather now (a forced refresh, limited to one per10seconds per location); the manager receives a separate
weather-error status at heartbeat. Weather polling does not block cached photo playback.
An upstream outage can be discovered only at the next refresh; weather is not a live stream.

## Date & time overlay

Date & time → Show Date & Time on Screen enables the current clock, independently of the
photo's capture-date caption. Formats: full date +12/24-hour time, short date +12/24-hour time,
time-only12/24-hour, and date-only. It uses the existing configured frame timezone. Text size
is14–48. Public clock synchronization, manual time and timezone controls remain available.

## Placement and synchronization

Clock and weather each have Left/Right position choices on the frame and in the manager.
Defaults are clock left and weather right. Widgets sharing a side stack with the smaller
rendered box above the larger **by width**; equal widths use height, then clock first.
The ordering updates after text, size, format or weather-detail changes.
Both use faint translucent grey backplates and text shadows.
Time/temperature are primary; date/condition/details use smaller text.
Cards wrap their contents rather than painting a fixed large box.
Clock text is left-aligned; weather is right-aligned within its card. When tap controls appear,
right-side widgets move up96px; left-side widgets move above the photo caption with a16px gap.
They return when those controls/captions hide. The album/date caption remains bottom-left. The sleep
cover hides the overlays, and they are not displayed over settings or enrollment screens.

All new settings can also be changed in the manager's frame settings. They use the existing
field-scoped durable synchronization; disconnected edits retry, and newer conflicting server
edits win. Settings changes do not rotate the photo-cache selection. Browser drafts remain
protected from background polling, and Save sends only edited fields.

## Remote support boundary

Support captures Family Frame's app window. Separate Android system/permission windows and
some popup windows do not appear or accept taps there. The manager now states this limitation.
Weather and clock have direct administrator controls; no new system-wide capture, accessibility
service, unattended approval or shell capability was enabled for these changes.

## Location search

Authenticated frame and administrator endpoints proxy explicit searches to Open-Meteo's
fixed HTTPS geocoding service. The entered query is shared with that provider; no Immich key,
frame credential or proxy header is forwarded. Results include a place/county/region/country label with a postal code when available,
latitude and longitude; selecting one does not change the frame timezone. Search requires
network/controller access; manual coordinate entry remains available offline. Empty
results and errors are shown without changing the saved place. Searches are limited to eight
results, a64-entry15-minute cache,20 upstream requests/minute and1,000/day per process.
Responses are limited to64KiB with a7-second upstream deadline. Edited/cancelled searches
ignore stale results. Typing alone sends no request. Location data: GeoNames via Open-Meteo.

## Location entry in 0.6.1

The world-map picker has been removed from both interfaces. Existing saved names and coordinates are preserved; no reconfiguration is required.
