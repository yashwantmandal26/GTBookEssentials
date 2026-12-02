# Release validation

Build: 2.1.8. Hardware profile: INFINIX GL613 / BIOS 1.00.

## 2.1.8 App guide verification

19 November 2026: **143 software tests pass**. Device & help has separate Device information and App guide views. The guide includes 55 searchable topics across six categories, keyboard-accessible paging, every Extra animation, mode tradeoffs, tool instructions and recovery steps. Compact windows use a category dropdown. Search and category/pagination state are covered by functional tests; all categories are checked for clipped text at 760, 1080 and 1920 widths in both themes. Device information remains available and guide navigation preserves its cached search.

The guide explicitly distinguishes the on-screen Performance hold from the physical laptop mode button. Physical-button hold for Turbo is not supported in this build; it is not advertised as working. This release adds help content and does not implement a new physical-button gesture.

## 2.1.7 brightness and Turbo verification

19 November 2026: **140 software tests pass**. New regressions cover expired but still-visible brightness popups, passive mode notifications competing with brightness, Windows/OEM brightness event delivery, native mouse capture and click ordering, delayed hold timers, Space holds, Turbo command and refresh state, automatic-cooling exit, startup ownership, and propagation of partial firmware failures. No hardware was changed by these tests. Existing animation continuity fixes are retained.

Overview now has four explicit modes. Turbo can be selected directly or by holding Performance for 1.5 seconds. Failed full-fan confirmation remains a partial failure and cannot be announced as full Turbo success. See [release notes](RELEASE_NOTES_2.1.7.md).

## 2.1.6 software stability verification

Prepared on 16 November 2026. The regression suite covers queued commands across suspend/resume and exit, cancellation of initialization retries, stale telemetry rejection, exact Turbo power-plan ownership, failed restoration recovery, built-in plan overrides, live Keep Awake requests, rear music preferences, flag backup recovery, and malformed update versions. See [release notes](RELEASE_NOTES_2.1.6.md).

Software regression result: **131 passed, 0 failed**. Release-tool checks and optimized x64 application/setup compilation also pass. Tests did not change hardware or drivers.

The build is unsigned. Software tests use simulated transports and do not qualify physical firmware behavior. Remaining device checks below still apply; no GPU routing, shutdown charging, or sleep/wake lighting qualification is implied.

## RC18 rear-bar reliability and controls

- Rebuilt the rear card with 58-pixel action rows, a prominent orange Apply/Start music sync action, red-tinted Turn off, contextual Stop music and Check status. The effect and both colour controls share a responsive three-column layout; Colour 2 enables only for Loop/Cover and speed only for Breathing. Dark/light previews use a slim LED housing and readable OFF/ON/MUSIC/PREVIEW/UNKNOWN/STARTING badges.
- Editing previews the selected look. Verify the reported power stays Off until Turn on is clicked. While On, verify Apply changes sends the edited look. Turn off disables and verifies the rear power gate. Positive brightness has a minimum nonzero controller level within the existing 0–44 PWM range.
- Turn off uses the reviewed power gate directly and does not depend on opening the UART. Power changes use bounded repeated read-back. Native and music writers share rear ownership. Packet composition for Loop/Cover has one implementation; fragmented acknowledgements are accepted and missing/invalid acknowledgements fail.
- Music startup waits for a completed acknowledged frame rather than a delay. Power is verified first; startup failure/timeout cannot report active sync. The stream checks owner lifetime and stops if the app disappears. Replacing the rear effect or turning it off stops music first; unrelated keyboard, mode, fan and USB commands no longer stop it. Music preferences save after readiness. Stop music restores the acknowledged static colour while retaining any pending draft.
- 106 software checks pass, including packet palettes/brightness endpoints, fragmented/rejected acknowledgements, delayed/mismatched gate reads, music readiness/cancellation/owner exit/write failure, draft isolation and contextual control geometry at 860/1080/1920 widths. The existing keyboard, theme and release checks remain passing.
- Rear card renders were reviewed in both themes, including off state and all six effect previews. Physical appearance, native effect implementation and audio response of RC18 remain unverified on the device; tests simulate hardware responses and do not change LEDs. No claim of universal or bug-free operation follows from software checks.

