# Administrator workflows

## Access and enrollment

Use the trusted-LAN site and administrator access key. It stays in browser memory, so refresh
or sign-out requires re-entry. Change access key requires the current key plus a new32Ã¢â‚¬â€œ512
printable ASCII character key without spaces. Save the new key privately first. The server
persists its hash/generation atomically; future old-key requests fail and restart does not revive
the environment bootstrap. An already-authorized in-flight request may finish.

Create a named frame record first. Connect a frame issues a one-use12-character setup code
valid15minutes; enter it on the physical app. Enrollment saves a distinct frame token. Rotating
that token requires re-enrollment. The edge header is additional authentication, not identity.

## Sources and assignments

Photo libraries are restricted API identities for users on the existing Immich server. Add each
with album.read, asset.read and asset.view; optional face.read supplies anonymous crop geometry.
Keys stay server-side. Edit account can validate/replace every source key, including the default.
Failure keeps the old key; a saved default key overrides the environment bootstrap across restart.
There is no requirement for a new Immich account per frame. Up to100 sources and100 frames exist.

Attach multiple libraries to one frame. Albums appear with their source label. Retained sources
keep assignments; removing a source removes only that sourceÃ¢â‚¬â„¢s choices. The app can locally turn
an attached source off. Selection/media/cache/hidden state is qualified by source, including colliding IDs.

Choose whole albums or individual photos. A checked album includes all current/future members;
its individual checkboxes are inherited. Camera uploads is separately selectable and never shared
automatically; browse it to choose individual managed photos or select the whole collection.
This installation queries /data/library/ and /data/upload/ paths through ImmichÃ¢â‚¬â„¢s read-only API.
It does not read Windows drives. Other installations must adapt these prefixes to their mounts.
Only IMAGE assets are used. Enumeration is bounded to100,000 managed photos and25,000 per album.
Unsupported pagination fails explicitly. Draft choices survive internal navigation, not browser refresh.

Assignment budgets default to200 whole albums and1,000 direct photos across attached accounts.
Releases lets an administrator adjust them up to5,000/20,000. They bound request/enumeration work
independently of the device cache target (default500, range1Ã¢â‚¬â€œ1,000). Raise cautiously.

## Settings and status

The settings form controls interval, order, On This Day weight/prefetch, Fit/Fill, album/date,
brightness, volume, sleep, timezone and cache count/bytes. Device brightness, volume, interval,
Fit/Fill, sleep and byte-budget edits now sync back, including while Settings pauses photo work.
Offline edits queue durably. A newer same-field manager edit wins a reconnect conflict; unrelated
fields can both apply. The open browser form refreshes untouched values and preserves unsaved
edits. Save sends only edited fields. Local security/USB/Wi-Fi controls are not remote settings.

Status includes last heartbeat, uptime, software, current photo, sleep, errors and data-filesystem
storage plus model/manufacturer, Android/API, firmware, architecture, display/density and physical RAM.
Online means seen within90seconds (heartbeat about30seconds), not proof of panel operation.
Cached photos shows last reported inventory (main plus day-buffer files), scoped to the current
collection. Previews come from Immich. X queues replacement for the next successful device sync;
it neither deletes an original nor permanently hides it. Hidden Images remains app-only.

The main random cache is stable across normal polls/order/date/display changes. Changed assignments
resample the union and reuse overlapping files. On This Day supplements it with a bounded matching
buffer and adaptive mix; see the multiple-library guide. Deletions/unshares reconcile when reachable,
subject to25-second metadata caching. Offline devices cannot receive immediate erasure.

## Remote support

Start a session on the frameÃ¢â‚¬â„¢s Remote support tab, then ask the owner to approve on the physical
device. Capture a screenshot and click it to send a bounded tap. The previous screenshot remains
until a replacement loads; stale/pending captures cannot be tapped. Controls remain visible during
approved support. This controls Family Frame only, excluding connection/permission/support settings.
There is no shell API or Android desktop stream. The owner may enable unattended approval locally;
the server cannot do so. Visible Stop, three-minute expiry, four concurrent sessions,2MiB screenshots
and20-second screenshot freshness bound the RAM-only support state.

## Releases

See [GitHub source, approval, pins and offline copies](github-releases.md). Imported/uploaded APKs need owner approval. Followers receive the newest approved build; a specific approved version can be pinned. Latest approved and assigned copies survive retention. Administrator downloads remain available. See weather-and-clock.md for shared overlay settings.



## Chipset and board

Frame details include the chipset and board reported by Android 0.6.1 or later. Older clients show Not reported until upgraded. The pilot is Rockchip RK3326, RK30 / rk3326 S101 LCD101.

## Today chronological playback

Under Slideshow configuration, Photo order includes Today for frames running app0.8.0/build36 or later. Upgrade the app first; the option is disabled when a known older build is installed. Share Camera uploads, albums or direct photos as usual. Nothing is automatically shared. Today uses full capture date in the frame zone and preserves the main cache. See [Today setup and boundaries](today-playback.md).

## Alternate Libraries

Under Slideshow configuration, choose Off, Daily, Weekly or Monthly after installing app0.9.0/build37. The manager shows the active library and next boundary, and disables the interval choices for known older apps. Sharing remains separately configured; empty active libraries do not fall back to a different account. See [rotation and cache details](alternate-libraries.md).

## Touch-wake duration

Comfort & quiet includes Touch-wake duration: 1 minute (default), 2, 5, 10, 15 or 30 minutes. It synchronizes with Display & sound in app0.10.0 or later. Existing sleep hours remain in effect. The app pauses playback and turns off the supported backlight during sleep. See [hardware behavior and restoration](backlight-sleep.md).

## Display controls0.11.0

Configure simulated dimming (Off by default), 1–6 hour window, manual return On/Off and 1–60 minute delay. Device-reported simulation progress is shown separately from normal brightness. Image alignment supports Bottom (default) and Top. At least one attached library remains enabled. Requires app0.11.0. See [settings and restoration behavior](display-controls.md).

## Library browsing0.11.1

Photos & albums requires an explicit library choice when multiple libraries are attached, and auto-loads a sole library. Search spans all attached libraries even when a different one is selected. Clearing search restores the selected library scope. Switching preserves all sharing choices. See [the browsing guide](library-browser.md).





## Unified libraries and two-tier offline playback0.13.0

Each desktop library row contains its checkbox/name and three compact dropdowns. Save libraries atomically applies attachments and overrides; new libraries can be configured before saving. Removing a library confirms clearing only its choices, and at least one library is required. Cached photos shows only the primary offline selection; secondary and temporary playback/day-buffer files are excluded. Both tiers can play offline with saved/local settings. Counts/bytes/full status remain on Storage. Use manager/app0.13.0. See [ordering, migration and safeguards](secondary-cache-and-libraries.md).
