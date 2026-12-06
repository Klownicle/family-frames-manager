# Architecture, configuration and API boundaries

```text
Admin browser (trusted LAN) -- administrator key --> Controller + admin UI
Frame -- HTTPS + edge header + device token --> Cloudflare tunnel --> Controller
Controller -- restricted per-source API key --> Existing Immich API
Controller state/releases --> independent Docker named volume
```

ASP.NET Core serves React's production assets and `/api` from one origin. Its JSON state store
uses atomic replacement and concurrency guards, not a distributed database. This is a small
family pilot. Photos and update downloads are authorized to the requesting frame/current source;
arbitrary asset IDs, another frame's choices and obsolete collection scopes are rejected.
The controller proxies authorized Immich image bytes; Immich API keys are never sent to devices.
Anonymous optional face geometry guides cropping; names/biometric identities are not part of
frame metadata. Ordinary metadata is cached briefly (25 seconds) to reduce Immich load.

## Environment configuration

| Name | Purpose |
|---|---|
| ASPNETCORE_ENVIRONMENT | Production for deployment |
| Frame__Mode | Immich for real libraries; inspect source before using test/sample modes |
| Frame__DataDirectory | /data in the supplied container |
| Frame__AdminToken | Initial strong admin bootstrap key; persisted rotation supersedes it |
| Frame__ImmichUrl | Base URL of the existing Immich server |
| Frame__AllowImmichHttp | Explicit true for a trusted local HTTP Immich endpoint |
| Frame__ImmichApiKey | Restricted initial/default source key |
| Frame__DeviceProxyHeaderName | Configurable edge/device header, e.g. x-immich-client |
| Frame__DeviceProxyHeaderValue | Separate random frame edge secret |
| FRAME_LAN_IP | Compose interpolation only; optional LAN bind address |

Production startup rejects missing/unsafe authentication configuration. Private .env is ignored;
the example includes placeholders only. Additional source keys live in private persisted state.
Bootstrap configuration is not an instruction to overwrite existing state after restart.

## API orientation

Read controller/Program.cs and models for exact JSON contracts. `/api/admin/*` requires the
administrator bearer key. Routes cover health, sources, frame CRUD/settings/assignments,
enrollment-code generation, device-token rotation, releases and administrator-key replacement.
`/api/enroll` requires a valid one-use code plus the configured device edge header. Device routes
require their current bearer token and configured header. Device endpoints serve manifest/sync,
photo bytes, heartbeat, hidden-state synchronization and assigned update metadata/bytes.
Never use an administrator key as the frame token or an Immich key as either credential.

JSON request size is limited (64 KiB except the APK release route); release uploads are64 MiB
maximum. Current validation limits are100 frames,100 sources,200 album IDs and1,000 direct-photo
IDs per frame, and cache target1–1,000. All limits are separate; a library can contain many more
assets than the cached count. Invalid/oversized lists return a validation error rather than being
silently truncated. See the controller tests for inclusive boundary examples.

## Threat and operational boundaries

Cloudflare must enforce the header on the **whole public hostname** if the admin/static page
should be blocked too. The controller itself adds independent admin/device authentication.
LAN admin routes do not require the device edge header, but device/enrollment routes still do.
No TLS validation bypass, network ADB, generic remote command executor or device-wide admin
credential is implemented. The old rooted Android firmware is a residual appliance risk.

Logs are capped at the Docker layer. Persistent state and backup archives contain private keys
and photo references, so do not upload them with source or Releases. Controller backup is separate
from Immich backup and Android signing-key backup. Source changes and token rotation cannot erase
a frame's disconnected storage immediately. Treat photos already cached offline accordingly.
