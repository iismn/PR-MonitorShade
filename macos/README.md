# MonitorShade for macOS

AppKit, SwiftUI and a bundled WebKit settings interface. macOS 14 or later. Apple silicon and Intel executable.

Click the menu bar icon to adjust the built-in screen or supported external displays. Use the group slider to set the same level on selected displays. Right-click or Control-click the icon to open the app menu.

## Build

Install Xcode 26 or later, or its command-line tools and macOS 26 SDK. From the repository root:

```sh
zsh macos/build.command
```

The script builds arm64 and x86_64, combines them with `lipo`, creates `dist/Monitor Shade.app`, applies an ad-hoc signature and runs the hardware-free self-tests. It does not install packages or change display settings. Set `ARCHS=arm64` to build only Apple silicon.

```sh
ARCHS=arm64 zsh macos/build.command
"dist/Monitor Shade.app/Contents/MacOS/MonitorShade" --self-test
"dist/Monitor Shade.app/Contents/MacOS/MonitorShade" --ui-test "$PWD/dist/ui"
```

The UI check uses two preview monitors and renders the settings pages. It does not register global shortcuts, request screen recording, change brightness or load the user's monitor profiles.

## Saved display setups

`MonitorShade.swift`, `Hardware.h`, `Hardware.m`, the icon and third-party notices originate from the user's working Monitor Shade 1.7 app. Hardware identity matching, DDC/CI transport, built-in brightness, rotation, profile validation, migration and display-configuration rollback are retained.

The bundle identifier remains `haus.grey.DockMonitor`. Profiles remain in:

```text
~/Library/Application Support/DockMonitor/profiles.json
```

The old single `profile.json` migrates to the profile library without deleting the original. Each write keeps `profiles.previous.json`; profile deletion creates a separate JSON backup. New window shortcuts and appearance preferences use the existing app's UserDefaults domain. No user profiles, monitor serial numbers, diagnostics or backups from the supplied `outputs` directory are included in this repository.

The local diagnostics file contains only counts, timing and boolean settings. Display identities and profile names are excluded.

A setup stores monitor identities, positions, primary display, logical and pixel resolution, refresh rate, rotation, mirroring, brightness and protection settings. A reconnect restores only a fully matched display set. Resolution and refresh rate must exist in the current connection's advertised modes. Failures restore the previous arrangement when possible.

## Screen protection

Existing profiles retain input-idle mode. Mouse activity affects its display; keyboard activity affects the last clicked display. Screen-content mode is optional and requires Screen Recording permission. ScreenCaptureKit samples at up to two frames per second and compares a reduced grayscale frame in memory. This is change detection, not an exact pixel comparison.

With wallpaper exclusion, the capture filter includes normal application windows and excludes MonitorShade, desktop wallpaper and empty background areas around smaller windows. Without exclusion, the full display is sampled while MonitorShade's own windows are excluded. Protected content and unusual window layers may not appear in the capture.

Capture errors stop automatic blanking for the affected display. Sleep, session changes and display reconfiguration clear overlays and restart idle intervals. Monitoring continues with settings open. Idle dimming restores its previous hardware level from an atomic recovery file after interruption. Built-in and mirrored screens are excluded from OLED protection. Manual blanking wakes on mouse entry, with an exit/re-entry required when the pointer was already inside that display.

## Window control

Carbon registers only the configured key combinations. Window movement uses Accessibility APIs for the frontmost app's focused window. It requires Accessibility permission. Window frames use the display's visible work area, excluding the Dock and menu bar. A repeated shortcut cycles only if the same window and previous placement remain unchanged. Full-screen Spaces and windows that reject resizing are reported without forcing a display-mode change.

## Hardware support

The external DDC transport uses Apple silicon's IOAVService/DCP path. An Intel build includes the UI, profiles and window tools; external hardware brightness may be unavailable there. Some adapters, DisplayLink connections and monitor/HDR modes also block DDC/CI. Rotation, display metadata and built-in brightness use dynamically loaded macOS APIs inherited from the supplied app; macOS updates can affect them.

The app does not need Edge, WebView2, .NET or a browser runtime. Its panels use NSVisualEffectView for live blur. The distributed app is ad-hoc signed and is not Apple notarized.

## Source map

| File | Purpose |
| --- | --- |
| `MonitorShade.swift` | Monitor identity, saved setups, restoration, brightness and menu-bar lifecycle |
| `Hardware.m` | DDC/CI, built-in brightness and rotation bridge |
| `OLEDProtection.swift` | Per-display idle timers and black panels |
| `ContentChangeMonitor.swift` | Optional ScreenCaptureKit change detection and wallpaper exclusion |
| `MacIntegration.swift` | Global shortcuts, window geometry, Accessibility and preferences |
| `MacConsole.swift` | Sidebar, brightness cards, display setups, settings and time palettes |
| `MacVerification.swift` | Hardware-free regression checks and preview rendering |

`.github/workflows/macos.yml` builds on a Mac runner, checks the universal binary and signature, runs self-tests, renders the UI and packages a ZIP. Hardware-specific operations require validation on the user's Mac and monitors.

## Interface and recovery

The main window uses the shared HTML, styles, scripts and bundled fonts from the Windows branch. `mac.js` adapts the controls for WebKit and provides the same time palettes. `WebConsole.swift` maps local messages to native actions. The menu bar still opens the original SwiftUI display setup editor. The hardware-free web test renders six pages in two palettes and exercises the settings bridge.

```sh
"dist/Monitor Shade.app/Contents/MacOS/MonitorShade" --web-test "$PWD/dist/web"
```

`BrightnessControl.swift` serializes pending changes, tracks normal levels by display identity and journals temporary dimming in `IdleRecovery.json` before a hardware write. Built-in brightness changes can drive the linked external displays. Keyboard behavior depends on macOS function key settings.

**General → Maximize compatibility** is opt-in. Its per-user launch agent runs the bundled `MonitorCompatibility` helper at login. It watches display, dock and wake notifications and checks periodically for missed events. The `DisplayRepair` helper requires two active dock connectors, one recognized PG27UCWM, a two-pipeline allocation and the supported EDID layout. It generates the temporary override in memory. No panel dump or serial number ships in the app. A failed second connection triggers rollback. Turning off compatibility unloads the agent without blanking a working pair. Disable it before removing the app or changing its location.

The Mac release job runs on a push to `mac` with `[mac-release]` in the commit message after both verification jobs succeed. It publishes a `mac-v` tag from the version in the built app and leaves the Windows release selection unchanged.
