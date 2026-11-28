// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

namespace Creamyscroller.Linux;

/// <summary>
/// Animation thread: turns impulses into REL_WHEEL_HI_RES events at the display refresh rate,
/// plus the legacy REL_WHEEL clicks (one per 120 units) exactly like a real hi-res mouse does.
/// </summary>
internal sealed class LinuxScrollEngine : IDisposable
{
    private const double FreshScrollGapMs = 450; // libinput resets its wheel state after ~500 ms idle

    private readonly ScrollAnimator _animator = new();
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Func<LinuxConfig> _config;
    private readonly Func<int> _frameRate;
    private readonly Thread _thread;
    private readonly InputEvent[] _frame = new InputEvent[5];
    private volatile bool _running = true;
    private UinputDevice? _target;
    private int _loResV, _loResH;
    private double _lastEmitV = double.NegativeInfinity, _lastEmitH = double.NegativeInfinity;

    public LinuxScrollEngine(Func<LinuxConfig> config, Func<int> frameRate)
    {
        _config = config;
        _frameRate = frameRate;
        _thread = new Thread(Run) { IsBackground = true, Name = "creamyscroller-engine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public long Emitted;

    public void Add(UinputDevice target, bool horizontal, int delta, ScrollProfile profile, double speed)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(target, _target))
            {
                _animator.Cancel();
                _loResV = _loResH = 0;
            }
            _target = target;
            _animator.AddImpulse(horizontal, delta, LibC.MonotonicMs(), profile, speed);
        }
        _wake.Set();
    }

    public void Cancel()
    {
        lock (_gate) _animator.Cancel();
    }

    /// <summary>Forget a device that is going away.</summary>
    public void Detach(UinputDevice device)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(device, _target)) return;
            _animator.Cancel();
            _target = null;
        }
    }

    private void Run()
    {
        while (_running)
        {
            _wake.WaitOne();
            if (!_running) break;

            var interval = 1000.0 / Math.Clamp(_frameRate(), 30, 1000);
            var next = LibC.MonotonicMs();

            while (_running)
            {
                int dv, dh;
                bool active;
                UinputDevice? target;
                var cfg = _config();
                lock (_gate)
                {
                    var now = LibC.MonotonicMs();
                    (dv, dh) = _animator.Step(now);
                    if (cfg.LibinputCompensation)
                    {
                        dv = Compensate(false, dv, now, cfg.LibinputThreshold, ref _lastEmitV);
                        dh = Compensate(true, dh, now, cfg.LibinputThreshold, ref _lastEmitH);
                    }
                    active = _animator.IsActive;
                    target = _target;
                }

                if (target != null) Emit(target, dv, dh);
                if (!active) break;

                next += interval;
                var now2 = LibC.MonotonicMs();
                if (next < now2 - interval) next = now2;
                LibC.SleepUntilMs(next);
            }
        }
    }

    /// <summary>On the first frame of a fresh scroll, deliver libinput's accumulation threshold at once.</summary>
    private int Compensate(bool horizontal, int emit, double now, int threshold, ref double lastEmit)
    {
        if (emit == 0) return 0;
        if (now - lastEmit > FreshScrollGapMs && threshold > 0)
        {
            var sign = Math.Sign(emit);
            var available = Math.Abs(_animator.Pending(horizontal)) + Math.Abs(emit);
            var boosted = (int)Math.Min(Math.Max(Math.Abs(emit), threshold), available);
            var extra = boosted - Math.Abs(emit);
            if (extra > 0) _animator.Prepay(horizontal, sign * extra);
            emit = sign * boosted;
        }
        lastEmit = now;
        return emit;
    }

    private void Emit(UinputDevice target, int dv, int dh)
    {
        if (dv == 0 && dh == 0) return;
        var n = 0;
        if (dv != 0)
        {
            _frame[n++] = new InputEvent(Ev.EV_REL, Ev.REL_WHEEL_HI_RES, dv);
            var clicks = Clicks(ref _loResV, dv);
            if (clicks != 0) _frame[n++] = new InputEvent(Ev.EV_REL, Ev.REL_WHEEL, clicks);
        }
        if (dh != 0)
        {
            _frame[n++] = new InputEvent(Ev.EV_REL, Ev.REL_HWHEEL_HI_RES, dh);
            var clicks = Clicks(ref _loResH, dh);
            if (clicks != 0) _frame[n++] = new InputEvent(Ev.EV_REL, Ev.REL_HWHEEL, clicks);
        }
        _frame[n++] = new InputEvent(Ev.EV_SYN, Ev.SYN_REPORT, 0);
        target.Write(_frame.AsSpan(0, n));
        Interlocked.Increment(ref Emitted);
    }

    /// <summary>Legacy clients only read REL_WHEEL: emit one click per 120 accumulated hi-res units.</summary>
    private static int Clicks(ref int acc, int hiRes)
    {
        if (Math.Sign(acc) == -Math.Sign(hiRes)) acc = 0;
        acc += hiRes;
        var clicks = acc / 120;
        acc -= clicks * 120;
        return clicks;
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        _thread.Join(500);
        _wake.Dispose();
    }
}

/// <summary>Detects the refresh rate to animate at (Wayland has no universal API, so ask the compositor tools).</summary>
internal static class RefreshRate
{
    public static (int Hz, string Source) Detect()
    {
        foreach (var (probe, name) in new (Func<int?>, string)[]
                 {
                     (Hyprland, "hyprctl"), (KScreen, "kscreen-doctor"), (Wlr, "wlr-randr"), (Xrandr, "xrandr"),
                 })
        {
            try
            {
                if (probe() is int hz and > 1) return (hz, name);
            }
            catch
            {
                // tool missing or unexpected output: try the next one
            }
        }
        return (144, "padrão (não detectado)");
    }

    private static string? Run(string file, string args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = System.Diagnostics.Process.Start(psi);
        if (p == null) return null;
        var output = p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return null; }
        return p.ExitCode == 0 ? output : null;
    }

    private static IEnumerable<double> Numbers(string text, string pattern) =>
        System.Text.RegularExpressions.Regex.Matches(text, pattern)
            .Select(m => double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

    private static int? Max(IEnumerable<double> values)
    {
        var list = values.Where(v => v is > 1 and < 1000).ToList();
        return list.Count == 0 ? null : (int)Math.Round(list.Max());
    }

    private static int? Hyprland() => Run("hyprctl", "monitors") is { } o ? Max(Numbers(o, @"@([\d.]+) at")) : null;

    private static int? KScreen()
    {
        // kscreen-doctor -o marks the active mode with '*', e.g. "3440x1440@180*!"
        var o = Run("kscreen-doctor", "-o");
        if (o == null) return null;
        o = System.Text.RegularExpressions.Regex.Replace(o, @"\x1B\[[0-9;]*m", "");
        return Max(Numbers(o, @"\d+x\d+@([\d.]+)\*"));
    }

    private static int? Wlr() => Run("wlr-randr", "") is { } o ? Max(Numbers(o, @"px, ([\d.]+) Hz \(.*current")) : null;

    private static int? Xrandr() => Run("xrandr", "--current") is { } o ? Max(Numbers(o, @"([\d.]+)\*")) : null;
}
