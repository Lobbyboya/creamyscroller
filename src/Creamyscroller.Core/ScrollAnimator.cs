// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

namespace Creamyscroller;

public static class EasingFunctions
{
    /// <summary>Maps animation progress t in [0,1] to distance progress in [0,1].</summary>
    public static double Apply(Easing easing, double t, double pulseScale)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        return easing switch
        {
            Easing.Pulse => Pulse(t, pulseScale),
            Easing.EaseOutCubic => 1 - Math.Pow(1 - t, 3),
            Easing.EaseOutQuint => 1 - Math.Pow(1 - t, 5),
            Easing.EaseOutExpo => (1 - Math.Pow(2, -10 * t)) / (1 - Math.Pow(2, -10)),
            Easing.EaseOutCirc => Math.Sqrt(1 - Math.Pow(t - 1, 2)),
            _ => t,
        };
    }

    /// <summary>
    /// Viscous-fluid curve: a short push followed by an exponential glide, normalised so f(1) = 1.
    /// This is what gives the "momentum" feel of trackpad scrolling.
    /// </summary>
    public static double Pulse(double t, double scale)
    {
        scale = Math.Max(0.5, scale);
        return RawPulse(t * scale) / RawPulse(scale);
    }

    private static double RawPulse(double x)
    {
        if (x < 1) return x - (1 - Math.Exp(-x));
        var start = Math.Exp(-1);
        return start + (1 - Math.Exp(-(x - 1))) * (1 - start);
    }
}

/// <summary>
/// Pure, clock-injected scroll animation. Each wheel notch becomes an impulse that is spread
/// over time by an easing curve; overlapping impulses add up. Thread-unsafe by design: the
/// engine owns the locking.
/// </summary>
public sealed class ScrollAnimator
{
    private sealed class Impulse
    {
        public double Total, Start, Duration, Done, PulseScale;
        public Easing Easing;
    }

    private sealed class Axis
    {
        public readonly List<Impulse> Impulses = new();
        public double Remainder;
        public double LastInput = double.NegativeInfinity;
        public int LastSign;
        public int MinChunk = 1;

        public void Clear()
        {
            Impulses.Clear();
            Remainder = 0;
            LastInput = double.NegativeInfinity;
            LastSign = 0;
        }
    }

    /// <summary>Remaining distance (wheel units) below which the glide is finished at once.</summary>
    public const double SettleThreshold = 2.5;

    private readonly Axis _vertical = new(), _horizontal = new();

    public bool IsActive => _vertical.Impulses.Count > 0 || _horizontal.Impulses.Count > 0;

    /// <summary>Last acceleration multiplier applied (for diagnostics).</summary>
    public double LastAcceleration { get; private set; } = 1;

    /// <param name="delta">Wheel delta, already sign-adjusted (reverse/shift) by the caller.</param>
    /// <param name="speed">Extra multiplier from the fast/slow keys.</param>
    public void AddImpulse(bool horizontal, int delta, double nowMs, ScrollProfile p, double speed = 1)
    {
        if (delta == 0) return;
        var axis = horizontal ? _horizontal : _vertical;
        var sign = Math.Sign(delta);

        // Reversing direction stops the glide immediately, like a finger touching a trackpad.
        if (sign != axis.LastSign) axis.Clear();

        var distance = delta / 120.0 * p.StepSize * speed;
        if (horizontal) distance *= p.HorizontalMultiplier;

        var elapsed = nowMs - axis.LastInput;
        var factor = 1.0;
        if (p.AccelerationMax > 1 && elapsed < p.AccelerationDeltaMs)
        {
            factor = (1 + p.AccelerationDeltaMs / Math.Max(elapsed, 1)) / 2;
            factor = Math.Clamp(factor, 1, p.AccelerationMax);
        }
        distance *= factor;
        LastAcceleration = factor;

        axis.LastInput = nowMs;
        axis.LastSign = sign;
        axis.MinChunk = Math.Clamp(p.MinChunk, 1, 120);
        axis.Impulses.Add(new Impulse
        {
            Total = distance,
            Start = nowMs,
            Duration = Math.Max(1, p.AnimationTimeMs),
            Easing = p.Easing,
            PulseScale = p.PulseScale,
        });
    }

    /// <summary>Advances the animation to <paramref name="nowMs"/> and returns whole wheel deltas to emit.</summary>
    public (int Vertical, int Horizontal) Step(double nowMs) => (StepAxis(_vertical, nowMs), StepAxis(_horizontal, nowMs));

    /// <summary>Distance (wheel units) still to be emitted on an axis.</summary>
    public double Pending(bool horizontal)
    {
        var a = horizontal ? _horizontal : _vertical;
        var left = a.Remainder;
        foreach (var imp in a.Impulses) left += imp.Total * (1 - imp.Done);
        return left;
    }

    /// <summary>
    /// Records that <paramref name="units"/> were delivered ahead of the curve; later frames emit
    /// that much less, so the total stays exact. Never causes a step backwards.
    /// </summary>
    public void Prepay(bool horizontal, int units)
    {
        var a = horizontal ? _horizontal : _vertical;
        a.Remainder -= units;
    }

    public void Cancel()
    {
        _vertical.Clear();
        _horizontal.Clear();
    }

    private static int StepAxis(Axis a, double now)
    {
        if (a.Impulses.Count == 0) return 0;

        double moved = 0;
        for (var i = a.Impulses.Count - 1; i >= 0; i--)
        {
            var imp = a.Impulses[i];
            var t = (now - imp.Start) / imp.Duration;
            var progress = EasingFunctions.Apply(imp.Easing, t, imp.PulseScale);
            moved += imp.Total * (progress - imp.Done);
            imp.Done = progress;
            if (t >= 1) a.Impulses.RemoveAt(i);
        }

        a.Remainder += moved;

        // Settle: once less than ~2 px is left, deliver it now instead of dribbling single units
        // for hundreds of ms after the motion already looks finished (very visible at 144–240 Hz).
        if (a.Impulses.Count > 0)
        {
            double left = 0;
            foreach (var imp in a.Impulses) left += imp.Total * (1 - imp.Done);
            if (Math.Abs(left) < SettleThreshold * Math.Max(1, a.MinChunk) && a.Impulses.All(i => now - i.Start > i.Duration * 0.25))
            {
                a.Remainder += left;
                a.Impulses.Clear();
            }
        }

        var finished = a.Impulses.Count == 0;

        int emit;
        if (finished)
        {
            // Flush what is left so the total distance always matches the notches scrolled.
            emit = (int)Math.Round(a.Remainder);
            if (a.MinChunk > 1) emit = (int)Math.Round(a.Remainder / a.MinChunk) * a.MinChunk;
            a.Remainder = 0;
        }
        else if (a.MinChunk > 1)
        {
            emit = (int)Math.Truncate(a.Remainder / a.MinChunk) * a.MinChunk;
            a.Remainder -= emit;
        }
        else
        {
            emit = (int)Math.Truncate(a.Remainder);
            a.Remainder -= emit;
        }

        // A prepaid axis "owes" distance: hold still instead of stepping backwards.
        if (a.LastSign != 0 && Math.Sign(emit) == -a.LastSign)
        {
            if (!finished) a.Remainder += emit;
            emit = 0;
        }
        return emit;
    }
}