See [rear-bar controls and validation](REAR_LIGHTING.md).

## RC17 animated light/dark themes

- Added a single-click Dark mode switch below the sidebar logo, also operable with Space or Enter. The palette and switch thumb animate together over 320 ms; repeated clicks reverse from the current intermediate palette. The timer stops at the endpoint and is disposed with the window.
- Dark mode uses charcoal/navy surfaces, bright text, warm orange selection accents, inset switch tracks, bevel highlights and deeper raised-button/card shadows. Light mode remains available. Keyboard colour swatches retain their actual colours and independent text contrast. Appearance changes send no hardware commands.
- Existing pages, detached cached pages, open windows and new controls share the palette. Theme preference writes are queued in click order off the UI thread and restored on normal startup. Preview/test windows do not save the preference. Supported Windows versions receive a matching native title-bar appearance; native scrollbars and system dialogs retain their Windows styling.
- 100 software checks pass, including continuous transition reversal, stopped animation timers, cached-page recolouring, light restoration, swatch preservation and dark text separation. All four pages were rendered in both themes at compact and wide sizes; dark overview, lighting and settings renders were visually inspected.
- Reproduce layout previews with `tests/GTBook.Tests.exe --render out/theme-light` and `tests/GTBook.Tests.exe --render-dark out/theme-dark` after compiling the test runner. These previews do not change hardware.

## RC16 vivid four-zone animations

- Refined all ten existing Extra animations with layered waves, richer ember/tide palettes, more visible light-and-shadow depth, smoother palette stops and longer comet trails. Added Zoom Bloom, Meteor Shower, Starlight, Colour Cascade and Silk Flow; all five support the two chosen colours.
- Every pattern retains a seamless six-second base loop, bounded speed and exact directional mirroring where applicable. Zoom Bloom, Magnetic Slingshot and Starlight show their actual motion instead of offering a misleading left/right setting. Palette effects continue to respect identical colours and intentional neutral colours.
- The keyboard preview uses the same frame colours as HID output, with a charcoal keyboard bed and subtle zone glow. Its visible refresh now matches the existing 67 ms hardware schedule; hidden previews still stop. Hardware commands, HID packet format, stream frequency, ownership guards and live transitions are unchanged.
- 98 software checks pass, including distinct patterns, zoom expansion/return symmetry, staggered twinkle peaks, custom palettes, loop closure at all speeds, saturation, direction, preview/packet agreement, checksums, stop/failure handling and live transitions. Maximum measured channel change at speed 9 and 67 ms is 87/255, below the existing 105/255 continuity limit.
- Brand research and the four-zone adaptations are documented in [LIGHTING_EFFECTS.md](LIGHTING_EFFECTS.md). These are original software-rendered patterns inspired by documented effect families, not OEM implementations.
- Physical LED appearance and long-session resource use of RC16 still require on-device observation. Software tests and layout renders do not validate physical appearance.

## RC15 refined brightness-card layout

- Brightness notices retain the compact 319 x 109 dimensions, with a softer white/orange surface, thin gradient edge, warm icon tile, left-aligned control label and right-aligned percentage. The label uses two short lines to avoid clipping at this width.
- A fixed, fitted percentage font is shared by 0-100% and Off, avoiding font-size jumps between values. Font fitting is cached by DPI/client size; no new animation timers are added.
- The slim gradient meter keeps the prior continuity behavior. No quotes or descriptive subtitles are added.
- 96 software checks pass. Geometry and text-fitting cases cover common DPI scales and 0%, 50%, 100% and Off.

## RC14 labelled compact brightness notices

- Restored explicit Screen brightness / Keyboard brightness labels above the main percentage/Off value, without quotes or level descriptions. Effect notices retain only their effect name.
- Reduced RC13 dimensions by approximately 20% to 319 x 109 logical pixels. Text, icons and graphics share a consistent 0.66424 scale.
- 95 local checks pass. Screen and keyboard notification renders were reviewed for label visibility and readable percentages. The brightness-meter continuity behavior is unchanged.

## RC13 primary-only notifications

