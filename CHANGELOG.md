# Changelog

## Manager 0.15.4 - 2026-12-25

- In Latest Only (Static), administrators can choose any album or Camera Uploads from an attached library. The picker explains which photos are eligible before saving. Leaving it on All enabled libraries keeps the usual assigned-only behavior.
- A collection with individual picks uses only those picks. Choosing a previously unassigned collection explicitly allows its latest photo and future arrivals for this mode alone. Sharing an overlapping whole album does not count as making individual picks. Removing the last pick from a saved partial selection does not grant the entire collection.
- The server checks the selected library, current membership and playback mode before serving photos. Existing shared-only filters keep their access on upgrade. No APK or change to Immich is required for frames already using Latest Only.

## Manager 0.15.3 - 2026-12-25

- Latest Only (Static) breaks exact ties in arrival batch, upload time and capture time by ascending original Immich photo ID. This matches the observed phone album order for tied photos and keeps the choice stable across API reorderings and frame-specific IDs. An Immich client with different sorting can still show a different first photo. No Android update is needed.

## Manager 0.15.2 - 2026-12-25

- Latest Only (Static) lists Camera Uploads separately for each attached library. Partial shares filter existing album and direct selections by camera membership. To include all future uploads, explicitly share the entire collection in Photos & albums. Disabled libraries and unshared photos stay excluded.
- All enabled libraries considers all shared photos, including whole Camera Uploads collections when assigned. Within a batch of new additions, equal Immich upload timestamps use the original capture instant, followed by the source list position and a stable ID. Other playback modes keep their existing date handling.

## Manager 0.15.1 - 2026-12-25

- Allow an administrator to send a pending APK to an individual test frame. Followers still receive only approved releases. Removing the test pin restores the normal update channel without downgrading the installed app.

## Android 0.15.0 (build 47) and manager 0.15.0 - 2026-12-25

- Latest Only (Static) holds one photo until a new addition appears. The manager can select one fully shared album or use all enabled libraries. Only the administrator can set the album.
- The manager tracks additions between polls, using Immich upload time for the first selection and ties. Capture dates do not determine the winner.
- The frame keeps the latest downloaded selection offline. An empty, unshared or disabled album waits for eligible photos. Existing slideshow orders retain their behavior.

## Android0.14.0/code44 / manager0.14.0 - 2026-12-11

- Remove per-library Photo Order from the manager and device Libraries page; retain Image Alignment and Photo Fit in two compact columns. Keep one atomic Save libraries action.
- Use the main Photo Order across the eligible mixed or calendar-selected library pool, online and offline. Retire weighted source lanes and old per-library order fields without changing the main order, sharing, primary cache selection or presentation overrides.
- Normalize legacy saved/client order fields, including older expected maps, cached manifests and offline outgoing settings. Preserve real presentation conflicts and the original APK signer.
- Local admin/native/controller policy tests and signed build pass. All37 integration groups, manager deployment/preservation and live browser checks pass. Physical acceptance follows owner installation; see SECONDARY_CACHE_AND_LIBRARIES.md. APK stays pending owner approval.

## Android0.13.0/code43 / manager0.13.0 - 2026-12-11

- Save library attachments and playback overrides together through one atomic Save libraries action. Keep checkboxes/names and three compact dropdowns in one desktop row; compact the device Libraries rows too.
- Clearly label device/manager Cached photos as the primary offline selection; exclude secondary and temporary playback/day-buffer files from those galleries.
- Persist bounded secondary photo metadata and allow offline playback from both cache tiers. Apply date/order/rotation/library preferences and per-library Fit/alignment offline; decode secondary files directly under leases.
- Revalidate assigned secondary photos independently of current date/active-library restrictions. Upgrade older metadata-free copies through bounded synchronization, remove revoked/hidden/revised files, and preserve existing reserve/clear behavior.
- All37 HTTP integration groups,66 admin tests, native policy/cache host suites and original-signer builds pass. Manager deployment/preservation and browser controls/layout checks pass. Physical-frame acceptance follows owner approval/install; see SECONDARY_CACHE_AND_LIBRARIES.md.

## Android 0.12.0/code42 / manager 0.12.0 - 2026-12-11

