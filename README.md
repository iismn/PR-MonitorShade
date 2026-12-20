<div align="center">

[Windows](https://github.com/iismn/PR-MonitorShade/tree/window) · [macOS](https://github.com/iismn/PR-MonitorShade/tree/mac)


<img src="docs/images/hero.gif" alt="MonitorShade — layered app windows change colors through the day" width="1280">

<br><br>

<a href="https://github.com/iismn/PR-MonitorShade/releases/download/v1.18.17/MonitorShade.exe"><img src="docs/images/download-windows.svg" alt="Download MonitorShade 1.18.17 for Windows" width="260" height="56"></a>

**Download 1.18.17 · Windows 10 / 11 · x64**

**Source 1.20.4 · Display Manager.**

[Release notes](https://github.com/iismn/PR-MonitorShade/releases/tag/v1.18.17) · [User guide](docs/user-guide.md) · [Issues](https://github.com/iismn/PR-MonitorShade/issues)

[Brightness](#brightness) · [OLED Protection](#oled-protection) · [Window Layout](#window-layout)

</div>

<br>

## Brightness

![Linked brightness sliders and dot readout in MonitorShade 1.18.2](docs/images/brightness-demo.gif)

<sub>Recorded in the app with demo monitors.</sub>

The cards resize with the window. In the current source build, line artwork distinguishes laptop panels, portrait displays, and landscape monitors. New displays appear automatically and show their DDC/CI status.

MonitorShade restores the last brightness you set when it starts. Linked monitors share a level. Other monitors keep their own. Temporary idle dimming does not change the saved level. You can also use your keyboard’s display brightness keys.

<br>

## OLED Protection

![Independent screen protection: the left display is covered while the right display remains in use](docs/images/screen-protection.svg)

Per-monitor black overlay. Restores on mouse entry or screen changes. Supports animated wallpaper exclusion.

Automatic monitoring starts with the app and continues while settings are open. Use the toggle in **OLED Protection** to turn it off. Monitor selection and wait time save automatically.

Enable **Dim when idle** and set the delay in seconds. Each selected display has its own input timer.

- **0%** covers the display in black. Power and hardware brightness stay unchanged.
- **1–100%** lowers brightness only if it exceeds the target. The default is **10%**.

Mouse activity wakes the display under the pointer. Keyboard input wakes the display with the active window. Enable **Run at login** to restore brightness after a reboot.

<br>

## Window Layout

![Window layout settings in MonitorShade 1.18.2](docs/images/window-layout.png)

| Default shortcut | Cycle |
| --- | --- |
| **Win + Backspace** | Centered 50% → 70% → maximized |
| **Win + Arrow** | Directional ½ → ⅔ → maximized |
| **Win + Delete** | Centered 16:9 → maximized |

<sub>Percentages apply to work-area width and height. The 16:9 window width is configurable.</sub>

Change each binding in **Shortcuts → Window layout and resizing**. Select modifiers and a key, then click **Save**.

<br>

## Appearance

Choose **KO** or **EN** in **General → Language**.

![MonitorShade changes its UI colors through a full day](docs/images/appearance-demo.gif)


| 09:00 | 14:00 |
| :---: | :---: |
| ![Morning UI](docs/images/appearance-morning.png) | ![Day UI](docs/images/appearance-day.png) |
| **20:00** | **00:00** |
| ![Evening UI](docs/images/appearance-evening.png) | ![Night UI](docs/images/appearance-night.png) |

<br>

<details>
<summary><strong>Requirements and setup</strong></summary>

Windows 10 2004+ or Windows 11, x64, and .NET Framework 4.8.

WebView2 is included with Windows 11 and already installed on most Windows 10 PCs. Run the EXE first. [Install WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) only if the app reports that it is missing. [Microsoft deployment details](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution).

- Brightness control requires DDC/CI support.
- Desktop blur requires Windows 11 22H2+ with transparency effects enabled.

1. [Download MonitorShade.exe](https://github.com/iismn/PR-MonitorShade/releases/download/v1.18.17/MonitorShade.exe) to a writable folder.
2. Run the EXE. It starts in the system tray.
3. Press **Ctrl + Alt + F11** to open settings.
4. Select monitors and a timeout. **Automatic monitoring** is on by default.

Hover over the sidebar to show menu labels. Click the magnifier or press **Ctrl + F** to search settings. Press **Esc** to close search.

Settings are stored beside the EXE in `MonitorShade.settings.xml`. To update, exit from the tray, replace the EXE, and keep the settings file. Idle brightness recovery records are stored in `%LOCALAPPDATA%\MonitorShade\IdleRecovery`.

</details>

<details>
<summary><strong>Limitations</strong></summary>

- The black overlay does not turn off the monitor. Screen sharing may show the content behind it.
- HDR and some monitor modes can restrict DDC/CI brightness control.
- Protected video, exclusive fullscreen apps, and secure desktops can restrict change detection.
- Elevated apps and windows with minimum-size constraints may not accept the requested layout.

</details>

<br>

---

[Download 1.18.17](https://github.com/iismn/PR-MonitorShade/releases/download/v1.18.17/MonitorShade.exe) · [User guide (Korean)](docs/user-guide.md) · [Build guide (Korean)](docs/technical-guide.md) · [Report an issue](https://github.com/iismn/PR-MonitorShade/issues)

[Fonts](source/fonts/README.md) · [WebView2 notices](source/licenses) · [Demo recording source](docs/tools/README.md)
