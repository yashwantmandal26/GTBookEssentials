# USB power after shutdown

In Settings → Cooling, USB & tools:

1. Select **Charging OFF** and wait for firmware read-back.
2. Enable **Use full shutdown (Fast Startup off)**. This changes the Windows machine-wide Fast Startup preference and checks that Windows saved it. Uncheck it to enable Fast Startup again. Startup may take longer with it disabled.
3. Save your work and shut down Windows normally. This feature never shuts down the computer automatically.
4. Check the external mouse and keyboard lights on each port, both with the laptop charger connected and disconnected. A separately powered hub/dock can keep accessories powered independently.

Firmware read-back confirms a configuration value, not physical USB voltage. If the lights stay on after a full shutdown, inspect the BIOS setting for Always On USB / off-mode charging. Some ports or firmware revisions may retain standby power independently of the OEM charging request.

The reference ControlCenter0 implementation and Essentials both use EC address 0x4E (2 for enabled, 0 for disabled), followed by SMI command 3, operation 1. This change retains that reviewed protocol and adds the Windows full-shutdown preference; it does not introduce speculative EC writes or disable USB controllers.

Windows policy, unavailable settings, write failures, and mismatching read-back produce a status error. Preview mode cannot change Windows settings. The self-test covers reversible changes, policy rejection, unknown values, and failed read-back without accessing the real registry.

Reference: https://learn.microsoft.com/en-us/windows/win32/power/system-power-states
