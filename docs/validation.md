# Validation and limits — December7,2026

Latest artifacts: Android0.6.0/code33, manager0.6.0. Launcher0.5.0/code5 is unchanged.
Tests concern one rooted Android8.1 pilot, not broad device compatibility or fleet endurance.

- Native host suites passed, including20 persistent-notice checks and22 weather/clock checks.
- GitHub mirror/approval policy passed26 checks; weather/search/shared-setting checks passed23/24/14.
- Isolated HTTP integration passed25 groups including approval authentication and device offers.
- Admin59 tests and production build passed. An actual synthetic browser selected a location
  and saved name/coordinates together; a no-match search preserved the saved place.
- Physical0.5.0/code31 showed a selected place label and narrower weather above the wider clock.
  Independent placement, control avoidance and widget persistence were previously observed.
- All500 main cached photos were retained at the completed visual checkpoint. New0.6.0
  approval/persistent-banner device results will be recorded in the release notes as completed.
- Separate manager upgrades preserved private environment, frame settings/assignments and
  six original Immich/proxy container identities. Existing Immich services were not modified.
- Public artifact manifests identify the exact original signer and core source/resource hashes.

Unverified: complete firmware restoration/recovery-menu navigation, RESET behavior, powered OTG,
long power-off RTC retention, hard power-cut durability, flash/low-space endurance and fleet scale.
Sleep remains app black/dim; hardware backlight-off with touch/scheduled wake needs verification.
App-window remote support cannot show separate Android/system/permission windows. Installation
requires device approval. No firmware, private runtime state, diagnostics or photos are published.
