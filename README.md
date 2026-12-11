# Family Frames manager

> **Personal AI-created project — no warranty or support.** Project-specific code and
> documentation were created entirely with AI for the owner's personal use. Free to use
> under the [MIT License](LICENSE). Software and instructions are provided **as is**;
> correctness, completeness, functionality, compatibility and security are not guaranteed.
> There is no obligation to provide assistance, maintenance, fixes or updates. Use at your
> own risk; warranty and liability limitations apply to the extent permitted by law.
> Read [the full usage and support disclaimer](DISCLAIMER.md). Third-party rights remain unchanged.

A self-hosted admin website **and controller API** for multiple independent photo frames backed
by an existing Immich server. Current packaged release: **0.13.0**. React/Vite frontend,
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





## Secondary cache and per-library playback0.12.0

Android **0.12.0 / build42** and manager **0.12.0** add an automatic secondary cache for encountered online photos and per-library Photo Order, Image Alignment and Photo Fit overrides. Primary offline selection stays unchanged; Default inherits the main setting. Clear cache clears both tiers. See [behavior, storage safeguards and validation](docs/secondary-cache-and-libraries.md).





## Offline playback and compact libraries0.13.0

Android **0.13.0 / build43** and manager **0.13.0** use one **Save libraries** action for attachments and overrides, compact library rows, explicitly primary-only cache galleries, and offline playback from both cache tiers with saved/local slideshow and per-library settings. See [behavior, legacy metadata migration and storage safeguards](docs/secondary-cache-and-libraries.md).
