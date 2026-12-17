<div align="center">

[Windows](https://github.com/iismn/PR-MonitorShade/tree/window) · **macOS**

# MonitorShade

<img src="docs/images/mac-web-evening-Brightness.jpg" alt="MonitorShade for macOS — brightness sync and monitor controls" width="1120">

<sub>MonitorShade 1.18.14 · Mac settings with preview displays.</sub>

<br><br>

[**Download for macOS**](https://github.com/iismn/PR-MonitorShade/releases/download/mac-v1.18.14/MonitorShade-macOS.zip)

**macOS 14+ · Apple silicon / Intel · Native app**

[Build and source notes](macos/README.md) · [Validation](macos/VALIDATION.md) · [Mac build](https://github.com/iismn/PR-MonitorShade/actions/workflows/macos.yml?query=branch%3Amac) · [Issues](https://github.com/iismn/PR-MonitorShade/issues)

</div>

<br>

## M4 Pro multi-monitor compatibility

Open **General → M4Pro multi-monitor compatibility** (일반 → M4Pro 멀티모니터 호환성). This optional login agent watches a Razer Thunderbolt 4 Dock with two ASUS PG27UCWM displays connected over USB-C to DisplayPort. When only one panel is detected and it occupies both display pipelines, MonitorShade limits its advertised refresh rate to 120 Hz for this connection. The target is two extended 4K 120 Hz displays at 150% scaling. Portrait orientation is respected.

The agent works while the settings app is closed. Uncheck the option to remove it. The active display configuration remains until reconnection. This feature uses private Apple silicon APIs and supports the tested EDID layout only.

## Display Setups

![Saved monitor setup and display arrangement](docs/images/macos-evening-displays.png)

Choose **General → Display setups** or use the menu bar. Save display arrangement, primary display, resolution, refresh rate, rotation, mirroring and brightness. Save separate setups for each monitor combination. Reconnect the same monitors to restore a matching setup.

Existing Monitor Shade / Dock Monitor profiles are loaded from `~/Library/Application Support/DockMonitor`. The previous single-profile format is migrated. A profile backup is kept before each write.

<br>

## Brightness

Built-in brightness and external DDC/CI controls. Select which displays share a brightness level. MonitorShade remembers normal levels at launch. Configure brightness keys and step size in **Shortcuts**.

External DDC/CI uses the supplied app's Apple silicon transport. Adapters, HDR modes and Intel hardware can limit external brightness control.

<br>

## OLED Protection

Choose per-display input idle or screen-content changes. Select external displays and choose a timeout in seconds or minutes. Idle dimming has a separate input timer. A 0% target displays a black overlay. Higher values only lower brightness and are restored on input. The pointer's display stays visible. Manual blanking also wakes on mouse entry.

Screen-content mode needs Screen Recording permission. Wallpaper exclusion compares application windows and ignores the background around them. Frames stay in memory. Built-in and mirrored displays are excluded from OLED protection.

<br>

## Window Layout

![Window layout and resize settings](docs/images/mac-web-evening-Layout.jpg)

| Default shortcut | Action |
| --- | --- |
| **Control + Option + Arrow** | Directional ½ → ⅔ → work area |
| **Control + Option + Forward Delete** | Centered 16:9 → work area |
| **Control + Option + Backspace** | Centered 50% → 70% → work area |
| **Option + F2 / F3** | Brightness down / up |
| **Control + Option + F9 / F10** | Black overlay on external display 1 / 2 |

Edit all bindings in **Shortcuts**. Window control needs Accessibility permission. The work area excludes the Dock and menu bar. Window minimum sizes and native full-screen Spaces can limit placement.

<br>

## Appearance

| Morning | Evening |
| :---: | :---: |
| ![Morning native Mac UI](docs/images/mac-web-morning-Brightness.jpg) | ![Evening native Mac UI](docs/images/mac-web-evening-Brightness.jpg) |

A shared desktop backdrop across the sidebar and content, time palettes and a compact glowing dot readout. The original settings controls, Pretendard and Manrope run locally in WebKit. Display setups use SwiftUI and AppKit.

<br>

<details>
<summary><strong>Install and update</strong></summary>

1. Download and extract `MonitorShade-macOS.zip`.
2. Quit the previous Monitor Shade app.
3. Move **Monitor Shade.app** into **Applications** and open it.
4. Open settings from the display icon in the menu bar.
5. Grant Accessibility permission for window control. Grant Screen Recording only if you use screen-content detection.

The app starts in the menu bar. Change **General → Start hidden** to show settings at launch. Login startup and automatic setup restoration are available in General. macOS may require approval for a login item.

The download is ad-hoc signed and is not Apple notarized. macOS may require first-launch approval in **System Settings → Privacy & Security**. Saved monitor profiles remain in the existing app's storage location. No personal profiles or monitor diagnostics are included in the download.

</details>

<details>
<summary><strong>Build and validation</strong></summary>

Build from the repository root on a Mac with Xcode 26+:

```sh
zsh macos/build.command
```

Output: `dist/Monitor Shade.app`. The build creates arm64 and x86_64 slices, checks the ad-hoc signature and runs hardware-free self-tests. GitHub Actions also renders every settings page with preview monitors and creates a downloadable ZIP.

The supplied native app's profile and hardware code is retained. New regression checks cover window geometry, shortcut validation, settings migration, content-change comparison and the daily card palette. CI cannot verify DDC/CI compatibility, cable reconnection or actual multi-monitor permissions on the user's Mac.

</details>

<br>

---

[Windows branch](https://github.com/iismn/PR-MonitorShade/tree/window) · [macOS source](macos) · [Third-party notices](macos/ThirdPartyLicenses.txt)
