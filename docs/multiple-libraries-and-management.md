# Multiple libraries and device management

Current pilot: manager 0.2.2, Android 0.2.3/code26, launcher 0.5.0/code5.
The existing Immich application, database and Compose project are unchanged. The
controller reads photos through each account's API credentials.

## Attach accounts and share photos

1. Add each account under Photo libraries using its own restricted API key. Use
   `album.read`, `asset.read`, `asset.view`; `face.read` is optional for face-aware Fill.
2. Create a named frame, then use Connect a frame to generate a one-use setup code.
   A physical frame connects to that record; its enrollment is separate from library choices.
3. In the frame's library settings, attach one or more accounts. Retained accounts keep
   their photo choices; detaching an account removes only its choices.
4. On Photos, albums from attached accounts appear together with the library name.
   Share whole albums or individual photos. Identical Immich IDs from different accounts
   remain isolated by source, including media authorization and face hints.
5. On the physical frame, Settings â†’ Photo libraries turns an attached account on/off.
   Offline changes apply locally and are sent to the manager after reconnecting.

The second real source account must exist and have its own key before it can be attached.
Edit account â†’ Replace existing API key works for all accounts, including the default.
The replacement is validated before committing; failure keeps the current connection.
An explicitly saved default-account key takes precedence over the environment bootstrap
key and remains active after restart. Keep private state backups with the deployment.
No account is inferred from an email address or filesystem UUID. A credential change
invalidates that source's old media scope. Adding/removing an attached account changes
the combined collection and can rebuild the frame's cache; an ordinary settings edit does not.

## Camera uploads (the Pending location)

Each source has a selectable Camera uploads entry. On this installation it queries
managed photos under Immich's `/data/library/` and `/data/upload/` paths using that
account's read-only API. These correspond to the host's Photo&VideoPending storage,
not a normal Immich album and not the mobile app's upload queue. The controller never
opens the Windows drive or changes Immich files. Other installations must adapt the
fixed path prefixes to their actual Immich mounts.

Camera uploads is never shared automatically. Check its box to share the complete
collection and future uploads, or click its name to browse and choose individual
photos while leaving the box unchecked. Browsing alone changes no assignments.
When the whole collection is selected, its photos are inherited, as with a whole album.

Only IMAGE assets are selected; videos, hidden/locked, offline and deleted assets are
excluded. Structured cursor pagination targets Immich 3.3.6. Enumeration is bounded
to 100,000 managed photos and 25,000 photos per album; incompatible pagination fails
with an error instead of silently accepting partial results.

## Stable cache and On This Day mix

The main cache is a stable random sample of up to the configured count (default500).
Normal polls, date changes and switching playback order keep the same main selection.
Changing actual photo/album assignments chooses a new random sample. Downloads reuse
unchanged selected files; it does not blindly erase all files before every sync.

Photos On This Day (Mixed) draws from that cache plus a separate, bounded set of
downloaded matching dates from the assigned server photos. It matches month/day in
the frame's selected time zone, across years. It never scans unassigned collections.

- Target share defaults to50%, configurable0â€“100% on the frame and manager.
- Effective emphasis is the smaller of that target and10% per matching photo ready.
  Thus one matching photo gets roughly10%, two20%, and five or more up to50% by default.
- Other cached photos provide variety. Immediate repeats are avoided if another photo
  is available. These percentages are random targets, not an exact play quota.
- No matching photos ready means ordinary random playback. If every ready photo matches,
  it uses those photos because no other pool is available.
- Online prefetch defaults to24, configurable0â€“100. It is a working set of extra downloads,
  not a maximum number of server matches. Server matches rotate in five-minute windows.
  Zero uses cached matches only. Setting emphasis0 also stops supplemental prefetch.
- Supplemental files share the byte budget and1GiB free-space floor. They have lower
  eviction priority and cannot evict main cached files. With no spare room, they wait.
- Leaving the mode removes supplemental files while preserving main selected files.

Individual shares now look up accessible album membership for their caption. If several
albums contain a photo, the first name alphabetically is used. If none is accessible,
the caption is Camera. Optional membership lookup failure never prevents photo delivery.

## Cache reconciliation and remote inventory

A successful manifest removes assets no longer assigned or available, including removed
albums. Account metadata is cached for25seconds; devices normally poll every10seconds,
so this is eventual reconciliation rather than an Immich webhook. Upstream outages keep
the last usable cache; an offline frame cannot learn a deletion until it reconnects.
Opening Settings intentionally pauses automatic photo sync until returning to photos.

