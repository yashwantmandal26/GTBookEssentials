# Sudden colour changes: local investigation, 17 November 2026

The user clarified that the symptom is an abrupt jump within the active effect's colours, rather than LEDs flickering or the whole keyboard switching to an unrelated colour.

## Evidence

- Saved profile during inspection: Blazing Fire, speed 8, brightness 100%, Keep Awake enabled.
- The active animation worker sampled `KeyboardTransition.Packets` using `Stopwatch.Elapsed.TotalSeconds`. A long HID write or scheduling pause therefore advanced the next displayed frame across the whole missing interval.
- An offline sweep across a six-second sample at speed 8 found a largest Blazing Fire RGB-channel step of 38/255 at 67 ms, versus 158/255 when successive samples were 500 ms apart. The other fourteen effects also showed larger steps with delayed samples. These are simulated delays, not measurements of live HID latency.
- A new regression injecting 500 ms and two-second stalls into `LiveStream` failed before the patch (Aurora: 199/255). The baseline suite had 131 passing tests and no late-frame continuity check.
- Two GTBook processes were present. This is consistent with the application's UI/worker architecture and does not establish duplicate RGB controllers. No inspected process name matched ControlCenter, RGB, or Lighting. Process-name inspection does not prove that no other software can write lighting.

## Applied source change

`KeyboardAnimation.FrameClock` advances visible animation time by at most 67 ms per delivered iteration. A delayed frame resumes the next normal colour step; missed wall time is not replayed. Actual time still controls owner/conflict checks, and stop checks, HID commands, selected effect, palettes, speed settings, brightness and write schedule are unchanged.

This chooses smooth continuation over catching up to real time under sustained load. The keyboard may animate more slowly while frames are delayed. The existing preview still uses its own elapsed clock, so it can be ahead of the device after a stall; exact phase synchronisation would require a separate telemetry change.

## Validation and limits

134 software tests passed, including all fifteen Extra effects at speed 9 under injected stalls, frame-clock recovery, real-time owner checking and existing live effect/brightness transition tests. No hardware writes were performed by those tests.

A local executable was compiled for review. It has not replaced or restarted the running elevated app. The assembly version remains 2.1.6; the output filename identifies this local colour-continuity candidate. Physical validation of the reported symptom remains pending. No claim is made that measured hardware delays caused every observed jump.

The accompanying effect redesigns are recommendations and an illustrative simulation. They are not applied to the fifteen production effect algorithms in this patch.
