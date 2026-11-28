// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Diagnostics;
using static Creamyscroller.Native;

namespace Creamyscroller;

/// <summary>Sleeps with sub-millisecond precision using a high-resolution waitable timer.</summary>
internal sealed class PrecisionTimer : IDisposable
{
    private readonly nint _handle;
    private readonly bool _lowRes;

    public PrecisionTimer()
    {
        _handle = CreateWaitableTimerExW(0, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        if (_handle == 0)
        {
            // Older Windows: fall back to a normal timer with 1 ms system timer resolution.
            _handle = CreateWaitableTimerExW(0, null, 0, TIMER_ALL_ACCESS);
            timeBeginPeriod(1);
            _lowRes = true;
        }
    }

    public void Wait(double ms)
    {
        if (ms <= 0) return;
        long due = -(long)(ms * 10_000); // relative, in 100 ns units
        if (_handle != 0 && SetWaitableTimer(_handle, ref due, 0, 0, 0, false))
            WaitForSingleObject(_handle, INFINITE);
        else
            Thread.Sleep(Math.Max(1, (int)ms));
    }

    public void Dispose()
    {
        if (_handle != 0) CloseHandle(_handle);
        if (_lowRes) timeEndPeriod(1);
    }
}

/// <summary>
/// Runs the animation on its own thread at the display refresh rate and injects the resulting
/// small wheel deltas with SendInput, tagged so our own hook lets them through.
/// </summary>
internal sealed class ScrollEngine : IDisposable
{
    private readonly ScrollAnimator _animator = new();
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<AppSettings> _settings;
    private readonly Thread _thread;
    private readonly INPUT[] _buffer = new INPUT[2];
    private volatile bool _running = true;
    private nint _target;

    public ScrollEngine(Func<AppSettings> settings)
    {
        _settings = settings;
        _thread = new Thread(Run) { IsBackground = true, Name = "Creamyscroller.Engine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public double NowMs => _clock.Elapsed.TotalMilliseconds;

    public double LastAcceleration { get { lock (_gate) return _animator.LastAcceleration; } }

    public void Add(bool horizontal, int delta, ScrollProfile profile, double speed, nint targetWindow)
    {
        lock (_gate)
        {
            if (targetWindow != _target) _animator.Cancel();
            _target = targetWindow;
            _animator.AddImpulse(horizontal, delta, NowMs, profile, speed);
        }
        _wake.Set();
    }

    public void Cancel()
    {
        lock (_gate) _animator.Cancel();
    }

    /// <summary>Refresh rate of the monitor that contains <paramref name="p"/> (each monitor can differ).</summary>
    public static int RefreshRateAt(POINT p)
    {
        try
        {
            var mi = new MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoEx(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), ref mi))
            {
                var dm = new DEVMODE { dmSize = (ushort)System.Runtime.InteropServices.Marshal.SizeOf<DEVMODE>() };
                if (EnumDisplaySettingsW(mi.szDevice, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > 1)
                    return (int)dm.dmDisplayFrequency;
            }
        }
        catch
        {
            // fall through to the primary monitor
        }
        return MonitorRefreshRate();
    }

    public static int RefreshRateUnderCursor() => GetCursorPos(out var p) ? RefreshRateAt(p) : MonitorRefreshRate();

    /// <summary>"DISPLAY1 180 Hz · DISPLAY2 144 Hz" for the diagnostics panel.</summary>
    public static string DescribeMonitors() => string.Join(" · ", Screen.AllScreens.Select(s =>
    {
        var c = new POINT { X = s.Bounds.X + s.Bounds.Width / 2, Y = s.Bounds.Y + s.Bounds.Height / 2 };
        return $"{s.DeviceName.Replace(@"\\.\", "")} {RefreshRateAt(c)} Hz";
    }));

    public static int MonitorRefreshRate()
    {
        var dc = GetDC(0);
        try
        {
            var hz = GetDeviceCaps(dc, VREFRESH);
            return hz > 1 ? hz : 60;
        }
        finally
        {
            ReleaseDC(0, dc);
        }
    }

    private void Run()
    {
        using var timer = new PrecisionTimer();
        while (_running)
        {
            _wake.WaitOne();
            if (!_running) break;

            var s = _settings();
            // FrameRate: -1 = sync to DWM composition (v-sync), 0 = refresh rate of the monitor under the cursor, >0 = fixed.
            var vsync = s.FrameRate < 0;
            var fps = s.FrameRate > 0 ? s.FrameRate : RefreshRateUnderCursor();
            var interval = 1000.0 / Math.Clamp(fps, 30, 1000);
            var next = NowMs;

            while (_running)
            {
                int dv, dh;
                bool active;
                nint target;
                lock (_gate)
                {
                    (dv, dh) = _animator.Step(NowMs);
                    active = _animator.IsActive;
                    target = _target;
                }

                if (s.StopOnWindowChange && active && target != 0 && WindowUnderCursor() != target)
                {
                    Cancel();
                    break;
                }

                Emit(dv, dh);
                if (!active) break;

                if (vsync && DwmFlush() == 0)
                {
                    next = NowMs;
                    continue;
                }

                next += interval;
                var wait = next - NowMs;
                if (wait < -interval) next = NowMs; // we fell behind (system busy): resync
                timer.Wait(wait);
            }
        }
    }

    internal static nint WindowUnderCursor()
    {
        if (!GetCursorPos(out var p)) return 0;
        var w = WindowFromPoint(p);
        return w == 0 ? 0 : GetAncestor(w, GA_ROOT);
    }

    private void Emit(int vertical, int horizontal)
    {
        uint n = 0;
        if (vertical != 0) _buffer[n++] = Wheel(MOUSEEVENTF_WHEEL, vertical);
        if (horizontal != 0) _buffer[n++] = Wheel(MOUSEEVENTF_HWHEEL, horizontal);
        if (n > 0) SendInput(n, _buffer, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
    }

    private static INPUT Wheel(uint flag, int delta) => new()
    {
        type = INPUT_MOUSE,
        mi = new MOUSEINPUT { dwFlags = flag, mouseData = unchecked((uint)delta), dwExtraInfo = InjectedMarker },
    };

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        _thread.Join(500);
        _wake.Dispose();
    }
}
