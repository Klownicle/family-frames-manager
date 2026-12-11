# Two-tier offline caching and library slideshow settings

App **0.14.0/build44** and manager **0.14.0** keep presentation overrides and retire per-library Photo Order. Upgrade the manager before approving the APK. APK approval and on-frame installation remain the owner's actions.

## What each cache does

The primary cache is the configured, stable random offline selection (500 photos by default), downloaded during initial synchronization subject to the primary byte budget and storage reserve. Online playback continues selecting from the full assigned server collection, independently of that count. Each online selection reuses matching primary bytes, then matching secondary bytes, before downloading.

The automatic secondary cache retains verified previews encountered during online playback outside the primary selection. It does not crawl every album, bias the online randomizer or offer an adjustable size setting. Copies and bounded photo metadata persist across restart. The metadata includes source/library, album, capture date, revision and available anonymous face geometry; request addresses, credentials and arbitrary upstream fields are excluded.

When disconnected or server requests fail, playback can select from **both primary and secondary caches**, deduplicated by photo ID, plus still-valid temporary playback files. Secondary images are decoded directly under the existing file leases, without a network request or copying them into the primary budget. The original primary selection remains unchanged. A photo never downloaded cannot be displayed offline.

Offline playback applies the saved/local slideshow settings: Shuffle or Chronological ordering, Today filtering in the frame's time zone, adaptive On This Day mixing, enabled-library choices, Daily/Weekly/Monthly library rotation, per-library fit/alignment, duration, transitions, captions, pause and scheduled sleep. Default source settings follow the main setting, including edits made offline. Empty active/date-filtered libraries wait rather than showing a disallowed source or date. Correct clock/time-zone settings remain necessary for date and schedule behavior. Settings made only on the manager cannot reach a disconnected frame until it reconnects.

Pre0.13.0 secondary copies without metadata remain reusable online. The bounded live metadata check upgrades them for offline selection without downloading the photo again. Until a successful check supplies their library/date information, those legacy copies cannot safely be included in the offline catalog.

## Storage, cleanup and galleries

Secondary growth uses spare space while keeping **1 GiB free**, plus a bounded **12–24 MiB working allowance**. Its preview and metadata bytes are accounted together in the blue storage segment. Primary byte/count limits stay separate. Unused primary budget is not reserved in full against secondary growth. Other applications/Android can consume space independently; the app's write guards do not control their writers.

At normal capacity, existing secondary copies remain reusable and uncached online selections continue streaming. There is no normal LRU/FIFO rotation. Emergency reclaim can protect the reserve/primary working space. Clear cache clears both tiers and their metadata while preserving login, settings and sharing; primary downloads restart when reachable, and secondary storage warms through later online playback.

The on-frame Cached Library and manager Cached photos pages are explicitly **primary offline selection** views. Secondary files and temporary playback/On This Day buffer files are not listed there. Their separate counts/bytes/full status remain on Storage. The gallery X requests another primary selection; it does not delete an Immich original or permanently hide a photo. Older apps may report their older, broader inventory until upgraded and reconnected.

Hidden photos are removed locally from the secondary catalog. While connected, up to48 distinct secondary IDs are revalidated per minute in rotating batches; unshared, unavailable or revised copies are removed. Date filters, calendar rotation and temporary library disabling do not revoke assigned cached files: they remain available for later permitted offline periods. Removal immediately invalidates a selection; an active decode lease may briefly defer deleting its file. Collection identity or cache-generation changes clear old copies. A disconnected frame cannot learn about a later server-side deletion until reconnecting.

## Compact library controls and one Save

The manager places the library checkbox/name and two compact dropdowns on one row at desktop widths. Smaller screens retain two dropdown columns beneath the name. **Save libraries** saves attachments and all slideshow overrides in one atomic request. Retained libraries keep their album/photo sharing; removed libraries lose their selections. Removal has a confirmation, and at least one library is required. A newly checked library can be configured before its first save. Invalid values cannot partially save attachments. Legacy array-only assignment requests remain compatible and preserve existing overrides.

The on-device Slideshow configuration → Libraries page also uses one compact row per library, with its switch and two dropdowns. Local edits apply immediately and queue through the existing shared-settings synchronization; at least one library must remain enabled.

| Setting | Choices |
|---|---|
| Image Alignment | Default, Top, Bottom |
| Photo Fit | Default, Fit, Fill |

Default follows the current main value. Alignment and Fit apply to each displayed photo according to its source library, including during mixed Shuffle playback. Face protection and temporary pinch/drag remain. Offline source re-enabling overrides the older saved disabled flag immediately. Album sharing saves preserve presentation overrides; presentation edits do not resample the primary cache.

**Photo Order is a main slideshow setting only.** Shuffle draws across all eligible attached/enabled libraries. Chronological sorts the combined eligible photos by capture time; it does not finish one library before starting the next. Alternate Libraries restricts that pool to the calendar-selected library, without supplying a different order. Today and On This Day follow their existing date/mix behavior. This release does not add independent per-library chronological positions or new resume behavior.

Legacy saved/client `libraryOverrides.*.order` fields are consumed and discarded by the manager, omitted from responses and future state saves, and ignored by the updated app even with an older cached manifest or offline pending edit. Existing Alignment/Fit, the main order and sharing remain. Older clients can still synchronize presentation edits using legacy expected fields. Update both manager and app for consistent behavior; an older app may still apply old locally saved order overrides while disconnected.

The durable outbox retains offline changes. The existing newer-server-wins policy applies to a concurrent edit of the whole override-map field. Independent frames keep independent settings.

## Validation

Local checks passed:66 admin tests and production build; all native policy/cache host suites including14 presentation/global-order/legacy/restart and25 two-tier offline assertions;16 controller presentation/compatibility/persistence and16 secondary-cache assertions. The signed0.14.0/build44 APK verifies with the original signer. Host image adapters are synthetic. All37 isolated HTTP integration groups passed with matching DLL/test provenance. The independent manager deployed with a healthy controller and Immich API, backups, obsolete order fields retired and all remaining settings/sharing/release choices preserved. Private environment and six existing Immich/network containers were unchanged. Live browser inspection confirmed two side-by-side presentation controls per library, no source Photo Order control, the retained main Photo Order, one Save libraries action, and Refresh preservation of an unsaved edit. The test draft was discarded by navigation and the original values/disabled Save state were confirmed without a live save. APK approval/install and physical acceptance remain the owner's actions.
