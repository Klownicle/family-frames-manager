# Development, tests and release packaging

Requirements: .NET SDK10, Node24/npm, Python3 for isolated integration tests; Docker/Compose
for container deployment. Source directories retain the monorepo's relative admin/controller
layout, so production Docker build paths remain valid.

```sh
npm --prefix admin ci
npm --prefix admin run build
dotnet build controller/FamilyFrames.csproj
dotnet run --project controller/tests/PolicyTests.csproj
dotnet run --project controller/tests/FocusTests.csproj
dotnet run --project controller/tests/HiddenTests.csproj
dotnet run --project controller/tests/AssignmentTests.csproj
dotnet run --project controller/tests/AdministratorTests.csproj
dotnet run --project controller/tests/SharedSettingsTests.csproj
python controller/tests/integration.py --dotnet /absolute/path/to/dotnet
```

Inspect admin/tests for executable policy `.mjs` files and synthetic browser fixture builders.
Run `node --test admin/tests/admin-session.test.mjs admin/tests/assignment-limits.test.mjs
admin/tests/photo-drafts.test.mjs admin/tests/release-download.test.mjs admin/tests/storage.test.mjs`
as a single command. These are the current host policy suites (55 tests); include library-selections.test.mjs and settings-draft.test.mjs. Fixture
builders write ignored local/ bundles and must be served only on loopback with synthetic data.
Do not point tests at the production controller or use real credentials. The integration script
starts its own isolated fake Immich/controller and writes private transient receipts under local/.

`npm ci` uses the committed lockfile; do not replace it with an unpinned install when reproducing
the snapshot. The manager version0.6.1 is this packaged product release; it is distinct from
the backend assembly's default version and the Android app's version. Update Docker image tags,
VERSION and release metadata together for future manager versions.

The release archive contains the complete deployable source tree, Dockerfile, Compose examples,
tests and guides, without .env, runtime volume, dependencies, build outputs or keys. Build the
container from that source. GitHub also provides automatic tag source archives. There is no
separate prebuilt executable installer or claimed portable file:// admin app in this release.

Before publishing, run relevant tests/build, validate Compose without printing secrets, inspect
archive membership, compare source hashes, and scan recursively for known private credentials
and private-key markers. Keep APK signers and firmware backups separate. Release only verified
current files and SHA256SUMS; never bundle a live Docker volume or server environment.

Run GitHubReleaseTests.csproj, WeatherTests.csproj and LocationSearchTests.csproj. Admin has59 tests; `node --test admin/tests/*.test.mjs` discovers them. Schema4 rollback requires its matching previous state backup.

Run `dotnet run --project controller/tests/LibraryRotationTests.csproj` for the 0.9.0 calendar/source policy. Manager 0.9.0 is the current packaged release.

Run `dotnet run --project controller/tests/SleepSettingsTests.csproj` for duration/default/conflict checks. Manager 0.10.0 is the current packaged release.

Run `dotnet run --project controller/tests/DisplayControlsTests.csproj` for dimming/default/sync/telemetry/library checks. Manager0.11.0 is the current packaged release.

Manager0.11.1 adds `album-browsing.test.mjs` and `build-library-browse-fixture.mjs`. Run `node --test admin/tests/*.test.mjs` (63 tests). Serve the generated synthetic fixture on loopback to verify multi/single-library browsing and saved choices.





## Version0.12.0 checks

Run `dotnet run --project controller/tests/LibraryPlaybackTests.csproj` and `dotnet run --project controller/tests/SecondaryCacheTests.csproj` for typed overrides, source cursors, metadata bounds and storage telemetry. The isolated HTTP integration script covers these endpoints together with existing authentication, sharing and migrations. No real Immich database or frame is used by these host tests.
