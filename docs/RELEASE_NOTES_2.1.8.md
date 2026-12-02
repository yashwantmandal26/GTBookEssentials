# GTBOOK Essentials 2.1.8

19 November 2026. Adds an offline, searchable App guide under Device & help.

- Separate Device information and App guide tabs keep the hardware report and help easy to find.
- 55 topics explain shortcuts, buttons, power-mode behaviour, cooling, keyboard/rear lighting, all 15 Extra animations, GPU requests, USB charging, tray/startup, screenshots, preferences, updates and troubleshooting.
- Each topic explains where to find the control, how to use it, what changes and any relevant limitation.
- Six categories, search across all topics, Previous/Next paging and clear empty states support quick lookup without one long wall of text. Search and the selected tab are preserved when navigating away and back.
- Cards reflow into one or two columns and use the app's light/dark palette. Compact windows retain page scrolling.
- The guide makes clear that physical laptop mode-button hold for Turbo is not supported. The existing on-screen Turbo button and on-screen Performance hold are different controls.

143 software tests pass, including guide search, pagination, mode/animation coverage, compact and wide layouts, both themes and retention of the device-information view. Browsing the guide does not send hardware commands.

This release retains the 2.1.7 brightness and on-screen Turbo fixes and the earlier animation-continuity changes. Native device controls remain limited to INFINIX GL613 / BIOS 1.00. The app is unsigned; see [validation](VALIDATION.md).
