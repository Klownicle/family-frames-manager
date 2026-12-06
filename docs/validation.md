# Validation and practical limits — 2026-12-06 snapshot

The original pilot reached native app 0.1.20/code21, launcher 0.5.0/code5 and a functioning
controller/admin UI. The tested frame remained on stock Android 8.1. Reported observations
below are historical evidence, not an assertion that every later device or build is identical.

* Native policy suite: 477 established assertions, 12 zoom checks, five random-playback groups
  including 2,000 draws, and 19 time-packet checks. Production-backed cache/hidden host tests
  previously passed 93 assertions on the unchanged relevant code.
* Backend suites covered random cache/date selection, focus hints, hidden state, assignments,
  administrator rotation and authorization/persistence. The final integration run passed 21 groups.
* Admin local policies passed 44 groups; production Vite build passed. Synthetic browser fixtures
  exercised actual components for sharing drafts, key rotation and release downloads without real keys.
* Device controls/highlights were confirmed by the user. Pinch viewport changes, one-photo cache
  replacement, date-based selection and the retained-header Connection dialog were checked.
* An isolated On This Day test used the full assigned library: no matches fell back to 500 sampled
  candidates; a next-day timezone yielded only its four matching assets. Temporary test records were removed.
* One-photo removal retained 499 selections and introduced one candidate without changing hidden state.
  The new photo was queued; that observation alone did not prove its final download had completed.
* Startup corrected a deliberately wrong 2025 clock using public time; manual time/timezone and normal
  TLS certificate checks passed. A graceful warm reboot retained RTC/system date, timezone, configuration,
  cache generation and the 283 files captured for that check with startup sync temporarily off.
* Final code21 installation preserved identity/credentials/cache. Latest observed normal playback had
  334/500 files cached and no sync error; a complete final 500-file run was not claimed.
* External controller auth, release size/hash/MIME/no-store and rejection without device credentials
  passed. VPN/stock updater readback remained protected after reboot.

Still unverified: a complete firmware restore, arbitrary recovery menu navigation, RESET pinhole
behavior, a working power-plus-OTG keyboard adapter, hard power-cut durability/RTC backup battery,
long-term flash endurance, low-space soak tests and large-fleet scaling. Sleep is an app black/dim
screen, not a certified hardware backlight-off state. Factory root and permissive SELinux limit
the appliance's security posture. A recent heartbeat cannot prove the panel is physically displaying.

No latest publication includes raw test logs, live photo fixtures, firmware dumps or runtime credentials.
Standalone packaging checks are recorded separately in PUBLICATION.md when completed.
