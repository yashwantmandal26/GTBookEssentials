# GTBOOK Essentials 2.1.7

19 November 2026. Fixes intermittent brightness notifications and Turbo activation while retaining the previous stability and animation-continuity changes.

## Brightness notifications

- Each screen-brightness key press refreshes its notification immediately, including while another brightness change is pending.
- Expired popups recover full visibility even when Windows delayed their hide timer. Every notification reasserts its position above other windows without taking keyboard focus and appears on the foreground window's monitor.
- Passive performance-mode synchronization cannot replace a currently visible brightness notification. Explicit mode changes still show their own feedback.
- The app observes Windows display-brightness events as well as its F1/F2 hook, covering changes performed by OEM or Windows hotkeys. The observer runs off the UI thread, filters invalid/duplicate values, reconnects after event-stream failure, and ignores callbacks after shutdown.

## Turbo controls

- Overview has separate Quiet, Balanced, Performance and Turbo buttons. Holding Performance for 1.5 seconds also requests Turbo; Space supports the same hold.
- A dedicated button resolves each press once. Native Click, MouseUp and capture-loss ordering cannot turn a completed Turbo hold into Performance, and a delayed timer is resolved from the release time.
- Manual and automatic refreshes retain confirmed Turbo while firmware Performance and the full-fan override are active. Startup recognizes the app's existing owned Turbo Windows plan. Selecting automatic cooling exits Turbo and restores the normal Windows policy.
- Firmware partial failures propagate to the UI. Unconfirmed fan override is shown as Performance with an error, and pending feedback does not claim full fans before read-back.

## Checks and limits

140 software tests pass, including native Windows button messages and simulated firmware responses. The release includes a setup executable, binary/source ZIPs and SHA-256 files. Run Setup to update the installed app and keep its normal Windows startup registration.

Native controls remain limited to INFINIX GL613 / BIOS 1.00. The application is unsigned. Software tests do not qualify every physical firmware behavior or exclusive-fullscreen graphics configuration. See [validation](VALIDATION.md).
