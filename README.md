<img src="docs/assets/banner.svg" width="100%" alt="Creamyscroller: smooth scrolling for a regular mouse. Windows and Linux.">

<h1 align="center">Creamyscroller</h1>

<p align="center">
  Smooth scrolling with macOS-style inertia and acceleration, for <b>Windows</b> and <b>Linux</b>.<br>
  Made for high refresh rate monitors: it animates at each monitor's own rate (144, 165, 180, 240 Hz…).
</p>

<p align="center">
  <a href="https://github.com/Lobbyboya/creamyscroller/actions/workflows/ci.yml"><img src="https://github.com/Lobbyboya/creamyscroller/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/Lobbyboya/creamyscroller/releases/latest"><img src="https://img.shields.io/github/v/release/Lobbyboya/creamyscroller?label=release" alt="Release"></a>
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0--or--later-blue" alt="GPL-3.0-or-later"></a>
</p>

---

An ordinary mouse wheel scrolls in steps: each notch jumps ~100 px at once. Creamyscroller intercepts those
notches and turns each one into dozens of small steps, spread over time along a deceleration curve. The result
feels like a MacBook trackpad, with any mouse:

- **Immediate response**: the content starts moving in ~17 ms.
- **Friction-like deceleration**: the quintic curve slows down as macOS does and stops cleanly, without creeping at the end.
- **Strong acceleration on fast spins**: a fast spin flings the page (up to ×6), and a slow spin stays precise.
- **Exact distance**: the steps always add up to the configured distance, which is covered by tests.

The app itself (the Windows interface, the Linux command-line output and the installer messages) is in Portuguese
only. These docs quote its labels as they appear on screen, with a translation in parentheses.

## Features

| | Windows | Linux |
|---|:---:|:---:|
| Presets: macOS, Suave clássico (classic smooth), Responsivo (responsive), Leitura longa (long reading) | ✅ | ✅ |
| 6 easing curves, with adjustable step, duration and acceleration | ✅ | ✅ |
| "Natural" (reversed) scrolling, set separately for vertical and horizontal | ✅ | ✅ |
| Animation at the monitor's refresh rate (auto-detected) | ✅ per monitor | ✅ highest connected rate |
| Ctrl + wheel = native zoom; Alt/Win (Super) configurable | ✅ | ✅ |
| Keys or side buttons to scroll faster or more precisely | ✅ | ✅ |
| Stop the animation on click | ✅ | ✅ |
| Leave touchpads and high-resolution wheels alone (they are already smooth) | ✅ | ✅ |
| Per-app profiles, blacklist or whitelist, disable in fullscreen | ✅ | — ¹ |
| Graphical interface with a test area and live diagnostics | ✅ | CLI + JSON with live reload |
| Global shortcut to pause and resume | ✅ | via `creamyscroller toggle` |
| Works on Wayland and X11 (KDE, GNOME, Hyprland, Sway…) | — | ✅ |

¹ Wayland has no universal way to tell which window is under the cursor.

## Installation

### Linux (CachyOS / Arch and other systemd distros)

**Option 1: Arch package (recommended on CachyOS)**

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller/packaging/arch
makepkg -si
systemctl --user enable --now creamyscroller
```

**Option 2: install script** (downloads the prebuilt binary, or builds it if the .NET SDK is installed)

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller
./install.sh
```

**Option 3: prebuilt release**: download `creamyscroller-linux-x64.tar.gz` from
[Releases](https://github.com/Lobbyboya/creamyscroller/releases/latest), extract it and run `./install.sh`.

Then:

```bash
creamyscroller doctor        # checks permissions and devices
creamyscroller status
creamyscroller preset macos  # or: classic, responsive, reading
```

Details, configuration and troubleshooting are in **[docs/linux.md](docs/linux.md)**.

### Windows 10/11

Download `creamyscroller-windows-x64.zip` from [Releases](https://github.com/Lobbyboya/creamyscroller/releases/latest),
extract it and open `Creamyscroller.exe`. The icon sits in the notification area. See **[docs/windows.md](docs/windows.md)**.

## Quick configuration

| I want… | Windows | Linux |
|---|---|---|
| A MacBook feel | **Rolagem** (scrolling) tab → **macOS** preset | `creamyscroller preset macos` |
| "Natural" scrolling | ☑ **Inverter rolagem vertical** (reverse vertical scrolling) | `creamyscroller set profile.reverseVertical true` |
| A longer glide | **Duração da animação** (animation duration) ↑ | `creamyscroller set profile.animationTimeMs 750` |
| More precision | **Tamanho do passo** (step size) ↓ | `creamyscroller set profile.stepSize 80` |
| To scroll fast while holding the side button | **Comportamento** (behavior) → **Tecla de rolagem rápida** (fast scroll key) | `creamyscroller set fastKey MouseSide` |
| To pause | Ctrl+Alt+Shift+S or click the icon | `creamyscroller toggle` |

Full option reference: **[docs/configuration.md](docs/configuration.md)**.

## How it works

```mermaid
flowchart LR
    W[Mouse wheel<br/>1 notch = 120] --> I{Interception}
    I -->|Windows: WH_MOUSE_LL hook| A
    I -->|Linux: evdev grab| A
    A[ScrollAnimator<br/>impulse + acceleration<br/>+ easing curve] --> E[Engine at the<br/>monitor's rate]
    E -->|Windows: SendInput<br/>small deltas| App[Applications]
    E -->|Linux: uinput<br/>REL_WHEEL_HI_RES| L[libinput → Wayland/X11] --> App
```

One notch becomes ~50 events over ~300 ms, one per monitor frame. The architecture, the math behind the curves
and the measurements are in **[docs/architecture.md](docs/architecture.md)**.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) (on Arch/CachyOS: `sudo pacman -S dotnet-sdk`).

```bash
dotnet test                                   # unit tests
dotnet publish src/Creamyscroller.Linux -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o out
dotnet publish src/Creamyscroller.Windows -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o out   # on Windows
```

```
src/Creamyscroller.Core      shared core: animation, curves, profiles, presets
src/Creamyscroller.Windows   tray app (WinForms)
src/Creamyscroller.Linux     daemon + CLI (evdev/uinput)
tests/                       unit tests + integration with the Linux kernel (in CI)
packaging/                   PKGBUILD, udev rule, systemd service
```

## License

Copyright © 2026 Renan Leitão.

Creamyscroller is **free software**: you can redistribute it and/or modify it under the terms of the
[GNU General Public License](LICENSE), either version 3 or (at your option) any later version.
Any modified version that is distributed must also have its source code open under the GPL,
so that smooth scrolling stays free for everyone.

This is an independent project, written from scratch, unrelated to other smooth scrolling products.