- Retain verified online previews in an automatic secondary cache. Reuse primary then secondary bytes before downloading, preserve the primary offline sample, keep a 1 GiB floor plus bounded working space, stop secondary growth at capacity and continue streaming uncached photos.
- Report secondary bytes/count/full state with an additional blue storage segment on the frame and manager. Clear cache clears both tiers. Revalidate secondary copies in bounded rotating batches; discard hidden, revoked, revised or corrupt copies.
- Add source-specific Photo Order, Image Alignment and Photo Fit overrides with Default inheritance. Expose them beside management library checkboxes and in the on-device Libraries submenu. Keep independent online source cursors when orders differ and preserve source chronology across unrelated Today date rollovers.
- Preserve existing sharing, cache selection, source toggles, launcher and APK approval. Local unit/host/build checks, all35 isolated HTTP integration groups and deployed browser override controls passed. The separate manager deployed with backups and preservation checks. Physical-frame acceptance follows owner approval/install. See SECONDARY_CACHE_AND_LIBRARIES.md.

## Android 0.11.1/code41 - 2026-12-11

- Treat temporary touch wake during scheduled sleep as an inactivity timeout. Each touch, including ongoing swipes and the first wake gesture release, restarts the configured re-sleep interval.
- Preserve the consumed first wake gesture, normal day/night schedule, configured duration and existing backlight safeguards. Background polling and playback do not renew the timer.
- Add12 virtual-clock assertions for renewed expiry, repeated activity, all configured durations and daytime/morning boundaries. Native policy tests and the signed APK build pass. Publish pending owner approval; manager0.11.1 and launcher0.5.0 code are unchanged.

## Manager 0.11.1 - 2026-12-10

- Add a Library dropdown in Photos & albums. Require a selection when multiple libraries are attached; automatically load the sole library.
- Keep album search global across all attached libraries, regardless of the dropdown. Clearing search restores the selected library scope. Preserve assignments and drafts while switching libraries; show Camera uploads only for the browsed library unless searching globally.
- Add four filtering regression tests and a synthetic browser fixture. All 63 admin tests and production build pass. Browser checks cover required selection, global search, preserved cross-library saves and automatic single-library loading. Android 0.11.0 and launcher 0.5.0 remain unchanged.

## Android 0.11.0/code40 / manager 0.11.0 - 2026-12-09

- Add simulated pre-sleep dimming, Off by default, with a 1–6 hour linear fade, immediate mid-window/startup catch-up, persistent manual hold or daily cancellation, and original-brightness restoration for wake. Report progress locally and to management.
- Add Top/Bottom initial Fill alignment and vertical dragging of cropped photos while retaining face protection, pinch zoom and horizontal navigation.
- Move local library switches into a Libraries submenu with a return button; keep the main slideshow page compact and require at least one enabled library locally and server-side.
- Synchronize the new settings through the manager without changing existing defaults, enrollment or sharing. Publish build40 pending owner approval. See DISPLAY_CONTROLS_GUIDE.md for behavior and validation.

## Android 0.10.1/code39 - 2026-12-07

- Fix the misleading Set up this frame placeholder when a registered frame starts during sleep and its first photo render is cancelled. Initialize the screen from the saved login and request the first photo immediately on wake.
- Restore the displayed-photo cursor and history when sleep cancels a pending render, instead of retaining a never-displayed selection.
- Remove the backlight firmware-build allowlist. Check the supported PWM driver, canonical control path, access and current state. Verify the actual release helper on Mom's frame while preserving its saved connection and cache.
- Manager 0.10.0 and launcher 0.5.0 remain unchanged. Publish the hotfix APK pending owner approval.

## Android 0.10.0/code38 / manager 0.10.0 - 2026-12-07

- Replace dimmed/full-screen-black scheduled sleep with verified hardware backlight-off sleep. Android remains awake; slideshow advancement, gestures and pending renders pause.
- Consume a sleeping-screen touch to wake temporarily. Return to sleep after one minute by default, with a shared Display & sound / manager dropdown for 1, 2, 5, 10, 15 or 30 minutes. Scheduled morning wake remains active.
- Add a fixed-command, hardware-pinned root helper with an eight-second renewable lease, pipe-close restoration and exclusive ownership. Leaving the app or losing its process restores backlight power. Unsupported controls leave the display on with a diagnostic.
- Preserve brightness, registration, sharing, VPN lockdown and existing sleep hours. Publish build38 pending owner approval; do not install or approve it automatically.