The Cached tab on a manager frame page shows the inventory last reported by the device,
with paged previews and X replacement requests. Previews come from Immich rather than
reading the physical frame file. X affects only that frame's cache selection and queues
a replacement at its next successful sync; it does not delete an Immich original.
The skip list keeps the latest1,000 exclusions. Hidden Images is a separate persistent
owner preference and remains on the physical app.

Heartbeat inventory includes main and supplemental cached files (up to1,100 IDs), with
collection scope. Old inventory is labeled unavailable after a collection change. Online
status and inventory are last-contact information; they do not imply continuous connectivity.

## Remote support

The manager's Remote support tab requests a session. By default the owner must tap
Allow session on the physical frame. The administrator can capture a screenshot and
click it to send a tap. Only Family Frame can be controlled; connection setup, Android
permission screens and the remote-support settings page are excluded.

The physical-only Allow Unattended Remote Session setting changes that approval policy.
There is no server setting/API to enable it. A visible Stop control remains on the frame.
Sessions expire after three minutes; screenshots and queued commands are RAM-only and
discarded on stop, expiry, credential revocation or controller restart. At most four sessions
and2MiB per screenshot are retained. Taps require a recent screenshot (20seconds), bounded
coordinates and a matching session. There is no remote shell or arbitrary command API.
This is screenshot-and-tap support, not a video stream or full Android desktop.

## Clock, connection and maintenance

Connection Setup saves an address independently of enrollment. Leave Setup Code blank
to keep the saved login, headers and cache. HTTP requires Allow Insecure HTTP Connections.
Changing the address does not clear the header or require an online validation request.

Startup time sync restores the last successful saved time as a lower bound if the clock
has fallen behind, then fetches current public time. Literal Cloudflare NTP addresses avoid
a DNS/certificate dependency; NIST and normal TLS time.gov are fallbacks. Failed startup
sync retries every30seconds and on reconnect. TLS certificate/hostname validation stays
enabled. Public NTP is not cryptographically authenticated; this is a clock bootstrap,
not a replacement for TLS. Cloudflare supplies the public edge certificate; an incorrect
device clock can still reject it. LAN HTTP has no certificate to check.

The frame retains manual date/time, zone, time sync and certificate checks. App updates
has Check for updates now. Settings pauses automatic photo sync/download batches and
slideshow decoding; explicit sync/cache/library actions still work. Heartbeats, clock
recovery, VPN recovery and approved remote support continue.

Use Android's graceful Power off/Restart controls before disconnecting power. Atomic
configuration/manifest writes and staged verified downloads reduce partial-write damage;
they cannot guarantee filesystem or hardware safety after abrupt power loss. No working
RTC battery or cold-unplug clock retention is claimed.

## Manager budgets and release retention

Shared settings synchronize while connected, including while Settings pauses photo
processing. Local brightness, volume, interval, Fit/Fill, sleep and cache-budget edits
are applied immediately and retained in a durable outbox. Each field carries its last
server value: a newer server edit to that same field wins an offline conflict, while
unrelated edits can both apply. Settings-only updates preserve the photo selection.
An open manager form refreshes untouched fields without discarding unsaved edits;
saving sends only edited fields. Device-only security preferences, USB controls,
Wi-Fi, startup checks and unattended-session consent remain local controls.

Releases includes configurable policies: keep the latest5 releases by default (range1â€“100),
up to200 whole albums (1â€“5,000) and1,000 direct photo choices (1â€“20,000) per frame across
all attached accounts. These assignment budgets bound request size and server enumeration;
they are independent of the frame's photo-count/byte budget. Larger values increase cold
sync work and should be raised gradually. Camera uploads is a separate per-source choice.

Applying retention or uploading a release removes older unassigned entries/APKs. An older
release still assigned to any frame is protected, so the catalog can exceed the configured
count. Already-open downloads retain their file handle and can finish. Reapply the policy
after unassigning an older protected release if it should be retired immediately.

Frame status also reports manufacturer, model, Android/API, firmware, architecture, screen,
density and physical RAM. Reports appear only after the updated app has sent a heartbeat.

## Deployment and rollback

State schema4 migrates schemas1/2/3 while retaining legacy frame records and assignments.
Back up state and the APK directory together before upgrading. Older binaries reject schema4;
rollback requires restoring the matching pre-upgrade state snapshot and previous image,
not starting an old image against migrated data. Schema migration is confined to the
independent Family Frames data volume. The launcher is unchanged by this update.

See the setup repository’s network review for the measured firewall state and its remaining limits.
