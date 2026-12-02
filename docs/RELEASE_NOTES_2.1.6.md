# GTBOOK Essentials 2.1.6

Prepared locally on 16 November 2026. This update stabilizes the existing controls and preserves the reviewed GL613 / BIOS 1.00 hardware boundary.

## Functional fixes

- Commands queued before sleep or exit are rejected before reaching hardware. Sensor responses from an earlier session cannot overwrite current readings. Resume replaces cancelled initialization immediately, including while the old connection is waiting to retry.
- Turbo records the exact Windows power plan it activates, including fallback plans. Separately selected High Performance, Ultimate Performance, and custom plans survive notifications, startup reconciliation, and Turbo exit. Failed reads or restoration retain recovery metadata for a later retry. A plan is never activated unless its recovery metadata was saved first.
- Quiet-mode preference changes use the same ordered power-policy queue as mode changes, preventing a delayed preference operation from overwriting a newer mode.
- Enabling Keep keyboard awake and applying during a running animation now arms the worker's watchdog command. The worker retains its existing duplicate-write protection.
- Successfully starting rear music sync saves its enabled power preference, so an earlier Turn off no longer prevents restoration on the next startup. Zero-brightness presets still persist Off. Corrupt boolean settings can recover from their atomic-save backups.
- The updater rejects malformed tags and handles long numeric prerelease identifiers without integer overflow. Empty checksum prefixes fail validation without an indexing error.
- Release archives derive their version from the application's informational version and include the local help documents and README images. Prerelease tag suffixes remain present in package names and are classified consistently by CI.

## Validation and installation

Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run.ps1` for software regression checks and `powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Release.ps1` to test and package the release. Outputs are `out/GTBOOK-Essentials-Setup.exe`, versioned binary/source ZIPs, and adjacent SHA-256 checksum files. The setup supports `--check-only` for a preflight that does not install or change drivers.

Install using Setup or extract the binary ZIP and run Install.bat. Existing user preferences remain in `%LocalAppData%\GTBookStable`. This build has not been published by preparing the local package.

## Remaining device checks

The app and installer are unsigned. Automated checks simulate hardware; they do not prove physical light behavior across sleep/reboot, actual GPU routing after a restart, or USB charging after shutdown. See [validation](VALIDATION.md) for the remaining checks. Native writes remain limited to INFINIX GL613, BIOS 1.00.
