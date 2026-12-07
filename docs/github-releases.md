# GitHub release mirroring and owner approval

The manager0.6.1 controller and administrator UI can mirror public GitHub releases into
its private persistent APK catalog. Frames continue to use their existing authenticated
controller update/download endpoints; they never require GitHub access or a GitHub token.
An Android0.5.1/code32 bootstrap adds persistent notices. Android0.6.0/code33 additionally
moves Check server certificate from About & controls to Connection for the approval test.

## Configure and publish

In Releases, save a public `owner/repository`, optionally enable automatic checking and
choose an interval of15–1440 minutes (default60). The interval controls scheduled checks
only. Check GitHub now stays available with automatic checks Off or unsaved schedule edits.
It uses the saved repository; save a different repository address before querying that source.
Manual/background checks share one worker; manual checks fetch fresh metadata immediately and never block
device update/download requests. Status shows last attempt, success and a bounded error.

Publish a normal stable GitHub Release with exactly one `release-manifest.json` and the
APK named by its artifact field. Drafts and prereleases are ignored. Required manifest:

```json
{"version":"0.6.0","versionCode":33,"artifact":"Family-Frame-0.6.0.apk",
 "sha256":"<64 lowercase hex characters>","bytes":123456,
 "package":"com.klownicle.familyframe"}
```

Use the real APK byte length/digest and increment Android versionCode for every different
APK. Release-manifest.json also records public signer/source provenance in our releases.
Never publish a keystore, signing password, runtime data, environment or private diagnostics.

The controller checks the most recent30 releases, retrieves manifests, selects up to the
retention count by versionCode, verifies declared asset size/SHA-256 (and GitHub digest when
available), and stages a bounded APK locally before committing its catalog record. APKs
are limited to64MiB, manifests256KiB and release-list JSON1MiB. A synchronization has a
three-minute deadline; only one runs at once. Immutable version collisions are rejected.
Fixed HTTPS GitHub/API and release CDN hosts are allowed; redirects to other hosts, HTTP,
embedded credentials and arbitrary server URLs are rejected before requests. No frame,
Immich or administrator credentials are sent to GitHub. Public repositories need no token.
GitHub errors/rate limits leave existing local APKs available. Corrupt local copies are
reported rather than silently trusted. Source changes during an import prevent its commit.

## Approve, offer and pin

Imported and manually uploaded releases start **Awaiting approval**. Review their version,
source and digest, then choose Approve release. Approval is durable and idempotent; it does
not install an app. Unapproved APKs remain downloadable by the authenticated administrator
but cannot be offered/downloaded through the frame update path, even when assigned directly.

Frames follow the highest-versionCode approved release by default. Existing assignments
are preserved as metadata on migration; following is the default until an administrator
explicitly pins an approved release through Send to a frame. A pin overrides the global
latest release. Choose Follow latest approved release to remove a pin. Actual APK installs
remain subject to each device's installed-version, package and signing-certificate checks;
pinning an older APK does not bypass Android's downgrade restrictions.

Retention defaults to latest5 catalog entries, adjustable1–100. Assigned copies and the
latest approved release are protected, so newer pending releases cannot evict the only
approved update. Protected copies can exceed the nominal limit. This retention affects
the controller's offline catalog; it does not delete GitHub releases. Revocation/rollback
of APKs already downloaded onto offline devices is not provided by this protocol.

## Persistent frame notice

With automatic startup checks enabled, the app asks the controller for fresh update metadata
on launch and roughly once a minute while connected. It also receives updates through normal
photo synchronization. A newer approved offer creates a top banner with Update and
**Do Not Update**. The banner has no timeout and never installs automatically. It is hidden
behind Settings and while sleeping, then remains available on the slideshow. Do Not Update
suppresses that version only for the current process session; a higher offered version prompts
again. Every cold app start or reboot checks again and offers the latest approved version
(or the explicitly pinned approved version). Turning startup checking Off suppresses automatic
notices; manual App updates checking/install remains available. Installed/current/older builds
are not offered for installation. Android's installer still requires user approval.

Devices installed before0.5.1 retain their old timed notice until updated; server changes
cannot change that old binary. The local bootstrap release installs the new notice behavior
before the separate certificate-button APK is published for the GitHub/owner-approval test.

## Migration and validation boundary

State schema4 migrates schemas1–3, retaining frames, identities, photos/settings, releases and
administrator credentials. Existing APK approvals are explicitly applied only on the owner's
server; a new deployment never approves imported software silently. Back up state and APKs
together. Rolling back to a schema3 binary requires the matching pre-upgrade state backup.
The existing Immich Compose project, database, storage and credentials are not modified.

Controller host tests cover integrity, pending/approved offers, pinning, persistence, redirect
rejection, manual-versus-scheduled checks, outages and retention. Isolated HTTP tests cover
approval authentication and the unchanged frame wire format. Native policy tests cover lasting
notices, explicit decisions, newer-version prompts and cold-launch behavior. Physical pilot
and public GitHub publication results are recorded separately; no automatic installer or
complete firmware recovery claim is made.
