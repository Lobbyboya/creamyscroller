# Creamyscroller on Windows

A tray app for Windows 10 and 11 with a full settings interface, applied live. The interface is in Portuguese only;
labels are quoted here as they appear, with a translation in parentheses.

## Installation

1. Download `creamyscroller-windows-x64.zip` from the [latest release](https://github.com/Lobbyboya/creamyscroller/releases/latest).
2. Extract it to a permanent location, for example `%LOCALAPPDATA%\Programs\Creamyscroller\`.
3. Open `Creamyscroller.exe`. The settings window appears and the icon sits in the notification area.
4. Turn on **Sistema → Iniciar com o Windows** (System → Start with Windows) to open it together with the system.

The release executable already includes the .NET runtime; there is nothing else to install.

## Usage

- **Click the icon**: turns smoothing on or pauses it (configurable).
- **Double-click**: opens the settings.
- **Ctrl + Alt + Shift + S**: global shortcut to turn on or pause (configurable).
- Opening the `.exe` again brings up the settings window of the instance that is already running.

## Settings tabs

| Tab | What it has |
|---|---|
| **Rolagem** (scrolling) | presets, default profile and **per-app profiles**, step, duration, acceleration, curve with a live graph, reversal, horizontal axis, minimum granularity |
| **Comportamento** (behavior) | Shift = horizontal, Ctrl/Alt/Win with native scrolling, speed keys (including the mouse's side buttons), stop on click or when leaving the window, ignore touchpad and input from other programs, frame rate |
| **Aplicativos** (applications) | blacklist or whitelist, capture of the window under the cursor, disable in fullscreen |
| **Sistema** (system) | start with Windows, icon and notifications, global shortcut, export, import and restore, diagnostic log |
| **Teste** (test) | scroll area with an events-per-second counter and the reason for each decision, in any program |

The configuration is stored in `%APPDATA%\Creamyscroller\settings.json`. If you are coming from the previous version
(FluidScroll), your configuration is imported automatically.

## Refresh rate

In **Automático** (automatic) mode, each scroll is animated at the rate of the monitor the cursor is on. With one
180 Hz monitor and one 144 Hz monitor, each gets its own pace. Measurements showed intervals of 5.54 ms ± 0.2 ms at
180 Hz. The **V-Sync do Windows (DWM)** (Windows V-Sync) mode exists as an experimental option: in tests it was
less regular.

## Limitations

- Windows of programs opened **as administrator** do not receive the injected scrolling (Windows UIPI protection).
  Run Creamyscroller as administrator, or put those apps on the blacklist.
- Some older programs and games treat any wheel event as a full notch and scroll too fast.
  Use the blacklist, or an app profile with **Granularidade mínima** (minimum granularity) set to 120.