## Android 0.9.0/code37 / manager 0.9.0 - 2026-12-07

- Add Alternate Libraries (Off, Daily, Weekly, Monthly) under Slideshow configuration in the app and manager. Play one enabled, shared library per calendar period in the frame's time zone.
- Use midnight, Monday midnight and the first of the month as boundaries. Keep a stable round-robin cycle across restarts, include local library disabling, and report the active library and next change.
- Apply rotation to online selection, offline fallback, history and in-flight renders for every photo order, including Today. Retain the existing mixed offline sample; wait instead of using another library when the active one has no eligible saved photos.
- Preserve existing settings and sharing with Off as the default. Publish build37 pending owner approval; no device installation or automatic mode change.

## Android 0.8.0/code36 / manager 0.8.0 - 2026-12-07

- Add Today photo order to on-frame Slideshow configuration and manager settings. Cycle through today's assigned photos in capture-time order, discover new uploads, then loop from the beginning.
- Use the frame's timezone and full capture date, including year. Reset at local midnight, handle daylight-saving boundaries, and wait for photos on empty days instead of showing older dates.
- Include Camera uploads only when explicitly shared to the frame. Keep hidden/source/cache-skip restrictions and reuse cached copies. Offline Today uses saved current-day photos without reshuffling the main cache.
- Keep the displayed chronological cursor when invalidating a prefetched loop after new uploads. Recheck history and in-flight renders at midnight. Mark Today as requiring app 0.8.0 in the manager.

## Android 0.7.0/code35 / manager 0.7.0 - 2026-12-07

- Select online playback from every eligible assigned photo, independently of the offline cache target. Reuse matching cached bytes before downloading an image.
- Shuffle visits each assigned photo once per cycle; small persisted cursors survive app restarts. New assignment scopes start a fresh sequence. Chronological and weighted On This Day modes use the full online collection.
- Prefetch at most the current and next online files within the existing byte budget/free-space reserve. Keep the offline sample and use it when the controller or image cannot be reached; retry online automatically.
- Preserve Previous/Next history, revision checks, per-frame hidden images and local library disabling. Revalidate online files against assignment/removal changes on manifest polls. Report online versus saved playback and full-library count to management.

## Android0.6.1/code34 / manager0.6.1 — 2026-12-07

- Remove the world-map picker from the app and manager; retain location search and manual coordinates. Correct persistent update-notice help text.
- Report hardware-derived chipset and board in on-frame Device information and administrator frame details; older clients remain compatible. The pilot identifies Rockchip RK3326.
- Retry failed weather fetches after one minute, allow a bounded forced Check weather now, add a total ten-second fetch deadline and report useful provider error/retry details. Weather still hides on failure.

- Give the disabled automatic-check interval an explicit grey fill, muted text/border, disabled cursor and an explanatory note, updating immediately with its checkbox.

- Keep Check GitHub now independent of automatic scheduling and unsaved checkbox/interval edits. It uses the saved repository and fetches fresh metadata immediately; the automatic checkbox only enables/disables scheduled checking and its interval editor.

## Android0.6.0/code33 / manager0.6.0 — 2026-12-07

- Mirror stable public GitHub APK releases into the controller’s offline catalog with bounded HTTPS downloads, metadata/SHA-256 verification, immutable version protection, status and manual/scheduled checks. No GitHub credentials reach a frame.
- Require owner approval for imported/uploaded releases. Followers receive the newest approved build; explicit approved-version pins remain available. Protect the latest approved APK during retention, and preserve authenticated administrator downloads. Migrate private state to schema4.
- Add persistent top update notices with Update and Do Not Update, no timeout/automatic install. Re-prompt for newer versions and on each cold start/reboot when startup checking is on. A private0.5.1/code32 bootstrap enables this behavior before the test release.
- Move Check server certificate from About & controls to Connection in the0.6.0/code33 test APK.
- Document the release/approval workflow, public issue reporting and remaining display-sleep investigation.

