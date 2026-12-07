# Controller source

The ASP.NET Core backend lives here. Start with [architecture and configuration](../docs/architecture.md),
[deployment and backups](../docs/deployment.md), and [development/tests](../docs/development.md).
Program.cs defines HTTP routes; Models.cs defines validated state/contracts; StateStore.cs
owns atomic persistence; SourceLibraries/PhotoLibrary provide read-only Immich access;
AdministratorAccess implements durable key replacement; cache/focus/hidden policies are tested separately.

Immich access uses GET and the read-only metadata-search POST. No library mutations are performed.
All source accounts use the same configured Immich URL and upstream headers. Optional environment
configuration `Frame__ImmichHeaders__x-immich-client` supplies a header if the controller itself
uses an external Immich endpoint. It is separate from the inbound frame edge-header setting.
State stores hashes of frame tokens/enrollment codes. Additional source API keys are recoverable
by the service and stored privately with restrictive Unix state-file permissions.

Schema3 migrates schemas1/2. Back up state and APK files first; older binaries require their matching older state backup. Attach multiple sources per frame; retained sources preserve choices and removed sources lose only their assignments. Explicitly saved default-source keys override bootstrap environment keys across restart. Read the multiple-library guide before migration or rollback.

Lost admin key recovery is a host-owner operation: stop only this controller, privately back up
state and .env, set a new bootstrap key, and remove only the top-level `administrator` override
from the stopped state file. Validate remaining JSON and preserve all frames/sources/releases.
Start only this project and sign in with the new bootstrap key. Do not use this reset while
another controller process can write the file. There is no public password-reset endpoint.
