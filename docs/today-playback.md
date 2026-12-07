# Today photo order

Android **0.8.0 / build36** and manager **0.8.0** add **Today** to Photo order in
Slideshow configuration, both on the frame and in the manager.

## Intended use

Share an account's **Camera uploads** collection to a frame, then select Today. As phone
photos arrive in Immich, the frame discovers the eligible current-day photos through its
normal metadata polling and displays them in capture-time order, earliest first. It loops
through that day's collection rather than shuffling. Newly discovered later captures follow
the current position; an earlier capture uploaded late is inserted in chronological order
on the next pass through that position. Prefetched selections are reconsidered when the
reported day count changes, without resetting the displayed cursor to the beginning.

The mode also works with assigned albums, individual photos and multiple enabled source
libraries. It does not silently share Camera uploads or grant access to unassigned photos.
Choose the sources/albums/Camera uploads you want in the management website as usual.
Hidden photos, local library switches and cache-skip preferences continue to apply.

## What Today means

- The **full capture date**, including year, must equal the current date in the frame's
  configured time zone. This is separate from Photos On This Day (Mixed), which can show
  the same month/day from older years.
- Dates and chronological order use capture timestamps, not the upload timestamp. An old
  photograph uploaded today does not become a Today photograph. Missing/invalid capture
  dates are excluded rather than guessed.
- The window runs from local midnight, inclusive, to the following local midnight,
  exclusive. Daylight-saving changes can make that window 23 or 25 hours.
- At midnight, prior-day slides/history/prefetch stop being eligible and the online cursor
  starts a new daily scope. Changing the time zone also changes that scope.
- If no eligible current-day photos exist, the app says **Waiting for today's photos**.
  It keeps checking for new content; it does not substitute older photographs.

The normal photo-duration setting determines the pace. Pause, Previous/Next, fill/fit,
transitions, clock/weather and the other display controls retain their existing behavior.
Polling and upstream metadata caching mean new photos are discovered eventually, usually
on the existing tens-of-seconds cadence; this is not an instantaneous push guarantee.
A photo uploaded late with an earlier capture timestamp appears in its chronological place
on a subsequent pass. The frame's date/time and time zone must be correct.

## Cache and offline behavior

Today selects from the full eligible online collection. If a selected photo already has a
matching cached copy, that file is reused. Otherwise it uses the bounded online prefetch
window inside the existing byte allowance and free-space safeguard.

The main random offline cache is not cleared, resampled or replaced by this mode. While
offline, Today cycles only through current-day photos that are already saved, including
usable online working files. A frame may have no such photos even when its general cache
contains hundreds of earlier photos; it then waits for connectivity/current-day content.
At the next midnight, yesterday's files remain subject to normal cache retention but are
not displayed by Today. Switching to another order restores its usual playback choices.

## Rollout and approval

Deploy manager 0.8.0, approve the GitHub-mirrored app **0.8.0 / build36**, and accept its
normal user-approved Android installation. Then choose Today. The manager disables the
Today choice for a frame known to be running an older app. Existing frame orders and
sharing selections are not changed by deployment. No Immich, firmware, launcher, firewall,
registration or Cloudflare change is required.

## Validation limits

Controller tests cover year/zone/midnight boundaries, 23/25-hour daylight-saving days,
chronological cycling, discovery after the previous last capture, hidden/skipped photos,
empty days, and stable offline sampling. Production-backed Android host tests cover daily
filtering, offline retention, cursor-preserving prefetch invalidation and stale-day expiry.
Isolated HTTP tests exercise setting persistence and rejection of stale media/cursors.
These tests use synthetic clocks/photos and host Android adapters. Physical-frame Today
acceptance follows the owner's release approval and installation; no live frame was
silently switched into the new mode for development.
