# Validation and practical limits — December 7, 2026

Current artifacts: Android 0.2.3/code26, manager 0.2.2, unchanged launcher 0.5.0/code5.
All observations concern the single stock Android 8.1 pilot; they do not establish fleet endurance.

- Isolated HTTP integration: 24 groups passed, including multi-source authorization, persistence,
  managed uploads, cache inventory, remote-session bounds, source-key replacement and shared-setting conflicts.
- Shared settings controller policy: 14 assertions passed. Admin: 55 tests and production build passed.
- Actual React component in a synthetic browser fixture: device brightness 0 updated the open form,
  an unsaved 22-second interval survived, and Save sent only that interval rather than stale brightness.
- Native production-backed host checks: 36 cache revision, 27 hidden-state/outbox, 21 hidden-preview,
  nine hidden-sync and nine day-buffer preservation assertions passed. Other established policy suites
  cover gesture/zoom, random playback, storage, updates and time packets; see the executable tests.
- The exact code26 APK preserved enrollment and all 500 existing main cache files when installed.
  Its 56 core source/resource hashes match the release receipt and its signer is unchanged.
- Device brightness 0 migrated to the manager; a native 40% edit reached the server while Settings
  was open, a server 62% edit updated the device, and final brightness was restored to 0%.
- Code25 physical drag tests showed movement, short-drag return and committed photo changes.
  Actual two-finger input changed the viewport. User confirmed controls and press highlights.
- Owner-approved remote capture/tap/stop worked. Code25 public-path captures took about3.5–3.7seconds
  and a tap acknowledgment about2.3seconds. This is a measured example, not live-video performance.
- A live restricted Camera uploads query returned1,541 photos. A second real account is not yet
  enrolled; multi-source ID isolation/authorization is covered by synthetic integration.
- On This Day preserved500 main selections while four supplemental matches produced504 total files.
  The byte/free-space policy still applies; 500 is the main count, not a strict all-files limit.
- Public header/device-auth checks passed in the pilot. Separate controller upgrades preserved its
  private environment, settings/assignments and all six pre-existing Immich/proxy container identities.
- Wrong-clock startup recovered via public time; graceful restart was observed. No reliable RTC
  backup battery, prolonged power-off clock retention or hard power-cut durability is claimed.

Still unverified: complete firmware restore, full recovery-menu navigation, RESET pinhole behavior,
power-plus-OTG keyboard, flash endurance, low-space soak, broad device-wide default-deny networking
and large-fleet scaling. Sleep is app black/dim, not certified hardware backlight-off. Factory root,
permissive SELinux and Android8.1 remain residual limits. Offline devices learn revocations only on reconnect.
No runtime keys, firmware, personal photos or raw private diagnostics are published.
