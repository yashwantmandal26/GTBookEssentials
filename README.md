<div align="center">
  <img src="assets/gtbook-essentials-256.png" width="76" alt="GTBOOK Essentials icon">

  <h1>GTBOOK Essentials</h1>
  <p>An offline Windows control center for the Infinix GTBook.</p>
  <p><a href="https://github.com/yashwantmandal26/GTBookEssentials/releases/latest"><strong>Download the latest installer</strong></a> · <a href="https://github.com/yashwantmandal26/GTBookEssentials/issues">Report an issue</a></p>
</div>

## Major features

- **Performance and cooling** — Switch between Quiet, Balanced, Performance, and Turbo. See live temperatures, fan speeds, battery, memory, and storage from the Overview.
- **Keyboard and rear lighting** — Customize four RGB keyboard zones, run Screen Sync, or set an independent effect for the rear light bar. **Fn+F3** toggles the keyboard light and **Fn+Space** toggles the rear light bar.
- **Laptop controls** — Adjust screen brightness with F1/F2 and see the level in a compact popup. Manage GPU mode, USB charging, and Windows startup from the app.
- **Device information** — Check battery health and hardware details, export diagnostics, and find shortcuts in the searchable offline guide.

## Screenshots

Select any screenshot to view it at full size.

<table>
  <tr>
    <td width="50%"><strong>Overview</strong><br><a href="docs/images/overview.png"><img src="docs/images/overview.png" width="100%" alt="Overview showing performance modes, cooling controls, and live system readings"></a></td>
    <td width="50%"><strong>Keyboard lighting</strong><br><a href="docs/images/lighting.png"><img src="docs/images/lighting.png" width="100%" alt="Keyboard lighting page with Screen Sync Full selected and a four-zone preview"></a></td>
  </tr>
  <tr>
    <td width="50%"><strong>Settings</strong><br><a href="docs/images/settings.png"><img src="docs/images/settings.png" width="100%" alt="Settings for startup, laptop shortcuts, cooling, USB charging, and updates"></a></td>
    <td width="50%"><strong>Device &amp; help</strong><br><a href="docs/images/device.png"><img src="docs/images/device.png" width="100%" alt="Device information page with battery health, device hardware, and firmware details"></a></td>
  </tr>
</table>

## Install

Download and run **GTBOOK-Essentials-Setup.exe** from Releases. Approve the Windows administrator prompt, then open **GTBOOK Essentials** from Start. It starts in the tray at future sign-ins.

Supported native controls require **Infinix GL613 with BIOS 1.00**, Windows 10/11 x64, .NET Framework 4.8, and a working ACPI/WMI interface. GPU mode changes take effect after a restart. [Driver support](docs/DRIVER_SUPPORT.md) · [Hardware validation](docs/VALIDATION.md)

## Build from source

Run `.\tests\run.ps1` to test or `.\Build-Release.ps1` to package the installer and ZIPs in `out/`.
