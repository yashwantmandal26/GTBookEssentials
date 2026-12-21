# Rear light bar

The highlighted **On** or **Off** button shows the last confirmed power state. Essentials reads it when you open the rear controls and keeps it current while they are visible. Select **On** to use the chosen look or **Off** to stop the bar. Edits apply automatically while the bar is on. **Fn+Space** toggles the bar and restores the last applied preset. **Reset rear effects** restores the factory palette and selects **Default**.

| Effect | Controls | Operation |
|---|---|---|
| Always On / Breath | Colour and brightness | Native controller |
| Music · Rhythm / Beat | Colour and brightness | Default playback output's volume meter, streamed while Essentials is open |
| Game · Loop / Cover | Two colours, each with its own brightness | Native controller |
| Default | Uses the current performance mode | Native controller |

Music follows the default output selected when sync starts. After changing output devices, stop and restart music sync. The preview is a simulation and is not an audio measurement. Silence can leave the bar dark while the MUSIC badge indicates a live acknowledged stream.

**Off** stops music and disables the rear power gate, even when the UART is unavailable. **Stop music** ends streaming and restores a steady Colour 1 at the stream's brightness. The automatic power read confirms the gate state. The controller acknowledges effect writes separately.

The status badge distinguishes a draft preview, an acknowledged command/stream, a power-off read-back and an unknown state. The preview shows edits while the power status continues to show the device reading. Failed writes keep that last illustration visible while marking the hardware state unknown. Exact selected RGB values and their hex labels are retained across restarts. Use Settings → General & startup to choose whether an acknowledged music effect should resume automatically after sign-in; otherwise the saved music look starts as a static preview until you start sync.

## Shutdown, sign-in and resume

Essentials saves the rear power choice independently of the selected effect and colours. After a confirmed **Off**, it commits Off to the power journal before updating the preset. Older presets saved at zero brightness still restore Off. The editor offers a positive brightness for the next **On**. Only a successful user lighting command can replace that choice.

At sign-in with startup enabled, on manual launch and after wake, Essentials restores the saved choice independently of dashboard readiness. It checks Off immediately and again after approximately 3, 12, 30 and 60 seconds. Native effects use the same retry schedule on failure. Even after an acknowledgement, Essentials sends the preset once more around the one-minute mark because firmware can change the effect while power stays On. This may restart a native animation. Music retries until streaming starts. A new rear lighting command cancels pending attempts. The activity log records confirmations and failures.

The firmware controls the rear bar between pressing the power button and Windows starting Essentials. To check the complete cycle, turn the bar off, shut down, power on and sign in. Open **Lighting → Rear light bar** and compare the highlighted state with the bar itself.

## Implementation and checks

- Uses the existing reviewed ACPI/WMI power bit and internal SERIALIOUART1 port. It never scans unrelated serial ports for writes.
- Native packets retain the OEM 17-byte layout and mode IDs. `RearLighting.Frame` packs both colours and brightness levels for Loop/Cover and selects the firmware preset for Default. The 0–44 brightness range is retained; positive percentages never quantise to zero.
- Gate reads retry up to eight times. UART writes require the four-byte acknowledgement; fragmented reads are reassembled, while invalid or empty replies fail. Ambiguous UART writes are not blindly resent.
- A rear-specific mutex prevents competing native/music writers. Music readiness follows its first complete acknowledged write, with an eight-second UI startup deadline. Stop, owner lifetime and transport errors end the stream. Static restoration is acknowledged before Stop music is reported complete.
- Software regression tests cover these contracts and the compact/wide layouts. `--render` / `--render-dark` on the test executable generate offline previews of the rear effects.

## Physical check remaining

On INFINIX GL613 / BIOS 1.00, check Always On, Breath, Loop and Cover, including both palette colours where enabled. Play audio on the default output and verify Rhythm, Beat, silence, Stop music and Off. Confirm that changing keyboard brightness or performance mode leaves sync active. Test minimum positive brightness, automatic power read-back and a sleep/resume cycle, then return to the preferred rear setting. A UART acknowledgement confirms the controller received the command. Confirm the appearance by looking at the physical bar.
