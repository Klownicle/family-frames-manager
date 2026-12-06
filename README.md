# Family Frames manager

A self-hosted admin website **and controller API** for multiple independent photo frames backed
by an existing Immich server. First formal packaged release: **0.1.0**. React/Vite frontend,
ASP.NET Core/.NET 10 backend, separate Docker Compose project; no Immich database changes.

Mom and Dad can share one read-only Immich source account with different assigned albums/photos.
Mom can later switch to another source account without changing Dad's choices. The manager retains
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
