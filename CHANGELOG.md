# Changelog

## [1.0.2] - 2026-12-08

### Linux
- Fixes read permission for mice and keyboards: the udev rule ran before udev had identified the devices. It is
  now called `70-creamyscroller.rules`.

## [1.0.1] - 2026-11-28

### License
- The project is now distributed under the **GNU GPL v3 or later** (previously MIT), to ensure that
  Creamyscroller and any derivative remain free software.
- GPL legal notices in the Windows interface (**Sistema** (system) tab) and in `creamyscroller --help`/`version` on Linux.
- SPDX headers in all source files.

## [1.0.0] - 2026-11-28

First public release.

### Windows
- Tray app with a global mouse hook and smooth scroll injection.
- Interface with 5 tabs, applied live: presets, per-app profiles, 6 curves with a graph, acceleration,
  reversal, horizontal axis, speed keys, blacklist or whitelist, fullscreen, global shortcut,
  export and import, test area and diagnostics.
- Animation at the refresh rate of the monitor under the cursor, with a high-resolution timer (tested at 180 Hz and 144 Hz).
- Automatically imports the configuration from the previous version (FluidScroll).

### Linux
- `creamyscroller` daemon (evdev + uinput) for Wayland and X11, with a mirror of each mouse and
  `REL_WHEEL_HI_RES` scrolling.
- CLI: `run`, `status`, `devices`, `doctor`, `preset`, `set`, `get`, `enable`, `disable`, `toggle`.
- JSON configuration with live reload, refresh rate detection (hyprctl, kscreen-doctor, wlr-randr,
  xrandr), compensation for libinput's accumulation.
- Permissions through `uaccess` (no `input` group), systemd user service, `install.sh` and a PKGBUILD for
  CachyOS and Arch.

### Core
- Default **macOS** preset: 600 ms quintic curve, step 95, acceleration up to ×6.
- Settling at the end of the glide (no 1 px creep on high refresh rate monitors).
