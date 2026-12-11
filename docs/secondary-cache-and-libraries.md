# Secondary cache and library slideshow overrides

Prepared for app 0.12.0/build42 and manager 0.12.0. Upgrade the manager before approving this APK. Publication, manager deployment and network-dependent acceptance are pending until this chat's command network access is restored. No APK has been approved or installed by the agent.

## Secondary photo cache

The configured primary cache remains the stable offline selection. The secondary cache automatically retains verified photo previews fetched during online playback outside that primary selection. It does not crawl/download every assigned album, expand the primary offline sample, prioritize cached photos in shuffle or add an adjustable size setting.

For each authenticated online selection, the frame checks the current primary/playback file, then the secondary copy for the same collection, cache generation, photo ID and media revision, then downloads if neither is usable. A secondary hit is copied into the existing bounded current/next playback window and validated before display. Fit/Fill/alignment changes reuse the same image bytes. A changed revision downloads anew. A corrupt secondary image is discarded so a later attempt can fetch a valid copy. The secondary cache survives app/device restart.

Secondary growth uses spare storage while keeping **1 GiB free**, plus a bounded **12–24 MiB working allowance** for primary-cache/download operations. The existing primary byte/count limits remain separate. A large configured primary limit does not reserve the entire unused limit against secondary growth. All app photo writes use the existing writer gate/free-space checks; the app cannot prevent unrelated applications or the OS from consuming storage.

When there is insufficient room for another secondary copy, existing copies remain reusable and new uncached photos still stream through the normal playback window. There is no normal FIFO/LRU rotation at capacity. Secondary files may nevertheless be reclaimed to preserve the free-space/primary working reserve, or removed for hide/revocation/revision changes and cache clearing. The full status means uncached photos need network traffic, not that every displayed photo is downloaded again.

The device Storage screen and management storage card retain their existing Photos/Other/Free colors and add a blue secondary-cache segment, bytes, photo count and capacity status. A full-cache notice explains the bandwidth consequence. Management reports the last device sample; old/offline clients are not live measurements. Primary byte accounting still includes its current/next, replacement staging and existing preview overhead; secondary bytes are separate and not added to the bounded primary photo count.

**Clear cache clears both caches**, preserving login, settings and sharing. The primary sample downloads again from the controller; the secondary cache warms as future online photos are encountered. Cache-collection or generation changes clear old secondary copies. Hidden IDs are removed locally. While connected, up to48 distinct secondary photo IDs are revalidated per minute using the authenticated manifest response; unavailable/unshared/changed revisions are removed in rotating batches. A secondary file alone never authorizes playback: each online selection still requires current server authorization. Secondary files do not become an independent offline library/catalog.

## Per-library overrides

Each frame has a source-ID-keyed `settings.libraryOverrides` map. Existing frames start with an empty map, so all settings inherit. The controls are beside each library checkbox in Frame settings on the manager, and on the physical frame under Slideshow configuration → Libraries:

| Setting | Choices |
|---|---|
| Photo Order | Default, Shuffle, Chronological |
| Image Alignment | Default, Top, Bottom |
| Photo Fit | Default, Fit, Fill |

Default follows the current primary slideshow value, including later edits. An explicit order replaces the primary mode for that library: for example, a Chronological library can include older assigned photos when the main order is Today. A library left at Default still follows Today/On This Day and its date rules. Overrides never grant access to unshared photos or enable a locally disabled source. Library rotation and the at-least-one-enabled-library safeguard remain active.

When effective orders differ, online playback interleaves eligible libraries weighted by their photo counts and maintains independent source cursors. Each source advances in its own chronological/shuffle order. Matching source cursors survive changes to another source's date-sensitive window; collection, assignment/order changes and the established calendar-library rotation can invalidate them. Offline fallback applies each source's effective settings to the available primary/playback files, without scanning the secondary cache into a new offline pool. Mixed per-library order is distinct from a single global chronological ordering.

Fit/Fill and Top/Bottom are applied per displayed photo. Existing face-aware framing can adjust a Fill crop or fall back to Fit to protect an uncontainable face group. Temporary pinch/drag gestures remain available. Override changes do not resample the primary cache. Album assignment saves do not overwrite overrides. The manager uses Save slideshow overrides; source attachment has its existing separate save/confirmation. Newly attached libraries must be saved before their override controls become available.

The app uses the durable shared-settings outbox. Offline edits remain local until synchronization; the existing newer-server-wins policy applies to the whole override-map field on a concurrent same-field conflict. Per-frame maps keep Mom's and Dad's preferences independent. The authenticated playback request accepts only an attached source ID; selection still applies sharing, hidden, enabled-source and date/rotation restrictions.

## Validation checkpoint

Local checks passed: 64 admin unit tests; production admin build; all native policy suites; production-backed cache host suites, including21 new secondary reuse/restart/revision/corruption/reserve/full/clear assertions and31 library inheritance/source-cursor/readiness assertions;15 controller library-order/inheritance/scope/persistence assertions and9 secondary telemetry/revalidation assertions; native APK compilation and original-signer verification.

All 35 isolated HTTP integration groups passed in the owner's normal Windows terminal, including typed override sync, source-specific selection, preservation across album changes, primary sample stability,48-ID secondary revalidation and coherent storage reports. The saved receipt matches the current controller DLL and integration-script SHA-256 values. The synthetic upstream emitted connection-reset traces from closed client connections; the run completed successfully. The separate manager deployed with a consistent pre-upgrade backup, healthy controller/Immich access, and preserved frame settings, sharing, release choices, private environment and six existing Immich/network containers.

The deployed browser UI was inspected: Default-inclusive selectors appear inside each source box; unattached-source controls are disabled; selecting order/alignment/fit preserves the library checkbox and enables only the override save; unsaved choices survive Refresh. Test drafts were discarded without changing the frame. Actual override endpoint saves/persistence are covered by the isolated API tests. New secondary storage presentation has host/unit coverage; its real-device telemetry and physical-frame acceptance remain pending owner approval/install. Host preview decoders are synthetic adapters, not real JPEG or power-cut tests. The curated public packages are scanned for known private credentials and broken local documentation links, and all76 APK core source hashes match the signed artifact.
