# Administrator features, workflows and limits

## Access key

Sign in with the administrator access key. The browser keeps it only in memory, not localStorage
or a durable cookie; refresh/sign-out requires re-entry. Access-key replacement asks for the current
key and a new **32–512 printable ASCII character key without spaces**. Generate/copy/save the new
key before replacement. The controller atomically persists a hash and generation. Future requests
with the old key fail; an already authorized in-flight request may finish. After rotation, restart
does not reactivate the environment bootstrap key. This is not a username/password or multi-admin
role system. No actual production key was rotated during UI fixture tests.

## Sources and family frame records

A source is a restricted API key for a particular user on the configured Immich server. The key
stays server-side. Create multiple sources to use different users' libraries; up to100 sources
and100 frames are accepted. Keys can be replaced after validation. A used/default source cannot
simply be deleted. API permissions do not grant access to another Immich user's private library.

Create Mom and Dad as separate frame records with different names, settings and photo choices.
They can initially use the same source; switch one record's source later as needed. Source changes
isolate the frame's collection, cache and hidden-photo scope. The manager's photo assignments
are its own sharing state; they do not create/modify Immich user accounts or native album shares.

Generate a one-use 12-character enrollment code with a **15-minute** expiry, enter it in the
physical app, and keep the saved per-device token there. Rotating a frame token invalidates its
future requests and requires re-enrollment. The shared edge header is not a replacement token.

## Albums and individual photos

Select up to **200 whole albums per frame** and **1,000 directly selected photos**. Whole-album
selection visually selects all included photos and prevents redundant individual choices inside
that album. Direct choices can be added separately; overlapping assets deduplicate. Save applies
the draft to that frame/source. Drafts survive internal navigation in the same browser session,
but refresh/sign-out loses unsaved drafts; an unload warning helps prevent accidental loss.

The photo cache count is a separate setting: default500, range1–1,000. Equal-weight seeded random
sampling considers the union of all authorized assigned photos. An actual assignment change
reshuffles the candidate set; unchanged/reordered assignments and display changes do not. Shared
album contents are refreshed from Immich and new assets become eligible. Synchronization is polling
and batched downloads, not an instant push contract. An offline frame cannot learn an unshare yet.

## Per-frame settings and telemetry

Remote settings include photo interval, brightness, volume, Fit/Fill, album/date preferences,
sleep window, timezone, photo order (including On This Day) and cache count/byte budget. Effective
values are consumed at sync; selected local app overrides can apply until server settings change.
On This Day searches the full assigned library by frame-local month/day before sampling; if no
match exists, it uses the any-day shuffle fallback. No videos are included.

The frame list/details report recent heartbeat, online status, app version, uptime, current photo,
sleep/cache state, errors and available/coherent storage telemetry. Heartbeats are roughly every
30 seconds; online means seen within90 seconds. Unknown telemetry displays as unknown rather
than a fabricated zero. Storage is the data filesystem, not advertised raw flash capacity.

Current hardware-detail limitation: the website identifies a frame by its controller record ID,
name and software version. Full model, Android build, display and memory details are on the
physical app's About page; they are not all shipped as remote hardware telemetry in this release.
There are no remote Wi-Fi, ADB, power, manual clock or arbitrary shell controls. A heartbeat
does not prove the physical display is working. Hidden Images preview/Unhide is on the app only,
not a manager gallery. Cached Library replacement is likewise an app-local workflow.

## Releases and remote offers

Upload a verified Family Frame APK (maximum64 MiB), inspect its metadata/hash, then assign it to
the intended frame. The native app downloads/verifies it and offers a user-approved install.
The site can download catalogued APK releases through an authenticated stream with size/hash
checks; no public bearerless release link is exposed. A downloaded APK is not automatically installed.
Launcher and Rethink updates are outside this protocol. There is no unattended fleet rollout,
rollback automation or firmware-update channel. Keep release versions immutable.
