<div align="center">
  <img src="assets/gtbook-essentials-256.png" width="76" alt="GTBOOK Essentials icon">

  <h1>GTBOOK Essentials</h1>
  <p>An offline Windows control center for the Infinix GTBook.</p>
  <p><a href="https://github.com/yashwantmandal26/GTBookEssentials/releases/latest"><strong>Download the latest installer</strong></a> · <a href="https://github.com/yashwantmandal26/GTBookEssentials/issues">Report an issue</a></p>
  <p>Built and maintained by <a href="https://github.com/yashwantmandal26">Yashwant Mandal</a>.</p>
</div>

Manage performance, cooling, RGB lighting, and device settings from a single app. Essentials can stay in the Windows tray to keep shortcuts and software lighting available while the main window is closed.

## Screenshots

Select any screenshot to view it at full size. The app previews use sample device readings.

<table>
  <tr>
    <td width="50%"><strong>Keyboard lighting</strong><br><a href="docs/images/lighting.png"><img src="docs/images/lighting.png" width="100%" alt="Keyboard lighting showing Screen Sync Zones and Keep keyboard awake enabled"></a></td>
    <td width="50%"><strong>Overview</strong><br><a href="docs/images/overview.png"><img src="docs/images/overview.png" width="100%" alt="Overview showing performance modes, cooling controls, and sample system readings"></a></td>
  </tr>
  <tr>
    <td width="50%"><strong>Settings</strong><br><a href="docs/images/settings.png"><img src="docs/images/settings.png" width="100%" alt="Settings for startup, laptop shortcuts, cooling, USB charging, and updates"></a></td>
    <td width="50%"><strong>Device &amp; help</strong><br><a href="docs/images/device.png"><img src="docs/images/device.png" width="100%" alt="Device information page with battery health, device hardware, and firmware details"></a></td>
  </tr>
  <tr>
    <td width="50%"><strong>About</strong><br><a href="docs/images/about.png"><img src="docs/images/about.png" width="100%" alt="About tab showing the installed version, developer Yashwant Mandal, and support links"></a></td>
    <td width="50%"><strong>Wide lighting workspace</strong><br><a href="docs/images/lighting-wide.png"><img src="docs/images/lighting-wide.png" width="100%" alt="Keyboard and rear light bar controls side by side"></a></td>
  </tr>
  <tr>
    <td width="50%"><strong>GPU mode selector</strong><br><a href="docs/images/gpu-mode-menu.png"><img src="docs/images/gpu-mode-menu.png" width="255" alt="Rounded GPU mode menu with dGPU only, Hybrid and iGPU only"></a></td>
    <td width="50%"><strong>GPU restart confirmation</strong><br><a href="docs/images/gpu-restart.png"><img src="docs/images/gpu-restart.png" width="100%" alt="GPU restart dialog comparing the current and selected modes with Cancel and Restart buttons"></a></td>
  </tr>
</table>

## Install

