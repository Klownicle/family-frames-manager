# Online-first playback (Android 0.7.0 / manager 0.7.0)

The slideshow selects from the full union of eligible photos assigned to this frame across
its enabled source libraries. The default 500-photo offline target does not limit that pool.
A selected photo uses its existing cached copy when its collection and media revision match;
otherwise it downloads before display. Individual asset records remain distinct: identical
looking photographs imported more than once are not perceptually deduplicated.

## Selection and reconnection

- Shuffle uses a seeded deck without replacement over the full assigned pool. Its small
  cursor is saved atomically after selection and resumes after app restart. Each new cycle
  uses a fresh seed and avoids repeating the previous image immediately when possible.
- Assignment/source/order changes start a new scope. Adding/removing eligible upstream
  assets changes the current pool as metadata is refreshed; a changing pool is not a fixed
  historical playlist. Previous/Next history and manual navigation can deliberately repeat.
- Chronological uses the full online collection ordered by capture date and asset ID.
- On This Day keeps its existing adaptive day/other weighting, now across the full online
  pool. Each lane has its own shuffled cursor. Day emphasis can intentionally revisit a
  small matching set before the much larger other-date set has completed.
- On network/controller/image failure the frame continues from valid saved offline photos.
  It retries online after a short backoff; Wi-Fi being connected alone is not proof that
  the controller is reachable. A slow request leaves the current image visible while waiting.
- Ordinary background prefetch pauses in Settings, during sleep and while paused. Explicit
  Next/Previous still work while paused. Sync/settings/heartbeat retain their existing rules.

## Storage and privacy

The main offline cache remains a stable random sample of up to 500 photos by default.
Normal online advancement does not reshuffle or empty it. The existing configurable photo
count, byte budget, staged/verified promotion and 1 GiB free-space safeguard remain active.
A separate online working window retains at most the current and next photo outside that
sample; all files share the same byte allowance. Under storage pressure this small window
may replace lower-priority offline files, so the main count is a target rather than a promise.
Temporary files are pruned as playback advances or the app restarts. On This Day's existing
optional supplemental offline buffer still shares the budget and cannot evict main photos.

Hidden images, disabled source libraries and cache-skip preferences are excluded. Manifest
polls revalidate the two online files for assignment/visibility/revision changes. Offline
frames learn revocations only after successful reconnection and metadata refresh, not instantly.
Server media access still requires the saved device credential, configured proxy header and
current collection/scope; it never accepts an arbitrary source URL or exposes Immich API keys.

The manager reports the playback mode and full assigned-photo count alongside storage.
Saved-photo count continues to describe the main offline library; inventory may additionally
include the small online window and optional date buffer. This is not unbounded caching.

## Compatibility and rollout

Deploy the manager first. Older apps continue using protocol 2 and their existing cached
playback. Android 0.7.0 requests protocol 3; against an older manager it falls back to its
previous behavior. Approve the new GitHub-mirrored release on the manager, then accept the
normal user-approved Android update. Firmware, launcher and firewall do not need updates.

## Validation

Host tests cover a complete 1001-photo deck with an offline target of five, cycle boundaries,
cursor removal/restart, chronological/date lanes, cached-byte reuse without another download,
selection outside the offline sample, bounded inventory, failed downloads, scope changes during
transfer, hidden/disabled sources and retained-file reconciliation races. Isolated HTTP tests
exercise device/header authorization and an outside-cache media download. These are not a
physical-frame network-outage or endurance test; device acceptance follows installation.
