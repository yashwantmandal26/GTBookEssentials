# Rear light bar

Read the power state at the top of the card. **Turn on** lights the bar using the selected look. **Turn off** stops the bar and remembers Off. Editing an effect, colour or brightness previews your selection. While the bar is on, choose **Apply changes** (or **Start music sync** for a music effect) to send it.

| Effect | Controls | Operation |
|---|---|---|
| Static | Colour 1, brightness | Native controller |
| Breathing | Colour 1, brightness, breathing speed | Native controller |
| Loop / Cover | Colour 1, Colour 2, brightness | Native controller |
| Rhythm / Beat | Colour 1, brightness | Default playback output's volume meter, streamed while Essentials is open |

Music follows the default output selected when sync starts. After changing output devices, stop and restart music sync. The preview is a simulation and is not an audio measurement. Silence can leave the bar dark while the MUSIC badge indicates a live acknowledged stream.

**Turn off** stops music and disables the rear power gate. It does not require the UART to be available. **Stop music** ends only music streaming and restores a steady Colour 1 at the stream's brightness. **Check status** reads device power along with the dashboard readings; a power read cannot establish which native colour/effect is currently displayed.

The status badge distinguishes a draft preview, an acknowledged command/stream, a power-off read-back and an unknown state. The preview shows edits while the power status continues to show the device reading. Failed writes keep that last illustration visible while marking the hardware state unknown. Exact selected RGB values and their hex labels are retained across restarts. Use Settings → General & startup to choose whether an acknowledged music effect should resume automatically after sign-in; otherwise the saved music look starts as a static preview until you start sync.

## Shutdown, sign-in and resume

Essentials saves the rear power choice independently of the selected effect and colours. After a confirmed **Turn off**, it commits Off to the power journal before updating the preset. Older presets saved at zero brightness still restore Off. The editor offers a positive brightness for the next Turn on. Only a successful user lighting command can replace that choice.

At Windows sign-in (with startup enabled), on manual launch, and after resume, Essentials reloads the saved choice. A saved Off sends a rear power-gate command even if the firmware has powered the bar back on. This works independently of the keyboard, rear serial port and dashboard readings. The app reads the gate back and checks it again after a settling interval. If the controller is busy or fails to confirm Off, the app retries with increasing delays, up to five attempts. A newer user lighting command supersedes pending retries. The activity log records confirmations and failures.

The firmware controls the rear bar between pressing the power button and Windows starting Essentials. To check the complete cycle, turn the bar off, shut down, power on and sign in. Use **Lighting → Rear light bar → Check status** and compare the reported state with the bar itself.

## Implementation and checks

- Uses the existing reviewed ACPI/WMI power bit and internal SERIALIOUART1 port. It never scans unrelated serial ports for writes.
- Native packets retain the OEM 17-byte layout and mode IDs. Both colours of Loop/Cover are composed by `RearLighting.Frame`. The 0–44 brightness range is retained; positive percentages never quantise to zero.
- Gate reads retry up to eight times. UART writes require the four-byte acknowledgement; fragmented reads are reassembled, while invalid or empty replies fail. Ambiguous UART writes are not blindly resent.
- A rear-specific mutex prevents competing native/music writers. Music readiness follows its first complete acknowledged write, with an eight-second UI startup deadline. Stop, owner lifetime and transport errors end the stream. Static restoration is acknowledged before Stop music is reported complete.
- Software regression tests cover these contracts and the compact/wide layouts. `--render` / `--render-dark` on the test executable generate offline previews of all six rear effects.

## Physical check remaining

On INFINIX GL613 / BIOS 1.00, verify Static, Breathing, Loop and Cover; check both palette colours where enabled. Play audio on the default output and verify Rhythm/Beat, silence, Stop music and Turn off. Confirm that changing keyboard brightness or performance mode leaves sync active. Test Turn off, minimum positive brightness, Check status and a sleep/resume cycle, then return to the preferred rear setting. UART acknowledgement confirms receipt; only this observation confirms the physical appearance.
