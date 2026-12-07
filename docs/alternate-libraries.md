# Alternate Libraries

Android **0.9.0 / build37** and manager **0.9.0** add **Alternate Libraries** to
**Slideshow configuration** on the frame and in the management website.

## Intended use

Attach multiple Immich account libraries to one frame and share the desired albums,
Camera uploads or individual photos from each. Alternate Libraries lets one library
have the whole slideshow for a calendar period, rather than mixing accounts.

| Choice | Behavior |
|---|---|
| Off (default) | Mix the enabled libraries using the selected Photo order. |
| Daily | One library until local midnight, then the next library. |
| Weekly | One library until Monday at local midnight, then the next library. |
| Monthly | One library until the first of the next month, then the next library. |

Calendar boundaries use the frame's configured time zone, including daylight-saving
changes. These are calendar periods, not 24-hour/7-day/30-day timers starting when the
setting is enabled. The current library is shown in Slideshow configuration; the manager
also shows the next boundary. One participating library simply remains selected.

The cycle is deterministic across restarts and offline operation. Enabled libraries
with configured sharing are ordered by stable source ID; a calendar-period index picks
one in round-robin order. Renaming or reordering libraries does not restart the cycle.
Attaching/removing a library, changing its sharing eligibility or locally disabling it
can change the current selection immediately. There is no user-selected starting library.
An attached library with no sharing configured does not consume a rotation slot.

## Photo order and cache

Shuffle, Chronological, Photos On This Day (Mixed), and Today operate **within the
active library**. Hidden photos and existing sharing restrictions still apply. If that
library has no eligible photos (including no captures today in Today mode), the frame
waits instead of substituting photographs from another library.

Online playback continues to select from the active library's full assigned collection,
reusing matching cached files. The stable offline sample remains spread across the
assigned libraries; enabling rotation or crossing a calendar boundary does not erase or
resample it. Offline playback uses only saved eligible photos from the active library.
Consequently, only part of a 500-photo mixed cache may be available during one period.
If none are saved for the active library, the app waits for connectivity; it does not
mix another library into that period. Normal assignment changes and cache limits retain
their existing behavior.

At a boundary, prior-library slides, history and pending renders stop being eligible.
The online scope changes and fresh metadata is requested. Offline calendar selection
uses the same rule as the server. Correct device date/time and time zone are required.
Settings edits made on the frame use the existing saved per-field synchronization queue.

## Rollout

Deploy manager 0.9.0 and approve **app 0.9.0/build37** only when ready. Install the APK
through the existing user-approved Android flow, then choose the rotation interval.
The manager disables the new interval choices for known app versions older than build37.
Off remains the default and deployment does not change existing frame selections.
The published APK is deliberately left **pending owner approval** on the pilot server.
No launcher, firmware, VPN, Cloudflare or Immich changes are required.

## Verification and limits

Synthetic controller/native tests cover matching calendar vectors, daily/weekly/monthly
and year boundaries, DST, disabled/empty/single libraries, stable offline retention,
active-library selection, stale online scopes and composition with Today. Isolated HTTP
tests exercise administrator and device settings, online source isolation and unchanged
offline sampling. Existing playback, cache, policy and admin tests remain part of the
release checks. Physical-frame acceptance follows owner approval and installation;
this release is not silently installed or enabled on an existing frame.
