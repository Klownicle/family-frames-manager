# Family Frames manager

> **Personal AI-created project — no warranty or support.** Project-specific code and
> documentation were created entirely with AI for the owner's personal use. Free to use
> under the [MIT License](LICENSE). Software and instructions are provided **as is**;
> correctness, completeness, functionality, compatibility and security are not guaranteed.
> There is no obligation to provide assistance, maintenance, fixes or updates. Use at your
> own risk; warranty and liability limitations apply to the extent permitted by law.
> Read [the full usage and support disclaimer](DISCLAIMER.md). Third-party rights remain unchanged.

A self-hosted admin website **and controller API** for multiple independent photo frames backed
by an existing Immich server. Current packaged release: **0.15.3**. React/Vite frontend,
ASP.NET Core/.NET 10 backend, separate Docker Compose project; no Immich database changes.

Mom and Dad can share one read-only Immich source account with different assigned albums/photos.
Either frame can attach multiple accounts, share albums/photos across them and locally disable a library. The manager retains
all frame records, current assignments, settings, online status, storage and software-release offers.

* [Deployment and private backup/restore](docs/deployment.md)
* [Admin interface, features and limits](docs/administration.md)
* [API/authentication and configuration](docs/architecture.md)
* [Cloudflare and local admin access](docs/cloudflare.md)
* [Development and packaging](docs/development.md)
* [Validation and remaining limitations](docs/validation.md)
* [Complete hardware/launcher/app setup](https://github.com/klownicle/family-frame-setup)

Only photos are shared. No video playback, arbitrary device shell, unattended APK installation,
Wi-Fi password distribution, firmware flashing or remote wake-from-power-off is implemented.
Public access uses a configurable edge header plus separate per-frame/admin authentication.

* [Multiple libraries, Camera uploads, remote support and current management behavior](docs/multiple-libraries-and-management.md)

* [Weather, location search and clock](docs/weather-and-clock.md)
* [GitHub APK mirroring, approval and persistent notices](docs/github-releases.md)


## Screenshots

Actual current admin interface with synthetic demonstration data. These are screenshots, not live family records; no personal photos, credentials or precise locations are included.

![Frame dashboard with sample Mom and Dad frames](docs/images/admin-dashboard.jpg)

![GitHub mirroring, approval and update management](docs/images/admin-releases.jpg)

* [Online-first playback, cache reuse and offline fallback](docs/online-playback.md)

* [Today: current-day chronological photos and new uploads](docs/today-playback.md)

* [Alternate Libraries: Daily, Weekly and Monthly rotation](docs/alternate-libraries.md)

* [Backlight-off sleep and configurable touch wake](docs/backlight-sleep.md)

* [Scheduled dimming, brightness restoration, photo alignment and library controls](docs/display-controls.md)

* [Library browsing and global album search](docs/library-browser.md)



## Presentation-only library overrides0.14.0

Android **0.14.0 / build44** and manager **0.14.0** remove per-library Photo Order. Image Alignment and Photo Fit remain in two compact columns with Default inheritance. The main Photo Order controls every eligible library, online and offline. Old order fields are ignored/retired without changing sharing or the primary cache. See [behavior and migration](docs/secondary-cache-and-libraries.md).

## Latest Only (Static)

Use manager 0.15.3 with Family Frame 0.15.0 (build 47) or later. Share a whole album in **Photos & albums**, then open **Frame settings**, set **Photo order** to **Latest Only (Static)**, choose the album and save. The frame can change Photo order. Only the administrator can change the album.

Leave **All enabled libraries** selected to follow every shared album and individually assigned photo across libraries enabled on the frame. A selected album never falls back to a different library. An empty, unshared or switched-off album waits until there is an eligible photo. The usual timer, manual slide changes and alternating libraries are suspended in this mode.

The frame checks its manager during normal sync, typically every 10 seconds. Album data may be cached for 25 seconds. The manager notices new album members between checks, even when a scan was taken years ago. On first use and for additions discovered together, the manager ranks by Immich upload time. If those times match, the original capture instant wins, then the lowest original Immich photo ID. This stable tie rule matches the phone album tested here. Other mobile sort settings may give different results. Exact past album-add order cannot be reconstructed. The manager persists current membership and ranks in its data volume across restarts.

The frame switches once the new photo is available. It can keep the previous eligible photo visible while downloading if cache space allows. Offline it holds the saved selection until it can sync again.

### Camera Uploads

Each attached library has a Camera Uploads option in the static album picker. When labeled **shared photos only**, it includes camera photos shared directly or through assigned albums. Selecting this filter never shares new photos. To include all future uploads from that account, check the whole Camera Uploads collection in **Photos & albums** and save. All enabled libraries uses eligible camera photos alongside the other shared photos.

## Testing a pending APK

Open **Releases** and scroll to **Send to a frame**. Select a frame and an **Unapproved (test only)** version, then choose **Send test build**. Only that frame gets a test offer. The global approval state stays unchanged. Installation still requires confirmation on the frame.

To remove the pin, choose **Follow latest approved release** and save. Already installed versions stay installed. See [release management](docs/github-releases.md).
