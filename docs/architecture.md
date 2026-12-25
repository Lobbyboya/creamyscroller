# Architecture

```
Creamyscroller.Core     ScrollAnimator, EasingFunctions, ScrollProfile, Presets  (pure, no I/O, tested)
├─ Creamyscroller.Windows   WH_MOUSE_LL hook → ScrollController → ScrollEngine → SendInput
└─ Creamyscroller.Linux     evdev grab → MouseBridge → LinuxScrollEngine → uinput (REL_WHEEL_HI_RES)
```

## The animator (`ScrollAnimator`)

- Each wheel notch becomes an **impulse**: `{total distance, start, duration, curve}`.
- On each frame, `Step(now)` computes the progress of each impulse along its curve, adds up the movement since the
  previous frame and accumulates it in a **fractional remainder**. Only the integer part is emitted; the rest
  carries over to the next frame. This keeps the total distance exact, even with hundreds of frames of less than
  1 unit.
- Overlapping impulses add up: turning the wheel during a glide extends it.
- **Reversing direction** resets the axis at once, like putting a finger on a trackpad.
- **Settling**: when less than 2.5 units (about 2 px) are left, the remainder is delivered at once. Without this,
  curves with an asymptotic tail dripped 1 unit every ~100 ms for up to 240 ms after the apparent stop, which is
  visible on monitors at 144 Hz or more.
- The clock is injected (`now` in ms), so everything is deterministic and covered by unit tests.

### Why the quintic curve is the "macOS" one

Frame-by-frame simulation of one notch at 180 Hz (step 95):

| Curve | Reaches 10% | Reaches 90% | Visible motion |
|---|---|---|---|
| Pulse 4 / 400 ms | 50 ms | 267 ms | 372 ms |
| Expo / 650 ms | 11 ms | 222 ms | 422 ms, with a long tail |
| **Quintic / 600 ms** | **17 ms** | **228 ms** | **361 ms** |

The macOS feel comes from three things: **immediate response** (the content follows the finger), **friction-like
deceleration** and **strong acceleration on fast gestures**. The quintic curve's velocity is proportional to
`(1 − t)⁴`: it starts at its maximum and reaches zero at the end, without the infinite tail of the exponential.

## Windows

- **Hook**: `WH_MOUSE_LL` on a dedicated thread with its own message loop. Windows removes hooks that respond too
  slowly, so the interface thread is never involved. The hook is reinstalled on resume from sleep, on unlock and
  every 5 minutes.
- **Decision** (`ScrollController`):
  - disabled, or Ctrl/Alt/Win held
  - high-resolution input
  - blacklist or whitelist
  - fullscreen
  - app profile
  - reversal, Shift → horizontal and speed keys
- **Engine**: its own thread with a high-resolution timer (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`) and absolute
  deadlines, without drift. The rate is that of the monitor the cursor is on (`EnumDisplaySettings`). Injected
  events carry a marker in `dwExtraInfo` so that the app's own hook ignores them.
- **Measurement** (a probe that receives `WM_MOUSEWHEEL`): 1 notch became 47 events in about 310 ms, with an exact
  sum. The interval between events was 5.54 ms ± 0.2 ms on the 180 Hz monitor.

## Linux

- **Capture**: `EVIOCGRAB` on each mouse that has a wheel. Keyboards are only read, to know the modifiers.
  New devices are detected every 1 s (hot-plug).
- **Mirror**: one uinput device per mouse, with the same name, IDs and capabilities, plus the hi-res axes.
  `phys` = `creamyscroller/…` identifies the mirrors, so the daemon never captures its own output.
- **Forwarding**: every event that is not a wheel event goes out in the same `SYN_REPORT` frame it arrived in.
- **Output**: `REL_WHEEL_HI_RES` on each frame, plus `REL_WHEEL` for every 120 accumulated units, just like a real
  hi-res mouse (libinput uses the hi-res events, older clients use the click).
- **Pacing**: `clock_nanosleep(CLOCK_MONOTONIC, TIMER_ABSTIME)` with absolute deadlines.
- **libinput compensation**: see [linux.md](linux.md#libinput-compensation). `ScrollAnimator.Prepay` records the
  early delivery; the following frames emit less, and the direction never reverses.
- **Integration test** (in CI, as root): creates a fake "physical" mouse through uinput, starts the real daemon and
  reads the mirror. It checks that one notch becomes a smooth stream with an exact sum, that motion and buttons
  pass through intact, that the compensation works and that disabled mode does not touch the mouse.
