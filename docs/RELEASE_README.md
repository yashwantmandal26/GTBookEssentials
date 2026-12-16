<div align="center">
<img src="assets/gtbook-essentials-256.png" width="76" alt="GTBOOK Essentials icon">

# GTBOOK Essentials

A small, offline control center for your Infinix GTBook.

**Version 2.1.15** adds mode controls to **Settings → Performance, cooling & tools** and short hover descriptions for Balanced, Performance, and Turbo in both Settings and Overview.

Built and maintained by [Yashwant Mandal](https://github.com/yashwantmandal26).

**[Published downloads](https://github.com/yashwantmandal26/GTBookEssentials/releases)** · [Report an issue](https://github.com/yashwantmandal26/GTBookEssentials/issues)
</div>

## Install in 3 steps

1. Download **GTBOOK-Essentials-Setup.exe** above.
2. Double-click it and approve Windows administrator consent using your normal Windows account. Setup checks device support and guides recovery if needed.
3. Open **GTBOOK Essentials** from Start. Future Windows sign-ins start it automatically in the tray.

No Python, Node or separate .NET SDK needed. A ZIP + `Install.bat` alternative is available in Releases. Run a newer Setup.exe to update. Uninstall through **Settings → Apps**.

**Requirements:** Windows 10/11 x64, .NET Framework 4.8 and working Windows ACPI/WMI support. Reviewed hardware: **INFINIX GL613, BIOS 1.00**. Other models/BIOS versions keep native writes disabled; support is not universal across GTBooks. The original Control Center app is not required. Setup checks the firmware interface and attempts safe device rediscovery when it is missing. See [fresh Windows / driver recovery](docs/DRIVER_SUPPORT.md) if controls remain unavailable.

## What it does

- Searchable **Device & help → App guide** explains shortcuts, buttons, power-mode tradeoffs and recovery steps, with 55 offline topics.
- Light and dark themes with a one-click animated switch below the logo. Raised buttons, shaded edges and layered cards add depth; the chosen theme is remembered.
- Rear-bar controls with larger Apply/Off buttons, explicit preview/status badges, two-colour native effects and acknowledged music startup.
- Quiet / Balanced / Performance / Turbo, automatic cooling / full fans, temperatures and system readings. Click **Turbo** to apply full fans and the GTBOOK Ultimate Performance power plan.
- Official RGB plus **15 four-zone animations**, direction, live previews and independent rear-bar lighting. New: Zoom Bloom, Meteor Shower, Starlight, Colour Cascade and Silk Flow.
- GPU firmware requests, USB charging, screenshots, Windows-key lock and device specifications.
- Window **X hides to tray**; tray **Exit** quits. Routine controls apply with one click.

| Key | Action |
|---|---|
| F1 / F2 | Screen brightness down / up |
| F3 tap | Keyboard brightness |
| F3 hold **0.8 s** | Next effect, once per hold; release to rearm |
| PrtScn | Full-screen PNG → Pictures → GTBOOK Essentials Screenshots |

**GPU changes require a Windows restart.** The app shows the request as pending until reboot; active MUX routing has not been independently verified. USB ON/OFF firmware read-back passed, but physical charging after shutdown still needs a port test. Official lighting uses less background energy than software animations. This is an unsigned community release; see [validation](docs/VALIDATION.md) for checks and remaining hardware tests.

## Screenshots

Original aspect ratios are preserved. Expand a screenshot for a closer look.

<table>
<tr><td><b>Overview</b><br><img src="docs/images/overview.png" width="100%" alt="Overview with power modes and live readings"></td><td><b>Keyboard lighting</b><br><img src="docs/images/lighting.png" width="100%" alt="Keyboard effects, colours and direction"></td></tr>
<tr><td><b>Settings</b><br><img src="docs/images/settings.png" width="100%" alt="GPU requests and settings"></td><td><b>Device & help</b><br><img src="docs/images/device.png" width="100%" alt="Device specifications"></td></tr>
</table>

**Wide lighting workspace**

![Keyboard and rear-bar lighting side by side](docs/images/lighting-wide.png)

## Build from source

```powershell
.\tests\run.ps1
.\Build-Release.ps1
```

Builds the app, one-file setup and ZIPs into `out/` with SHA-256 checksums, using Windows' built-in Framework compiler. No OEM binaries or personal settings are bundled. CI runs software checks without changing hardware.
