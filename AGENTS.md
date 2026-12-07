# Operator and AI orientation

Read README.md and its linked guides before changing this repository. This is one of four
repositories for a small family photo-frame pilot; start at
https://github.com/klownicle/family-frame-setup for the complete dependency order.

This snapshot was separated from monorepo commit `b30517a` on 2026-12-07. Core application
sources preserve that snapshot. Standalone build paths and generic deployment examples
are maintained here. Do not infer that a historical test authorizes a new live operation.

Keep credentials, SSH keys, signing material, API keys, downloaded photos, frame firmware,
raw ADB captures, runtime state, .env and local/ outside Git and release archives. Use
placeholders in examples. Preserve package IDs and the original signer for updates.
Do not touch an existing Immich Compose project, database or storage. The controller uses
read-only Immich APIs. Do not enable network ADB, disable TLS validation, change firmware
partitions or disable Frameo as a shortcut. Hardware-specific root controls must fail closed
on an unrecognized device. Preserve the launcher fallback and VPN lockdown.

Build/test using the repository instructions. Report what actually ran and distinguish
host tests, device observations and unverified assumptions. A warm reboot is not a power-cut
or firmware-restore test. Package only allowlisted source and verified latest artifacts.