- Removed secondary quotes, level/effect descriptions, category captions and mode-list text from routine notifications. Screen and keyboard brightness now show only the main percentage/Off value with their icon and meter; effect/mode notices retain their main name and graphics. Actionable error explanations remain.
- Another 5% reduction from RC12 gives a 399 x 136 logical-pixel popup with a consistent 0.8303 scale. Main text aligns with the icon; brightness-meter continuity remains unchanged.
- 94 local checks pass, including empty secondary copy for routine feedback, preserved error explanations, compact geometry and title fitting.

## RC12 smaller notices without Applying labels

- Removed Applying wording from pending mode/control/keyboard notices. Pending notices still avoid success/confirmation claims and selected mode highlights remain tied to hardware read-back.
- Reduced the RC11 popup a further 5% to 420 x 143 logical pixels, with a combined 0.874 font/geometry scale. The brightness-meter continuity fix is retained.
- 93 local software checks pass, including compact dimensions, title fitting and the absence of Applying wording in pending feedback.

## RC11 brightness-popup continuity

- User reported RC10 generally improved responsiveness, but its screen-brightness notification blinked. The user confirmed this was the popup rather than the physical display.
- RC10 pending brightness feedback had percent=-1, which replaced the visible meter with a footer on each press. RC11 preserves the confirmed meter during pending updates, extends the existing popup lifetime without restarting its animation, and changes the value only when Windows confirms it.
- The first pending screen-brightness message also reserves the meter layout, using an ellipsis until the first reading. Actual screen brightness control is unchanged.
- 93 local checks pass, including 30 successive pending updates preserving opacity, visibility and the confirmed percentage, followed by a confirmed update. Physical RC11 popup continuity remains pending.

## RC10 immediate feedback and warm device sessions

- User feedback found RC9 still felt delayed. RC10 addresses additional causes; it is not yet a measured high-load hardware improvement.
- Popups are 442 x 151 logical pixels (approximately 8% smaller in each dimension). Fonts, geometry and long-name fitting use the same 0.92 scale. Initial feedback opens fully readable rather than waiting for a UI-timer fade-in. Pending notices remain visible while work is running, and stale keyboard completions cannot replace feedback for a newer input.
- Input immediately shows an explicitly pending message. Mode selection/chime and success wording still require firmware acknowledgement.
- Native keyboard, performance, cooling and USB actions share a helper and WMI/HID resources for up to 15 idle seconds; failures discard device handles. Successful model identity is cached; failed discovery is retried on a later command.
- Performance/cooling read-back starts immediately after the write, retaining bounded retries if it has not latched. Mode helper starts and device enumeration are avoided on warm bursts.
- 92 local software checks pass, including compact layout, immediate/pending feedback semantics and first-read confirmation without a forced delay. Real sustained CPU-load keyboard/mode latency remains pending user validation.

## RC9 responsiveness and command reliability

- 89 software checks pass. A simulated blocked executor receives a 2,000-request burst and executes only its in-flight state plus the final desired state, without concurrent writes. Failures propagate and later requests can recover.
- Native keyboard bursts reuse a helper that exits after five idle seconds. A real-process simulated-device test proves process reuse, terminated-helper recovery and rejection of unrelated commands. This is not a measurement of physical HID latency.
- Background dashboard refresh does not take the UI command semaphore. Each logical telemetry read retains an atomic EC lease, while HID animation owns a separate keyboard lease. Slow telemetry therefore no longer blocks ordinary HID frames; power-gate changes still need EC access.
- Stale background snapshots are discarded if an interactive setting changed during the read. Long-running stream supervision uses dedicated tasks rather than occupying thread-pool workers. Conflict inspection runs off the frame loop; previews repaint at 10 Hz. Preference writes are awaited off the UI thread.
- Model/BIOS identity is cached within a helper process; firmware changes require restarting Windows and therefore a fresh process. Full hardware guards remain in force.
- Sustained high-CPU physical keyboard latency, battery impact and long-session reliability still require on-device testing. No real-time or zero-failure guarantee is made.

## RC8 device-support checks

