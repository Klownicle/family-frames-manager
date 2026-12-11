# Backlight sleep and touch wake

App **0.11.1 / build41** provides backlight power-off sleep with the startup corrections
described below. Manager **0.11.1** exposes the matching setting.

## Use

Set the daily sleep and wake hours as usual. At the sleep boundary, Family Frame pauses
slideshow advancement and switches the backlight off. Android remains awake, with its
logical display on; Wi-Fi, synchronization and status reporting can continue. The old
full-screen black cover and sleep-time brightness override are removed.

Tap anywhere on the sleeping slideshow to restore the backlight. The first gesture is
consumed so it does not also navigate, hide a photo or press a playback button. The wake
period is an inactivity timeout: every subsequent touch restarts the configured interval,
including ongoing swipes and the wake gesture's release.
Playback resumes subject to the existing user Pause choice.

In **Display & sound**, choose **Touch-wake duration**: **1 minute** (default), 2, 5, 10,
15 or 30 minutes. The manager has the same dropdown under Comfort & quiet. It uses the
existing shared per-field settings protocol, including offline changes and conflict handling.
Existing configurations receive a one-minute default; older apps retain their old behavior
until upgraded. The new setting requires app0.10.0.

When the inactivity timeout expires during scheduled sleep, playback pauses and the backlight
turns off again. At the scheduled morning wake, the light returns and playback resumes.
Matching sleep and wake times disable the schedule. The frame's time zone applies.
Settings, setup, backgrounding and other windows requiring focus restore the light; closing
Settings without further interaction follows the same idle deadline; a touch in Settings
also restarts it before returning to the slideshow.

## Hardware control and restoration

The stock PWM backlight driver exposes `/sys/class/backlight/backlight/bl_power`: 4 turns
its power off and 0 restores it. This avoids the firmware's minimum brightness of20/255.
No Android power-key, system suspend, shutdown, firmware write, network ADB or raw register
operation is used. The helper checks the supported PWM driver, canonical control path,
read/write access and current power state on API27 or later. There is no firmware-build
allowlist. Unsupported controls are left untouched with a diagnostic.

A root helper accepts only fixed Sleep/Wake messages through a private subprocess pipe.
The app renews an eight-second lease. EOF (including app process death), invalid input,
helper exit or a missed lease restores backlight power. A file lock prevents overlapping
helpers from simultaneously owning the light. Lifecycle pause/destruction closes the pipe.
The helper changes backlight power only; the configured brightness is retained.

If root/control verification fails, the app reports a backlight-sleep diagnostic locally
and in its existing heartbeat error field. Unsupported or failed controls must not be
treated as proof that the display is off. The software safeguard does not protect against
a kernel hang, failed power supply or hardware fault. Reboot resets the runtime driver state.

## Validation

The connected stock frame demonstrated zero PWM duty with the backlight off while Android
remained Awake, the logical display stayed ON and the installed Family Frame process kept
running. Timed restoration and physical single-tap restoration were observed and confirmed
by the owner. The actual release helper was then loaded from a temporary APK without
installing it: explicit Wake, eight-second missed-lease expiry, pipe closure and invalid
command tests restored the backlight. The installed app and registration were untouched.

Host policy tests cover schedule boundaries, overnight/daytime windows, equal-time disabling,
DST, all dropdown durations, exact one-minute expiry, settings/background behavior and lease
expiry. Controller tests validate the default, supported choices, typed updates and conflicts.
HTTP integration and admin browser checks cover management settings.

The production Activity's complete scheduled sleep/touch/lifecycle flow still requires
owner acceptance after installation. No whole-device suspend, power savings measurement,
overnight endurance or hard-power-loss claim is made. App0.10.0 is published for mirroring
but deliberately remains **unapproved** on the owner's manager. Launcher unchanged.

## 0.10.1 startup correction

In 0.10.0, entering scheduled sleep could cancel the first decode while leaving the initial
Set up this frame placeholder visible. Both frames retained their registrations and cached
photos. Version0.10.1 initializes that screen from the saved login, rolls back the pending
render/history on sleep and requests a first photo immediately on wake when none has rendered.

The backlight firmware allowlist in0.10.0 also rejected Mom's compatible build. Version0.10.1
uses capability checks instead. The actual hotfix helper passed explicit Wake, missed lease,
EOF, invalid-command and stopped-helper recovery tests on Mom's connected device without
installing the APK. The full Activity startup/wake acceptance test follows owner installation.

## Touch idle timeout correction0.11.1

The wake interval now counts from the latest touch rather than the first wake tap. Twelve new virtual-clock assertions cover a near-expiry touch, exact renewed expiry, all six configured durations, repeated activity, an expired timer while using Settings, daytime activity and scheduled morning wake. All native policy suites and the signed APK build passed. Final on-frame acceptance follows owner approval/install; no device was silently updated. The existing backlight helper, schedule and saved wake duration are unchanged.