1. Download **GTBOOK-Essentials-Setup.exe** from [GitHub Releases](https://github.com/yashwantmandal26/GTBookEssentials/releases/latest).
2. Run Setup and approve the Windows administrator prompt. Setup checks that the firmware interface is available.
3. Open **GTBOOK Essentials** from Start. With **Start GTBook with Windows** enabled, it opens in the tray when you sign in.

To update, use **Settings → App updates** or run a newer installer from Releases. To uninstall, use **Windows Settings → Apps**. Routine controls and the in-app guide work offline.

## Performance and cooling

Switch modes from **Overview** or **Settings → Performance, cooling & tools**. Hover over **Balanced** (the laptop’s Medium mode), **Performance**, or **Turbo** for a short description. **Overview** also shows temperatures, fan speeds, battery charge, memory, and storage.

| Mode | What it does |
| --- | --- |
| **Quiet** | Uses the quiet firmware profile. You can also enable Windows Energy saver with this mode. |
| **Balanced** | Adapts power to the workload and lets the laptop manage fan speeds automatically. |
| **Performance** | Selects the laptop’s higher-performance profile and Windows performance preference. |
| **Turbo** | Runs the fans at full speed and applies the GTBOOK Ultimate Performance power plan. |

Click **Turbo** in the app to activate it. Switching from Turbo to another mode restores automatic cooling and the previous Windows power plan. **Fan Max** runs the fans at full speed on its own.

## RGB lighting

### Keyboard

In **Lighting → Keyboard zone**, choose an **Official** controller effect, customize four RGB zones, or choose an **Extra** effect. Extra includes 15 software animations and two Screen Sync modes. **Screen Sync Full** uses the primary display’s dominant hue across the keyboard. **Screen Sync Zones** maps the dominant hue in each of four display sections to its keyboard zone. Both use saturated colours for colourful content and white for neutral content. Dark neutral content caps brightness at 10%, and white content uses the selected brightness.

Keep Essentials running for Extra effects. **Stop animation** holds the last frame. Set brightness to **0%** or press **Fn+F3** to turn the keyboard lighting off.

### Rear light bar

In **Lighting → Rear light bar**, choose **Always On**, **Breath**, **Music** (Rhythm or Beat), **Game** (Loop or Cover), or **Default**. Edits apply while the bar is on. While it is off, pick a look and select **On**. Essentials highlights the confirmed **On** or **Off** state automatically. **Fn+Space** toggles the bar and restores the last applied preset.

Rhythm and Beat follow the default Windows playback output. You can choose whether music sync resumes after sign-in. If you switch audio outputs, restart music sync so it follows the new device. [Rear light bar guide](docs/REAR_LIGHTING.md)

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| **F1 / F2** | Lower or raise screen brightness by 10%. A compact popup shows the current level. |
| **F3 tap** | Cycle keyboard brightness through 100%, 50%, 20%, and Off. |
| **F3 hold for 0.8 seconds** | Advance to the next keyboard effect. Release before holding again. |
| **Fn+F3** | Toggle the keyboard light. Turning it on restores the previous brightness. |
| **Fn+Space** | Toggle the rear light bar and restore its saved preset when turning it on. |
| **PrtScn** | Save a desktop PNG under **Pictures → GTBOOK Essentials Screenshots**. |

Manage F1–F3 and screenshot interception in **Settings → Laptop shortcut keys**. Use the tray menu’s **Exit** command to quit Essentials and release its shortcuts.

## Device settings and diagnostics

- **GPU mode** — Choose **iGPU only**, **Hybrid**, or **dGPU only** from the sidebar. Select **Restart** to start the progress bar. **Cancel** keeps the current request. Essentials verifies the new firmware request before restarting Windows.
- **USB charging while off** — Choose the firmware charging setting in **Settings → Performance, cooling & tools**. If a device still receives power after shutdown, check the affected port after a full shutdown. [USB shutdown guide](docs/USB_SHUTDOWN.md)
- **Device & help** — Review battery health, firmware, CPU, memory, graphics, and storage. Use **Save diagnostics** to export a local report, or open **App guide** to search for a control or shortcut.
- **About** — See the installed version, meet the developer, or open the issue tracker from **Device & help → About**.

## Hardware support

The reviewed hardware profile is **Infinix GL613 with BIOS 1.00**. Essentials requires **Windows 10 or 11 x64**, **.NET Framework 4.8**, and a working **ACPI/WMI** firmware interface for native controls. Other hardware profiles have native writes disabled.

Use one hardware control app at a time. If controls are unavailable, check the model and BIOS in **Device & help** and run Setup’s device-support check. [Driver recovery](docs/DRIVER_SUPPORT.md) · [Hardware validation](docs/VALIDATION.md)

## Build from source

Run `.\tests\run.ps1` to test or `.\Build-Release.ps1` to package the installer and ZIPs in `out/`.