- Reviewed laptop inspection identified Microsoft wmiacpi.inf for ACPI PNP0C14 devices and the WmiProv ACPIMethod schema. Original Control Center binaries are not required by Essentials; no proprietary OEM or Windows driver binaries were added.
- Setup verifies the expected interface GUID, method names and callable instance presence. Missing/unavailable interfaces get one bounded Windows device scan and recheck. Denied access, mismatched interfaces and unsupported profiles are not repaired blindly.
- Recovery tests cover healthy/no-op, recovery success, denied/mismatched/unsupported cases and failed scan. Tests do not modify drivers. Fresh-reset Windows hardware testing remains pending.
- See DRIVER_SUPPORT.md for Microsoft documentation and the official Carlcare driver portal. A repair attempt is not a promise that absent firmware support can be supplied by this installer.

## RC7 confirmation flow

- 85 checks pass. A shared confirmation policy makes performance modes, fan settings, lighting Apply/Off/Stop, USB charging, Windows-key lock and laptop-shortcut toggles direct actions. Inline lighting previews remain.
- GPU and Windows startup retain confirmation. GPU dialogs lead with a large orange RESTART REQUIRED heading; startup leads with START WITH WINDOWS: ON/OFF.
- The post-save GPU restart dialog uses the same highlighted design. Later is the default keyboard action, and no restart occurs during tests or installation.
- GPU confirmation was rendered and visually checked. Installed RC7 physical single-click flow remains pending.

## RC6 patterns, restart flow and tray lifecycle

- 84 checks pass, including exact four-zone directional mirroring, deterministic repeats, GPU pending-state boot identity and close-versus-exit policy.
- Fire and sunset now use the same explicit quarter-cycle zone spacing as the other travelling patterns. Direction is available on applicable Extra effects; preview, HID output, preferences and live transitions share the same field. Magnetic Slingshot remains symmetric.
- GPU settings appear first. A successful firmware request offers Restart now / later; the app retains the boot firmware setting and displays the new request as pending. Pending state survives restarting the app and clears only on a different Windows boot. Active MUX routing remains unmeasured.
- Automatic Extra-effect restoration suppresses its notifications. Window X hides silently without stopping lighting/shortcuts; tray Exit and installer exit signals request full cleanup. Windows shutdown is allowed to proceed.
- Physical RC6 direction, tray-close, silent cold-boot restoration and GPU activation after a user-triggered restart remain pending.

## RC5 lighting transitions, wide layout and USB charging

- 81 software checks pass. New checks cover the live update channel with matching acknowledgement, failure/timeout handling, phase-preserving brightness changes, retargeting, power-off after a completed fade, omitted redundant watchdog/static resets and USB retries.
- Running Extra effects change through a per-session memory channel in the same helper/HID connection. The current emitted frame blends over 200 ms; transition frames use a 33 ms schedule, then return to the 67 ms animation schedule. Off state waits up to one second or an update signal, skips identical packets and does not continuously transmit HID frames.
- EC lighting gates are written only when their state changes. Timeout-disable packets no longer carry RGB/brightness payload and are not reissued on each shortcut in the same active app session. Initial static-zone setup remains once when entering a fresh Extra connection, as required by the reviewed controller path.
- Wide/full-screen Lighting places keyboard and rear controls beside each other. The 1920-pixel wide layout and compact fallback passed geometry checks and DPI-aware visual rendering. Group headers open their effect list and use large chevrons; Four zones marks its extra zone settings.
- USB settings have dedicated ON/OFF controls and highlights based only on confirmed firmware values. The exact OEM EC/SMI write path is followed by bounded repeated firmware read-back. Optional installer -VerifyUsb checks both states and restores the original setting.
- RC5 installed successfully (2.0.0.14), with the installed EXE hash matching the packaged EXE. The user reported that the new layout/effect picker and F3 brightness/effect transitions are now good.
- On-device USB verification confirmed OFF and ON through the OEM firmware path, then restored the original OFF setting; report ok=true and original_restored=true. Real shutdown USB power remains pending a physical phone/port test. Firmware read-back does not measure the voltage/current of a shut-down USB port.

## RC4 feedback and device details

