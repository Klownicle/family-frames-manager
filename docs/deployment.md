# Deploy on Ubuntu without changing Immich

Prerequisites: Docker Engine with Compose plugin, an independent directory and sufficient disk
space. These instructions create **only** the `family-frames` Compose project. Do not run them
inside Immich's existing project, alter its database, mount its photo storage or stop its containers.

1. Clone/extract this repository into its own directory. Copy `deployment/.env.example` to
   `deployment/.env`, set ownership to the deploying account and `chmod 600 deployment/.env`.
2. Generate distinct strong random secrets for `Frame__AdminToken` (at least 32 characters) and
   `Frame__DeviceProxyHeaderValue`. Save them privately, not in shell history/screenshots/Git.
3. Set the local Immich base URL and restricted API key belonging to the intended source user.
   Required: album.read, asset.read, asset.view. Optional face.read enables anonymous face-aware
   crop hints. No write/album-create/admin permission is needed. Keep `AllowImmichHttp=true`
   only for a trusted internal HTTP Immich endpoint. The controller URL is separate from Immich's URL.
4. Set `FRAME_LAN_IP` to the VM's fixed address if trusted-LAN browser administration is desired.
5. Build and start **from this repository root**:

   ```sh
   docker compose --env-file deployment/.env -f deployment/compose.yaml -f deployment/compose.lan.yaml config --quiet
   docker compose --env-file deployment/.env -f deployment/compose.yaml -f deployment/compose.lan.yaml up -d --build
   docker compose --env-file deployment/.env -f deployment/compose.yaml -f deployment/compose.lan.yaml ps
   ```

   Omit the LAN override to bind only `127.0.0.1:8095`. With the override, loopback and the chosen
   LAN IP both bind port8095 to container8080; [Compose keeps distinct port bindings when their IP differs](https://docs.docker.com/reference/compose-file/merge/). Do not bind it to every WAN-facing interface.
   Avoid printing full rendered Compose configuration: it contains expanded secrets.
6. Open `http://<LAN-IP>:8095`, sign in with the administrator access key and verify source status.
   Create separate frame records, assign source/albums/photos, generate one-use setup codes and
   enroll the physical apps. See administration.md. This is not an Immich username/password login.
7. Configure the Cloudflare route and whole-host header rule using cloudflare.md. Check missing
   header403 and missing frame credential401 externally before trusting the public service.

The Dockerfile pins Node24, .NET SDK10 and ASP.NET10 base-image digests for this snapshot;
refresh those deliberately and rebuild for future security updates. The container runs as
the .NET non-root application UID, read-only root filesystem, capped CPU/RAM/PIDs, tmpfs /tmp,
dropped capabilities and no-new-privileges. A named volume stores controller state/releases.
Application logs rotate at10 MiB Ã—3. These are pilot resource limits, not a measured large-fleet SLA.

## Updates

Back up first. Pull the intended manager release, keep the existing private .env and named
volume, then repeat the same Compose build/up command with the same project name. Check health,
frame count, assignments, source access, release files and existing device credentials afterward.
The frontend is built into the backend image and served from the same origin; static UI files
alone are not a functioning manager. Never use `down -v` for an ordinary update.

## Consistent private backup / restore

Keep backups outside Git and protect them like API keys: state contains source credentials,
frame secrets/hashes, admin-key state, assignments and preferences. Also save the private .env.
The safest simple backup pauses **only this controller** using the same Compose file arguments,
then copies `/data` from its stopped container (`docker compose ... cp controller:/data <private-backup-dir>`),
and starts it again. Confirm your Compose version supports stopped-container cp before stopping;
otherwise use a preplanned read-only volume backup. Retain state.json, release files and their hashes
together. Do not copy only the JSON while a release upload is in progress. Record project/volume
names and backup hashes privately. Separately back up both APK signing keys on the development PC.

For restoration, stop only the controller, restore the matching complete data directory into its
same named volume with ownership writable by the image's APP_UID, restore the private environment,
then start and verify. Do not overwrite Immich volumes. An old snapshot can revive old frame tokens,
admin-key generations and assignments; evaluate key/token rotation after recovery. Full catastrophe
restore was not exercised in the pilot, so test your backup process on a separate isolated project.

## Schema migration and rollback

Current state schema4 migrates schemas1/2/3 and retains existing records. Back up state plus APK
files together before upgrading. Older binaries reject schema4; rollback needs the matching
pre-upgrade state and previous image, not an old image against the migrated data.
