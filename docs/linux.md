# Creamyscroller on Linux

A lightweight daemon that gives any mouse wheel macOS-style smooth scrolling. It works on **Wayland and X11**
(KDE Plasma, GNOME, Hyprland, Sway, Xfce…), because it operates at the kernel level, below the compositor.

## How it works

1. The daemon opens the mice in `/dev/input/event*` and takes exclusive ownership of them (`EVIOCGRAB`).
2. For each mouse it creates a **virtual twin** through `/dev/uinput`, with the same name and IDs. This keeps your
   desktop settings (pointer acceleration, KDE's natural scrolling) in effect.
3. Motion and buttons are forwarded **unchanged and in the same frame**, with no noticeable delay.
4. Each wheel notch becomes an animation of `REL_WHEEL_HI_RES` events, emitted at the monitor's refresh rate.
   libinput, Firefox, Chromium, GTK4 and Qt6 render these events as smooth scrolling. Older clients still receive
   `REL_WHEEL` every 120 units, exactly as a real high-resolution mouse would send.
5. If the daemon stops or crashes, the kernel releases the physical mouse at once. You are never left without a mouse.

Touchpads are not affected: they already have smooth scrolling through libinput.

## Installation

### CachyOS / Arch: package (recommended)

```bash
sudo pacman -S --needed base-devel git dotnet-sdk
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller/packaging/arch
makepkg -si
systemctl --user enable --now creamyscroller
```

The package installs:

| File | Purpose |
|---|---|
| `/usr/bin/creamyscroller` | the program (single binary, includes the .NET runtime) |
| `/usr/lib/udev/rules.d/70-creamyscroller.rules` | permission through `uaccess` for the user of the active session |
| `/usr/lib/modules-load.d/creamyscroller.conf` | loads the `uinput` module at boot |
| `/usr/lib/systemd/user/creamyscroller.service` | user service |

To update: `git pull` and `makepkg -si` again, then `systemctl --user restart creamyscroller`.

### Any distro: install.sh

```bash
git clone https://github.com/Lobbyboya/creamyscroller.git
cd creamyscroller
./install.sh               # uses the release binary, or builds if the .NET SDK is present
./install.sh --from-source # forces a build
./install.sh --download    # forces downloading the release
```

The script installs to `~/.local/bin`. It asks for `sudo` for only three things: the udev rule, the `uinput` module
and reloading udev. To remove: `./uninstall.sh` (or `./uninstall.sh --purge` to delete the configuration too).

### Permissions: why not use the `input` group

The udev rule uses `TAG+="uaccess"`: systemd-logind grants access to the mice, the keyboards and `/dev/uinput`
**only to the user logged in to the active local session**, and removes the access when you log out. You don't need
to log out or reboot after installing. This is safer than adding the user to the `input` group, which gives
permanent access to any process.

The daemon reads keyboards **only** to know whether Ctrl, Alt, Shift or Super are held (Ctrl + wheel = native
zoom). It never takes ownership of the keyboard or logs keys. If you prefer not to give it this access, remove the
last line of the udev rule. In that case, Ctrl + wheel is smoothed like normal scrolling.

## Command line

The program's own output is in Portuguese.

```
creamyscroller run [-v]         daemon (systemd uses this one); -v logs every decision
creamyscroller status           service state and configuration summary
creamyscroller devices          lists devices and which ones will be smoothed
creamyscroller doctor           checks uinput, udev rule, permissions, monitor refresh rate
creamyscroller preset [name]    applies a preset; without a name, lists the presets
creamyscroller set <key> <v>    changes an option (the daemon reloads by itself)
creamyscroller get              shows the configuration
creamyscroller enable | disable | toggle
```

Examples:

```bash
creamyscroller preset macos
creamyscroller set profile.reverseVertical true     # "natural" scrolling
creamyscroller set profile.animationTimeMs 750      # longer glide
creamyscroller set fastKey MouseSide                # hold the side button = scroll ×3
creamyscroller set excludeDevices '["Logitech MX"]' # leave a mouse out
creamyscroller set frameRate 165                    # fix the animation rate
```

### Shortcut to pause (KDE Plasma)

System Settings → Keyboard → Shortcuts → **Add New → Command**, with the command `creamyscroller toggle` and the
key you prefer. With `libnotify` installed, a notification appears.

## Configuration

File: `~/.config/creamyscroller/config.json`. It is reloaded automatically when saved and accepts `//` comments.
Full reference in [configuration.md](configuration.md). Default values:

```jsonc
{
  "Enabled": true,
  "Profile": {
    "StepSize": 95,             // units per notch (120 = one standard notch)
    "AnimationTimeMs": 600,
    "AccelerationDeltaMs": 90,  // notches closer together than this accelerate
    "AccelerationMax": 6,
    "Easing": "EaseOutQuint",   // Pulse, EaseOutCubic, EaseOutQuint, EaseOutExpo, EaseOutCirc, Linear
    "PulseScale": 4,
    "ReverseVertical": false,
    "ReverseHorizontal": false,
    "SmoothHorizontal": true,
    "HorizontalMultiplier": 1,
    "MinChunk": 1
  },
  "PassThroughCtrl": true,
  "PassThroughAlt": false,
  "PassThroughSuper": true,
  "PassThroughHighResolution": true,
  "FastKey": "None", "FastMultiplier": 3,
  "SlowKey": "None", "SlowMultiplier": 0.33,
  "StopOnClick": true,
  "FrameRate": 0,               // 0 = detect
  "LibinputCompensation": true,
  "LibinputThreshold": 60,
  "IncludeDevices": [],
  "ExcludeDevices": [],
  "Verbose": false
}
```

### Refresh rate

With `FrameRate: 0`, the daemon asks the compositor (`hyprctl`, `kscreen-doctor`, `wlr-randr` or `xrandr`) and uses
the **highest** rate among the connected monitors. Check it with `creamyscroller doctor`. If detection fails, set
the value yourself: `creamyscroller set frameRate 180`.

### libinput compensation

libinput holds back high-resolution wheel input until about half a notch (60 units) has accumulated, to ignore
accidental touches on free-spinning wheels. Without compensation, this would delay the start of each animation by
about 100 ms. With `LibinputCompensation: true` (the default), the first frame of a new scroll delivers those 60
units at once, and the rest of the glide is shortened by the same amount, so the total distance stays exact.
If you use something without libinput, turn it off: `creamyscroller set libinputCompensation false`.

## Troubleshooting

| Symptom | What to do |
|---|---|
| Nothing changes when scrolling | `creamyscroller doctor`, then `journalctl --user -u creamyscroller -n 50` |
| "Sem permissão para /dev/input/…" (no permission for /dev/input/…) | udev rule missing or session not active: run `install.sh` (or reinstall the package) and `sudo udevadm trigger` |
| `/dev/uinput` does not exist | `sudo modprobe uinput` |
| The mouse is not smoothed | `creamyscroller devices` shows whether it was detected or filtered out |
| The mouse settings in KDE disappeared | the virtual mouse has the same name; reopen the mouse settings and apply them again |
| An app scrolls too fast | increase `profile.minChunk` (e.g. 120), or exclude the mouse and use the app without smoothing |
| I want to see every decision | `systemctl --user stop creamyscroller && creamyscroller run -v` |

## Uninstalling

- Package: `sudo pacman -R creamyscroller` and `systemctl --user disable --now creamyscroller`
- Script: `./uninstall.sh` (`--purge` deletes the configuration)