- Separate keyboard effect-name and brightness popups; large titles fit all ten Extra names at 100%, 125%, 150% and 200% scaling. Existing smooth update/position tests remain passing.
- F3 advances once after 800 ms and remains latched until release. Tap still changes brightness.
- Clean greeting without the cloud or OVERVIEW eyebrow; taller heading avoids clipped glyphs.
- Detailed device information loads in a read-only helper only on demand, cached for five minutes. Queries have bounded waits and partial failures leave the other sections available. Local inventory completed in 476 ms; no hardware settings changed.
- 72 desktop software checks pass. Physical RC4 F3/popup and installed-device-page checks remain pending.

## Completed baseline

- User physically confirmed fan/keyboard lighting, F1/F2, F3 tap/hold, performance button and chime, screenshot saving, popup smoothness/position and disabled slider-wheel adjustment.
- Original GPU methods were decoded from the supplied OEM assemblies: register C0, values 1=dGPU, 2=Hybrid, 3=iGPU. Requests now use bounded repeated read-back.
- Baseline existing UI process: 42.50 MiB private memory, 82.56 MiB working set, 46.875 ms CPU in a 20.10-second sample. This is one local sample, not a battery-life measurement or a guarantee for every machine.
- RC1 installed successfully to Program Files; the scheduled task points to the installed EXE and the original ControlCenter task is disabled. Measured launch: shortcuts ready at 303.2 ms, OEM hardware ready at 1183.8 ms after process start. This was a scheduled-task launch, not a cold-boot timing measurement.
- Live GPU request check: dGPU=1, Hybrid=2, iGPU=3 all confirmed; original raw value 1 restored and confirmed. Active routing after reboot remains unverified.
- Brightness burst check: first command 169.1 ms, reused-helper command 21.3 ms. Brightness restored to 50%; helper exited after the five-second idle timeout.
- Extra animation active, two app processes: 66.91 MiB total private bytes and 96.95 MiB summed working sets; 1015.625 ms CPU over 30.27 seconds (3.356% of one logical core). UI was visible; this is not a native-effects tray-idle or battery-life measurement, and summed working sets can include shared pages.
- RC2 corrects an observed transient hardware-lock collision during Extra animation and changes button background compositing. 64 desktop software checks pass; release-tooling checks cover parse/new-install/upgrade atomic writes and cleanup. RC2 still needs application and live visual verification.
- RC3 additionally clears every custom-button paint surface, uses an opaque bevel shadow, keeps orange selected fills during temporary disable, closes the verified OEM UI at administrator startup/open, and refreshes visible readings at 5s AC / 10s battery without stopping music. 69 desktop software checks and 68 headless checks pass. New tests exercise paint-only repaint, persistent orange fill, strict OEM identity matching, graceful/fallback shutdown ordering and polling policy.
- RC3 (file version 2.0.0.14) was installed and inspected live on 4 November 2026: black button leftovers were absent, Overview and Gaming remained orange-selected, and readings changed without a Refresh click (CPU 45→48°C, GPU 40→41°C, GPU fan 2000→1900 RPM). The user confirmed that opening Essentials automatically closed official Control Center.

## Release gates

| Check | Evidence / status |
|---|---|
| Software regression suite | 69 desktop checks and 68 headless checks passed; reports in the development workspace |
| Standalone ZIP and SHA-256 manifest | Generated by Build-Release.ps1; validate without the original OEM folder |
| Installer/upgrade/uninstall scripts | RC1 live install passed; startup task verified; atomic upgrade primitives passed; actual uninstall not executed |
| Three GPU request writes and restoration | Passed on RC1; `gpu-verification.json` confirms all three requests and original restoration |
| Post-reboot active iGPU/Hybrid/dGPU routing | Pending physical checks across the three modes; do not infer from EC read-back |
| Actual Windows reboot/sign-in startup | Pending reboot; scheduled-task start is a separate check |
| Final idle/burst resources | Burst and Extra-animation samples above; native-only tray-idle check pending |

Before each GPU reboot check, save work, select one mode, Apply, read the saved request, and restart manually. After sign-in confirm Essentials starts automatically, the request persists, display output works, and Windows/NVIDIA display diagnostics show the intended route. Record the result and restore the preferred mode when finished.

No claim of perfect operation on untested GTBook models/firmware or measured battery-life improvement is made by a passing software suite.
