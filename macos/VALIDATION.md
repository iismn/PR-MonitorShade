# macOS 1.18.17 validation

Local build on Apple M4 Pro, macOS 27.2.1 and Xcode 27.3.

- The app and both bundled helpers contain arm64 and x86_64 slices. The application passed strict code-signature checks before packaging and after extraction.
- The hardware-free suite passed 141 Mac checks plus the profile, hardware, idle and DDC parsing tests.
- WebKit rendered all six settings pages with two simulated monitors in both morning and evening modes. Tests exercised language selection, search, keyboard mapping, linked brightness, idle controls and the compatibility checkbox.
- Eight WebKit layouts cover one to three displays, with views from 920 × 680 to 1600 × 1040. The device artwork remains in place as brightness changes.
- The original native editor previously passed its seven-page, two-palette rendering checks.
- The generated 120 Hz EDIDs matched the two known-good overrides used on the Razer dock. No display dumps, identifiers, profiles or diagnostics are packaged.

The original recovery tool brought up two extended 3840 × 2160 displays at 120 Hz with 150% scaling on the test setup. The integrated release was built with the dock detached. Fresh physical reconnection, a full reboot, Intel execution, external DDC writes and permission-dependent capture or window control were not validated in the release build. The binary is ad-hoc signed and has no Apple notarization.
