# Two-tier offline caching and library slideshow settings

App **0.13.0/build43** and manager **0.13.0** refine the original0.12.0 feature. Upgrade the manager before approving the APK. APK approval and on-frame installation remain the owner's actions.

## What each cache does

The primary cache is the configured, stable random offline selection (500 photos by default), downloaded during initial synchronization subject to the primary byte budget and storage reserve. Online playback continues selecting from the full assigned server collection, independently of that count. Each online selection reuses matching primary bytes, then matching secondary bytes, before downloading.

The automatic secondary cache retains verified previews encountered during online playback outside the primary selection. It does not crawl every album, bias the online randomizer or offer an adjustable size setting. Copies and bounded photo metadata persist across restart. The metadata includes source/library, album, capture date, revision and available anonymous face geometry; request addresses, credentials and arbitrary upstream fields are excluded.

When disconnected or server requests fail, playback can select from **both primary and secondary caches**, deduplicated by photo ID, plus still-valid temporary playback files. Secondary images are decoded directly under the existing file leases, without a network request or copying them into the primary budget. The original primary selection remains unchanged. A photo never downloaded cannot be displayed offline.

Offline playback applies the saved/local slideshow settings: Shuffle or Chronological ordering, Today filtering in the frame's time zone, adaptive On This Day mixing, enabled-library choices, Daily/Weekly/Monthly library rotation, per-library order/fit/alignment, duration, transitions, captions, pause and scheduled sleep. Default source settings follow the main setting, including edits made offline. Empty active/date-filtered libraries wait rather than showing a disallowed source or date. Correct clock/time-zone settings remain necessary for date and schedule behavior. Settings made only on the manager cannot reach a disconnected frame until it reconnects.

Pre0.13.0 secondary copies without metadata remain reusable online. The bounded live metadata check upgrades them for offline selection without downloading the photo again. Until a successful check supplies their library/date information, those legacy copies cannot safely be included in the offline catalog.

## Storage, cleanup and galleries

Secondary growth uses spare space while keeping **1 GiB free**, plus a bounded **12–24 MiB working allowance**. Its preview and metadata bytes are accounted together in the blue storage segment. Primary byte/count limits stay separate. Unused primary budget is not reserved in full against secondary growth. Other applications/Android can consume space independently; the app's write guards do not control their writers.

At normal capacity, existing secondary copies remain reusable and uncached online selections continue streaming. There is no normal LRU/FIFO rotation. Emergency reclaim can protect the reserve/primary working space. Clear cache clears both tiers and their metadata while preserving login, settings and sharing; primary downloads restart when reachable, and secondary storage warms through later online playback.

The on-frame Cached Library and manager Cached photos pages are explicitly **primary offline selection** views. Secondary files and temporary playback/On This Day buffer files are not listed there. Their separate counts/bytes/full status remain on Storage. The gallery X requests another primary selection; it does not delete an Immich original or permanently hide a photo. Older apps may report their older, broader inventory until upgraded and reconnected.

Hidden photos are removed locally from the secondary catalog. While connected, up to48 distinct secondary IDs are revalidated per minute in rotating batches; unshared, unavailable or revised copies are removed. Date filters, calendar rotation and temporary library disabling do not revoke assigned cached files: they remain available for later permitted offline periods. Removal immediately invalidates a selection; an active decode lease may briefly defer deleting its file. Collection identity or cache-generation changes clear old copies. A disconnected frame cannot learn about a later server-side deletion until reconnecting.

## Compact library controls and one Save

The manager places the library checkbox/name and three compact dropdowns on one row at desktop widths. Smaller screens retain three dropdown columns beneath the name. **Save libraries** saves attachments and all slideshow overrides in one atomic request. Retained libraries keep their album/photo sharing; removed libraries lose their selections. Removal has a confirmation, and at least one library is required. A newly checked library can be configured before its first save. Invalid values cannot partially save attachments. Legacy array-only assignment requests remain compatible and preserve existing overrides.

The on-device Slideshow configuration → Libraries page also uses one compact row per library, with its switch and three dropdowns. Local edits apply immediately and queue through the existing shared-settings synchronization; at least one library must remain enabled.

| Setting | Choices |
|---|---|
| Photo Order | Default, Shuffle, Chronological |
| Image Alignment | Default, Top, Bottom |
| Photo Fit | Default, Fit, Fill |

Default follows the current main value. Explicit Chronological order can include older photos from that library while the main order is Today; a Default library still follows Today. When effective orders differ, eligible libraries interleave weighted by photo counts with independent cursors. Fit/alignment apply per displayed photo; face protection and temporary pinch/drag remain. Offline source re-enabling overrides the older saved disabled flag immediately. Album sharing saves preserve overrides; presentation edits do not resample the primary cache.

The durable outbox retains offline changes. The existing newer-server-wins policy applies to a concurrent edit of the whole override-map field. Independent frames keep independent settings.

## Validation

Local checks:66 admin tests and production build; all native policy/cache host suites;25 new offline two-tier metadata/restart/policy/lease/migration assertions; original-signer APK verification; .NET build with zero warnings/errors and existing15 library/16 secondary controller assertions. All37 isolated HTTP integration groups passed, including atomic combined saves, rejection without partial changes, metadata retention across inactive/date-filtered libraries, disabled online-media denial and removal after unsharing. The saved receipt matches the current DLL and test-script hashes. The independent manager deployed successfully with backups, healthy controller/Immich access, and frame settings/sharing/release choices, private environment and six existing Immich/network containers preserved. Deployed browser checks verified one Save libraries button, single-row desktop layout, new-library overrides before attachment save, Refresh/draft retention, primary-cache wording and draft discard without real frame changes. Public source/artifact preflight verifies known credentials, local documentation links and exact APK provenance. Physical-frame acceptance follows owner approval/install. Host image adapters are synthetic; no real JPEG or sudden-power-cut guarantee is implied.
