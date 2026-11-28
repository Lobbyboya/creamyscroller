// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using Creamyscroller;

namespace Creamyscroller.Tests;

public class ScrollAnimatorTests
{
    /// <summary>The original Windows defaults most of these tests were written against.</summary>
    internal static ScrollProfile Classic(Action<ScrollProfile>? tweak = null)
    {
        var p = new ScrollProfile { StepSize = 120, AnimationTimeMs = 400, AccelerationDeltaMs = 50, AccelerationMax = 3, Easing = Easing.Pulse };
        tweak?.Invoke(p);
        return p;
    }

    internal static (int V, int H, int Frames) RunToEnd(ScrollAnimator a, double start, double frameMs = 1000.0 / 180)
    {
        int v = 0, h = 0, frames = 0;
        for (var t = start; a.IsActive && frames < 100_000; t += frameMs, frames++)
        {
            var (dv, dh) = a.Step(t);
            v += dv;
            h += dh;
        }
        return (v, h, frames);
    }

    [Theory]
    [InlineData(Easing.Pulse)]
    [InlineData(Easing.EaseOutCubic)]
    [InlineData(Easing.EaseOutQuint)]
    [InlineData(Easing.EaseOutExpo)]
    [InlineData(Easing.EaseOutCirc)]
    [InlineData(Easing.Linear)]
    public void One_notch_travels_exactly_one_step_for_every_curve(Easing easing)
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, Classic(p => p.Easing = easing));
        Assert.Equal(120, RunToEnd(a, 0).V);
    }

    [Fact]
    public void Movement_is_spread_over_many_frames_not_one_jump()
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, -120, 0, Classic());
        var (v, _, frames) = RunToEnd(a, 0);
        Assert.Equal(-120, v);
        Assert.InRange(frames, 55, 80); // ~400 ms at 180 Hz
    }

    [Fact]
    public void Fast_consecutive_notches_accelerate_but_respect_the_cap()
    {
        var p = Classic();
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, p);
        a.AddImpulse(false, 120, 5, p); // 5 ms later: raw factor 5.5, capped at 3
        Assert.Equal(3, a.LastAcceleration, 3);
        Assert.Equal(120 + 360, RunToEnd(a, 5).V);
    }

    [Fact]
    public void Slow_notches_do_not_accelerate()
    {
        var p = Classic();
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, p);
        a.AddImpulse(false, 120, 200, p);
        Assert.Equal(1, a.LastAcceleration);
    }

    [Fact]
    public void Reversing_direction_cancels_the_glide()
    {
        var p = Classic();
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, p);
        a.AddImpulse(false, 120, 10, p);
        a.Step(30);
        a.AddImpulse(false, -120, 40, p);
        var (v, _, _) = RunToEnd(a, 40);
        Assert.Equal(-120, v);
    }

    [Fact]
    public void Step_size_and_speed_multiplier_scale_distance()
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, Classic(p => p.StepSize = 240), speed: 0.5);
        Assert.Equal(120, RunToEnd(a, 0).V);
    }

    [Fact]
    public void Horizontal_axis_is_independent_and_uses_its_multiplier()
    {
        var p = Classic(x => x.HorizontalMultiplier = 2);
        var a = new ScrollAnimator();
        a.AddImpulse(true, 120, 0, p);
        a.AddImpulse(false, -120, 0, p);
        var (v, h, _) = RunToEnd(a, 0);
        Assert.Equal(-120, v);
        Assert.Equal(240, h);
    }

    [Fact]
    public void Min_chunk_only_emits_multiples_of_the_chunk()
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, Classic(p => { p.MinChunk = 40; p.StepSize = 240; }));
        var total = 0;
        for (double t = 0; a.IsActive; t += 5)
        {
            var (dv, _) = a.Step(t);
            Assert.Equal(0, dv % 40);
            total += dv;
        }
        Assert.Equal(240, total);
    }

    [Theory]
    [InlineData(Easing.Pulse)]
    [InlineData(Easing.EaseOutCubic)]
    [InlineData(Easing.EaseOutQuint)]
    [InlineData(Easing.EaseOutExpo)]
    public void Easing_curves_are_monotonic_and_normalised(Easing easing)
    {
        double prev = 0;
        for (var i = 1; i <= 1000; i++)
        {
            var v = EasingFunctions.Apply(easing, i / 1000.0, 4);
            Assert.True(v >= prev - 1e-12, $"not monotonic at {i}");
            prev = v;
        }
        Assert.Equal(1, prev, 9);
    }

    [Theory]
    [InlineData(Easing.EaseOutQuint, 600)]
    [InlineData(Easing.EaseOutExpo, 650)]
    [InlineData(Easing.Pulse, 400)]
    public void Glide_ends_without_a_long_dribbling_tail(Easing easing, int duration)
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, new ScrollProfile { Easing = easing, AnimationTimeMs = duration, StepSize = 95 });
        var times = new List<double>();
        var total = 0;
        for (double t = 0; a.IsActive; t += 1000 / 180.0)
        {
            var (dv, _) = a.Step(t);
            if (dv != 0) { times.Add(t); total += dv; }
        }
        Assert.Equal(95, total);
        var gaps = times.Zip(times.Skip(1), (x, y) => y - x);
        Assert.True(gaps.Max() < 60, $"longest gap {gaps.Max():0} ms");
    }

    [Fact]
    public void Default_profile_is_the_macos_feel()
    {
        var d = new ScrollProfile();
        var mac = Presets.Find("macos")!;
        Assert.Equal((mac.StepSize, mac.AnimationTimeMs, mac.Easing, mac.AccelerationMax), (d.StepSize, d.AnimationTimeMs, d.Easing, d.AccelerationMax));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Prepaying_keeps_the_total_exact_and_never_steps_backwards(int sign)
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, sign * 120, 0, new ScrollProfile());
        var first = a.Step(10).Vertical;
        a.Prepay(false, sign * 60);
        var total = first + sign * 60;
        for (double t = 15; a.IsActive; t += 1000 / 180.0)
        {
            var (dv, _) = a.Step(t);
            Assert.True(dv == 0 || Math.Sign(dv) == sign, $"stepped backwards: {dv}");
            total += dv;
        }
        Assert.Equal(sign * 95, total);
    }

    [Fact]
    public void Pending_reports_the_distance_left()
    {
        var a = new ScrollAnimator();
        a.AddImpulse(false, 120, 0, new ScrollProfile());
        Assert.Equal(95, a.Pending(false), 6);
        a.Step(100);
        Assert.InRange(a.Pending(false), 0, 94);
    }

    [Fact]
    public void Apply_feel_keeps_direction_choices()
    {
        var p = new ScrollProfile { ReverseVertical = true, SmoothHorizontal = false };
        p.ApplyFeel(Presets.Find("responsive")!);
        Assert.True(p.ReverseVertical);
        Assert.False(p.SmoothHorizontal);
        Assert.Equal(250, p.AnimationTimeMs);
    }
}
