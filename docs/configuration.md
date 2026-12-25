# Configuration reference

Windows and Linux share the same **scroll profile** (the `Creamyscroller.Core` core). The options around it vary by
platform.

## Scroll profile

| Option | Default | Range | Effect |
|---|---|---|---|
| `StepSize` | 95 | 20–600 | Distance per notch, in wheel units (120 = one standard system notch). |
| `AnimationTimeMs` | 600 | 50–1500 | How long each notch takes to glide to a stop. |
| `AccelerationDeltaMs` | 90 | 0–300 | Notches closer together than this accelerate. 0 turns it off. |
| `AccelerationMax` | 6 | 1–10 | Maximum acceleration multiplier. |
| `Easing` | `EaseOutQuint` | see below | Shape of the deceleration. |
| `PulseScale` | 4 | 0.5–10 | For `Pulse` only: higher = stronger start and longer glide. |
| `ReverseVertical` | false | | "Natural" scrolling (as on a Mac). |
| `ReverseHorizontal` | false | | Reverses the horizontal axis. |
| `SmoothHorizontal` | true | | Smooths the tilt wheel and Shift + wheel. |
| `HorizontalMultiplier` | 1 | 0.3–4 | Scales the horizontal distance. |
| `MinChunk` | 1 | 1–120 | Smallest chunk sent at once. Use 120 for older programs that treat any event as a full notch. |

### Curves

| `Easing` | Feel |
|---|---|
| `EaseOutQuint` | **macOS**: immediate response, slows down like friction and stops cleanly. |
| `Pulse` | Inertia with a gentle start ("viscous fluid" curve). |
| `EaseOutCubic` | Smooth and short. |
| `EaseOutExpo` | Very fast start and a long tail. |
| `EaseOutCirc` | In between. |
| `Linear` | Constant speed (useful for testing). |

### Acceleration

When two notches arrive with an interval `Δt` shorter than `AccelerationDeltaMs`, the distance is multiplied by
`(1 + AccelerationDeltaMs / Δt) / 2`, limited to `AccelerationMax`. A slow spin scrolls precisely, and a fast spin
(notches 10–20 ms apart) reaches the cap.

### Presets

| Id | Name | Step | Duration | Curve | Acceleration |
|---|---|---|---|---|---|
| `macos` | macOS | 95 | 600 ms | Quintic | 90 ms, ×6 |
| `classic` | Suave clássico (classic smooth) | 120 | 400 ms | Pulse | 50 ms, ×3 |
| `responsive` | Responsivo (responsive) | 120 | 250 ms | Cubic | 50 ms, ×2.5 |
| `reading` | Leitura longa (long reading) | 180 | 750 ms | Quintic | 100 ms, ×7 |

Applying a preset only changes the "feel". Direction and horizontal options are kept.

## Linux (`~/.config/creamyscroller/config.json`)

| Option | Default | Effect |
|---|---|---|
| `Enabled` | true | False gives the mice back to the system immediately. |
| `Profile` | macOS | The profile above. |
| `PassThroughCtrl` | true | Ctrl + wheel stays native (zoom). |
| `PassThroughAlt` | false | Alt + wheel stays native. |
| `PassThroughSuper` | true | Super + wheel stays native (compositor shortcuts). |
| `PassThroughHighResolution` | true | Does not smooth wheels that already send fractional values (free-spinning wheels). |
| `FastKey` / `SlowKey` | `None` | `Alt`, `Ctrl`, `Shift`, `Super`, `RightAlt`, `RightCtrl`, `MouseSide`, `MouseExtra`, `MouseMiddle`. |
| `FastMultiplier` / `SlowMultiplier` | 3 / 0.33 | Multipliers while the key is held. |
| `StopOnClick` | true | A click interrupts the glide. |
| `FrameRate` | 0 | 0 = detect (highest rate among the monitors). |
| `LibinputCompensation` | true | See [linux.md](linux.md#libinput-compensation). |
| `LibinputThreshold` | 60 | Units delivered in the first frame of a new scroll. |
| `IncludeDevices` | `[]` | Name fragments (case-insensitive). Empty = all mice. |
| `ExcludeDevices` | `[]` | Name fragments to ignore. |
| `Verbose` | false | Logs every decision (`journalctl --user -u creamyscroller`). |

From the command line: `creamyscroller set <path> <value>`, with a dot-separated, case-insensitive path
(`profile.stepSize`, `fastKey`…). The value is read as JSON when possible (`true`, `120`, `["a","b"]`).

## Windows (`%APPDATA%\Creamyscroller\settings.json`)

Everything can be edited in the interface. Besides the default profile (`Default`), there are:

- `AppProfiles`: a list of `{ "ProcessName": "chrome", "Scroll": { …profile… } }`.
- `FilterMode` (`Blacklist`/`Whitelist`) and `FilterApps`.
- `DisableInFullscreen`, `ShiftHorizontal`, `PassThroughCtrl/Alt/Win/HighResolution/ForeignInjected`.
- `FastKey`/`SlowKey` (including `MouseButton4`, `MouseButton5`, `MiddleButton`) and multipliers.
- `StopOnClick`, `StopOnWindowChange`.
- `FrameRate`: 0 = monitor under the cursor, -1 = DWM V-Sync (experimental), or a fixed value.
- `ToggleHotkey`, `TrayClick`, `ShowTrayIcon`, `ShowNotifications`, `DebugLog`.
