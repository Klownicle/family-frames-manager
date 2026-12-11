# Validation and limits — December 7, 2026

Latest artifacts: Android 0.6.1/code 34 and manager 0.6.1. Launcher 0.5.0/code 5 is unchanged.
The pilot is one rooted Android 8.1 frame; this is not a broad compatibility or endurance claim.

- Published 0.6.0/code 33 was downloaded anonymously from GitHub, imported pending approval,
  and verified byte-for-byte against the signed APK. Owner approval enabled its device offer.
- On the physical frame the update banner remained visible for over 70 seconds while photos
  advanced. Do Not Update dismissed it without installing. After an owner-initiated restart,
  the latest offer appeared again. The owner installed 0.6.0 and confirmed the certificate
  button moved to Connection. Android installation still requires device approval.
- New code 34 compiles/signs with the unchanged original signer. Its chipset/board report and
  forced weather refresh require installation before claiming a new physical UI observation.
- GitHub release policy: 27 checks; weather: 25; controller policy: 60. Admin: 59 tests and
  production build passed. Earlier isolated HTTP integration passed 25 groups.
- An upstream weather failure recovered on code 33; the controller produced a fresh forecast
  and device weatherError cleared. The 500-photo main cache remained intact.
- Manager deployment preserved private environment, assignments/settings/releases and six
  original Immich/proxy container identities. Existing Immich services were not modified.
- Release manifests identify the original APK signer and exact core source/resource hashes.

Unverified: complete firmware restoration/recovery-menu navigation, RESET behavior, powered
OTG, long power-off RTC retention, hard power-cut durability, flash/low-space endurance and
fleet scale. Sleep remains app black/dim. Hardware backlight-off with reliable touch/scheduled
wake has not been proven. App-window remote support cannot show separate Android/system/
permission windows. No firmware, private runtime state, diagnostics or photos are published.

## Online-first 0.7.0

3017 full-library cursor/order assertions, 16 new production-backed Android cache/selection lifecycle assertions, existing native policy/cache/hidden tests, 60 controller policy checks, 59 admin tests and production builds passed. Isolated HTTP integration passed 27 groups, including access to both assigned photos when the offline target is one. Signed APK retains the original signer. Manager deployment preserved the private environment, existing frame settings/assignments/releases and six Immich/proxy containers. Physical online/offline playback acceptance awaits installation of build35; USB was unavailable.

## Today order 0.8.0

19 controller Today assertions and 18 production-backed native Today assertions cover midnight/year/timezone/DST boundaries, chronology, empty days, stable offline retention and new-upload prefetch invalidation (including unchanged counts). Existing 3017 online cursor/order assertions, native policy/cache/hidden checks, 59 admin tests and production builds passed. Final isolated HTTP integration passed 28 groups. The APK retains the original signer. Manager deployment preserves settings, selections, releases, private environment and existing Immich services. Today mode has not been silently enabled on an existing frame; physical acceptance follows the owner approval/install workflow.

## Alternate Libraries 0.9.0

24 controller calendar/library assertions and 16 native production-backed rotation assertions passed. Coverage includes matching server/client calendar vectors, disabled/empty/single sources, monthly year rollover, daily/weekly/monthly selection, DST boundaries, offline source filtering and cache retention. The isolated HTTP integration passed 29 groups, including admin/device setting synchronization, online source isolation, stale cursor rejection and unchanged offline sampling. Existing 3017 online playback assertions, 19 Today controller assertions, native policy/cache/hidden suites, 59 admin tests and production builds passed. APK signing retains the original certificate. Physical acceptance follows owner approval/install; this version is not silently installed or enabled on either frame.

## Backlight sleep 0.10.0

24 native sleep/schedule/lease assertions, 14 controller duration/default/conflict assertions, 30 isolated HTTP integration groups, 59 admin tests and production builds passed. Browser checks saved numeric 30-minute and one-minute settings without unrelated edits. Actual hardware confirmed backlight-off with Android Awake and physical touch input. The final APK helper, loaded temporarily without installation, restored after explicit Wake, missed lease, pipe EOF, invalid input and guarded recovery after a forced helper stop. The original signer is retained. The complete production Activity flow requires owner acceptance after approval/install; no APK was approved or silently installed.

## Sleep startup hotfix0.10.1

Native policy suites passed, including28 sleep/capability checks and9 render-fence checks. The actual final helper passed explicit wake, lease expiry, EOF, invalid input and stopped-helper guarded restoration on Mom's device without installation. Saved login authenticated successfully, cache remained500, and registrations were preserved. Full Activity startup/wake acceptance follows owner approval/install. Firmware-build allowlists are removed.

## Display controls0.11.0

152 new native dimming/startup/baseline/manual-override/library assertions, 18 pinch/pan assertions, existing native cache/policy suites, 25 controller display checks, 31 isolated HTTP integration groups and 59 admin tests passed. Production builds and browser settings synchronization checks passed. The original APK signer is retained. Final physical UI/gesture/evening-to-morning acceptance follows owner approval/install; no APK was approved or installed. See [behavior and validation](display-controls.md).

## Library browsing0.11.1

All63 admin tests and production build passed. Browser checks verified explicit multi-library selection, global search, single-library auto-loading and preserved cross-library saves with colliding upstream IDs. See [the synthetic checks and behavior](library-browser.md). No device build or firmware change.





## Secondary cache and library overrides0.12.0

All 35 isolated HTTP integration groups passed with matching controller/test-script hashes, alongside 64 admin tests, the production UI build, native policy/cache host suites, 15 controller library-playback checks and 9 secondary-cache checks. New native suites include 21 secondary-cache and 31 library-playback assertions. The original APK signer and all 76 core source hashes are verified. The manager deployment preserved frame settings/sharing/release choices, its private environment and six existing Immich/network containers. Deployed browser controls passed independent selection, checkbox preservation, Refresh/draft retention and draft discard checks. Real secondary-cache telemetry and physical-frame acceptance follow owner installation; no new APK was approved or installed. Host image decoders are synthetic adapters, not real JPEG/power-cut tests. See [behavior and acceptance boundaries](secondary-cache-and-libraries.md).





## Two-tier offline playback0.13.0

Local checks passed:66 admin tests/build; native policy/cache host suites including25 new offline metadata/restart/policy/lease/migration checks;15 controller library checks,16 secondary-cache checks and .NET build. All76 core source hashes match the original-signer APK. All37 isolated HTTP integration groups passed. Independent manager deployment preserved settings/sharing/release choices, private environment and six existing Immich/network containers. Deployed browser checks verified one Save libraries action, compact rows, new-source override drafts, Refresh preservation, primary-cache wording and draft discard without changes. Public source/artifact preflight checks are recorded with this export. No APK approval or installation was performed; physical-frame acceptance follows owner installation. Host image adapters are synthetic.




## Two-tier offline playback0.14.0

Local checks passed:66 admin tests/build; native policy/cache host suites including14 presentation/global-order/legacy/restart and25 offline two-tier assertions;16 controller presentation/compatibility/persistence assertions,16 secondary-cache assertions and .NET build. All76 core source hashes match the original-signer APK. All37 HTTP integration groups, independent manager deployment/preservation and live browser checks passed. Obsolete library-order fields were intentionally retired; sharing, presentation/main settings, releases, private environment and six existing Immich/network containers were preserved. Browser checks confirmed two side-by-side presentation dropdowns, no per-library Photo Order, the main order retained, one Save libraries action, Refresh draft preservation and test-draft discard without a live save. No APK approval or installation was performed; physical-frame acceptance follows owner installation. Host image adapters are synthetic.
