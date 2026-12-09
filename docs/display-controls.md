# Scheduled dimming and slideshow controls

Android 0.11.0 (build 40) and manager 0.11.0. The APK is published for owner approval; publishing or mirroring does not install it.

## Simulated light dimming

In Display & sound, enable **Simulated light dimming before sleep**, then open **Configure simulated dimming**. It is **Off by default**, so upgrading preserves existing brightness and sleep behavior. Choose 1–6 hours before the scheduled sleep start (default 3). Equal sleep/wake times disable the sleep schedule and the simulation has no active window. The frame's configured time zone determines the daily schedule.

The fade is linear from the brightness saved before simulation to zero requested brightness at sleep time. At 70% normal brightness, with sleep at 20:00 and a three-hour window, it starts at 17:00, requests 35% at 18:30, then enters backlight sleep at 20:00. The hardware minimum visible brightness still applies during the fade; scheduled sleep switches off the supported backlight while Android stays awake and playback pauses.

Enabling dimming or starting/restarting the app halfway through a window immediately catches up after startup clock restoration. A two-hour window ending at 20:00, enabled at 19:00, requests half the saved normal brightness. There is no new full-length fade after restart. Startup during sleep retains the established sleep and touch-wake behavior. Startup after a missed sleep restores the saved normal brightness rather than retaining a temporary evening override.

Manual brightness edits on the frame or through management apply immediately. **Return to brightness schedule if brightness changed during simulation** defaults On, with a 15-minute hold; choose any 1–60 minute interval. After that hold, the frame rejoins the current point of the original fade curve. With Return Off, a manual edit cancels simulation for that sleep cycle. The hold/cancellation and original brightness survive an app restart. Changing the simulation schedule resets its manual-override decision.

**After sleep, normal brightness returns to the value from before simulation.** Evening manual overrides are temporary, including when simulation was cancelled for that cycle. The normal setting is restored when sleep begins, so temporary touch wake during sleep also uses normal brightness. An intentional brightness edit outside the simulation becomes the new normal. Disabling simulation restores its original baseline unless a new outside-window edit has replaced it. Ordinary fade ticks never rewrite the configured brightness.

The simulation status shows progress, requested display brightness, waiting/sleeping state, manual hold or cancellation. Management shows the last device-reported status when enabled; an offline frame's last report is not live telemetry. The manager stores shared settings; the device calculates brightness locally, so a configured schedule continues offline with a correct clock. Public time sync, network failure handling and backlight guards retain their existing behavior.

## Photo placement and gestures

Slideshow configuration offers **Image alignment: Bottom or Top**, default Bottom. It controls the initial Fill crop; Fit remains centered. Existing face-aware framing may adjust that crop to protect detected faces, or choose Fit when a face group cannot fit the crop.

Drag vertically on a vertically cropped photo to inspect its top or bottom without pinching first. Motion is bounded to the actual image. Horizontal swipes retain next/previous navigation; existing pinch zoom and zoomed panning remain available. The temporary viewport resets for the next photo or an alignment/sizing change. This does not create additional cached image files.

## Libraries and screen layout

Slideshow configuration now contains compact playback choices and a **Libraries** button. That submenu holds local library On/Off switches and **Back to Slideshow configuration**. On This Day settings retain their own return button. The main Slideshow configuration page has no scrolling container; a long library list may scroll within its submenu.

At least one attached library must remain enabled. The frame blocks disabling the final enabled library, including offline. The controller rejects the same invalid request. Legacy all-disabled selections are repaired by enabling the first attached library, and removing the only enabled attachment enables a remaining attached library. These switches do not create assignments: sharing remains administrator-controlled.

## Management and compatibility

The manager exposes dimming enable, 1–6 hour window, return toggle/delay, progress and Top/Bottom alignment alongside existing settings. Values synchronize in both directions with per-field conflict handling. Normal brightness and derived simulation brightness are separate. Use app 0.11.0 or later for these behaviors; older clients retain their prior display behavior.

No firmware replacement, launcher update or change to the original Frameo fallback is needed. Existing login, sharing, offline cache, release approval and VPN lockdown are retained. Libraries must already be attached to the frame, with readable Immich sources.

## Validation and remaining acceptance

Host checks passed: 152 new native dimming/startup/baseline/manual-override/library assertions; 18 pinch/pan assertions; existing native policy and cache lifecycle suites; 25 controller display/default/sync/telemetry/library assertions; 31 isolated authenticated HTTP integration groups; 59 admin tests; production native, controller and admin builds. Browser checks exercised Off defaults, disabled controls, two-hour selection, manual-return Off/On, a 60-minute hold, Top alignment, typed save patches and preservation of a newer device brightness value.

The release keeps the original Android signing certificate. Final production touchscreen layout, vertical dragging and full evening-to-morning behavior on Mom's and Dad's frames require owner approval/install and device acceptance. Host tests are not an overnight hardware or power-cut test. Firmware was not inspected or changed for this feature.