## Manager 0.5.1 — 2026-12-07

- Include county and the first available postal code in location match labels, distinguishing similarly named places such as Parrish, Florida. Existing app0.5.0 displays these server-provided labels without another APK update. Existing selected locations are unchanged.

## Android 0.5.0 / manager 0.5.0 — 2026-12-07

- Correct same-side stacking to compare actual box width, narrower on top, then height for equal widths. The earlier area comparison could put a wider, shorter box above a narrower, taller box.
- Add explicit place/postal-code search and match selection on the frame and in the manager. Choosing a result fills coordinates and the editable location name together; show the saved name in the weather widget without the previous22-character cutoff.
- Proxy authenticated searches through the controller to the fixed Open-Meteo geocoder, with cache/rate/size/time bounds and no device/Immich credentials forwarded. Preserve manual map/coordinate entry and ignore cancelled or superseded results.
- Search errors/empty results leave the saved location unchanged. Search does not change timezone or enable weather automatically. Add GeoNames attribution and usage documentation.

## Android 0.4.1 / manager 0.4.1 — 2026-12-07

- Order same-side stacks by actual rendered box area, smaller above larger, recalculating after size/content/format changes. Equal-size ordering is stable.
- Update native and manager help to describe size-based stacking. Native presentation policy coverage now includes18 assertions.

## Android 0.4.0 / manager 0.4.0 — 2026-12-07

- Add independent Left/Right positions, defaulting to clock left and weather right, with same-side stacking.
- Move each side above its own photo caption/playback controls and return to the corner when those disappear. Limit touch interception to actual visible widget cards so the rest of the photo retains gestures.
- Fit Geographic and Date & time settings into fixed two-column layouts with position controls. Avoid repeated visibility/layout changes while weather remains available.
- Verified through an owner-approved session: live weather, both separate corners, both shared corners, and persistence/movement when playback controls appeared. The temporary weather location was cleared, the session stopped and clock remained enabled. Controller weather/setting policy checks passed23 cases; frontend checks/build passed.

## Android 0.3.1 / manager 0.3.1 — 2026-12-07

- Refine clock/weather into ambient widgets with primary time/temperature, smaller secondary details, content-sized faint grey backplates and text shadows. Extra weather details default Off.
- Normalize weather timestamps to UTC Z. An actual Android 8.1 runtime probe confirmed Instant.parse rejects the equivalent +00:00 form; the native clock/image behavior was otherwise unaffected. Add a wire-format regression check.
- Current clock remains independent of tap controls; weather retains the requested hide-on-failure behavior. During validation, test cleanup temporarily switched the overlays Off; that was not a playback timeout.

## Android 0.3.0 / manager 0.3.0 — 2026-12-07

- Rename Photo libraries to Slideshow configuration and move Photo playback there from Display & sound; retain the fixed sidebar and bounded library list.
- Add Geographic settings with an offline Natural Earth map, pin/zoom/pan, precise coordinates, optional place label, units, extra weather details and text sizing. Both new overlays default Off.
- Fetch current weather, condition, optional daily high/low, feels like, humidity and wind through the authenticated controller using the open-source Open-Meteo forecast API. Bound upstream cache/concurrency/rate/retries; never forward frame/Immich credentials.
- Hide weather after unavailable data, failed refresh or network loss and show the error in Geographic settings; report separate weather-error telemetry to management. Old weather is not used as a failure fallback.
- Add Show Date & Time on Screen with seven formats and independent text sizing. Use the existing frame timezone; photo capture-date captions remain separate.
- Place clock and weather in bottom-right dark bubbles, left/right aligned respectively, moving above tap controls while those controls are visible. Sleep/settings covers retain priority.
- Expose all new settings in the administrator UI with the existing safe draft and bidirectional synchronization behavior. Preserve non-preset sizes configured remotely when the native settings page opens.
- Fix boolean type comparison in shared-setting synchronization (true/false are the same field type). Document app-window-only remote capture and its separate-window limitation in the web UI.
- Verification:18 weather/cache/failure/recovery checks,14 new native presentation checks,59 web tests,25 isolated HTTP groups and a live controller weather fetch using public test-city coordinates. Physical final checks are recorded separately as they complete.
