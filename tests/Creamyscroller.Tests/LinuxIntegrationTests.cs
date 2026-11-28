// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using Creamyscroller.Linux;

namespace Creamyscroller.Tests;

/// <summary>Runs only on Linux with CREAMY_INTEGRATION=1 and write access to /dev/uinput (CI runs it as root).</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("CREAMY_INTEGRATION") != "1")
            Skip = "Teste de integração: requer Linux, /dev/uinput e CREAMY_INTEGRATION=1";
    }
}

/// <summary>
/// End-to-end through the real kernel: a fake "physical" mouse is created with uinput, the daemon
/// grabs it and mirrors it, and the test reads what the mirror emits.
/// </summary>
public class LinuxIntegrationTests
{
    private static readonly byte[] Empty = new byte[8];

    private static byte[] Bits(int max, params int[] codes)
    {
        var b = new byte[max / 8 + 1];
        foreach (var c in codes) b[c / 8] |= (byte)(1 << (c % 8));
        return b;
    }

    private static UinputDevice FakeMouse(string name, bool hiRes) => UinputDevice.Create(
        name, new InputId { Bustype = 0x03, Vendor = 0x1234, Product = 0x5678, Version = 1 }, "fake/" + name,
        Bits(Ev.EV_MAX, Ev.EV_SYN, Ev.EV_KEY, Ev.EV_REL),
        Bits(Ev.KEY_MAX, Ev.BTN_LEFT, Ev.BTN_RIGHT, Ev.BTN_MIDDLE),
        hiRes
            ? Bits(Ev.REL_MAX, Ev.REL_X, Ev.REL_Y, Ev.REL_WHEEL, Ev.REL_WHEEL_HI_RES, Ev.REL_HWHEEL, Ev.REL_HWHEEL_HI_RES)
            : Bits(Ev.REL_MAX, Ev.REL_X, Ev.REL_Y, Ev.REL_WHEEL, Ev.REL_HWHEEL),
        Empty, Empty);

    private static EvdevDevice WaitForMirror(string name)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var path in EvdevDevice.EventNodes())
            {
                var d = EvdevDevice.Open(path, out _);
                if (d == null) continue;
                if (d.IsOurs && d.Name == name) return d;
                d.Dispose();
            }
            Thread.Sleep(100);
        }
        throw new TimeoutException("o daemon não criou o mouse virtual");
    }

    private static List<InputEvent> Collect(EvdevDevice d, int ms)
    {
        var all = new List<InputEvent>();
        var buf = new InputEvent[256];
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < end)
        {
            var n = d.Read(buf, 50);
            for (var i = 0; i < n; i++) all.Add(buf[i]);
        }
        return all;
    }

    private static void Send(UinputDevice dev, params (ushort Type, ushort Code, int Value)[] events)
    {
        var list = events.Select(e => new InputEvent(e.Type, e.Code, e.Value)).ToList();
        list.Add(new InputEvent(Ev.EV_SYN, Ev.SYN_REPORT, 0));
        dev.Write(list.ToArray());
    }

    private static (UinputDevice Fake, Daemon Daemon, EvdevDevice Mirror) Start(string name, bool hiRes, LinuxConfig cfg)
    {
        var fake = FakeMouse(name, hiRes);
        Thread.Sleep(300); // let udev create the node
        cfg.IncludeDevices.Add(name);
        var daemon = new Daemon(() => cfg);
        daemon.Start();
        var mirror = WaitForMirror(name);
        Thread.Sleep(200);
        Collect(mirror, 100); // drain
        return (fake, daemon, mirror);
    }

    [IntegrationFact]
    public void One_notch_becomes_a_smooth_stream_of_hi_res_events_with_exact_total()
    {
        var cfg = new LinuxConfig { FrameRate = 180, LibinputCompensation = false, Profile = new ScrollProfile { StepSize = 240 } };
        var (fake, daemon, mirror) = Start("Creamy Test Mouse A", hiRes: true, cfg);
        using (fake) using (daemon) using (mirror)
        {
            Send(fake, (Ev.EV_REL, Ev.REL_WHEEL, 1), (Ev.EV_REL, Ev.REL_WHEEL_HI_RES, 120));
            var ev = Collect(mirror, 1200);
            var hi = ev.Where(e => e.Type == Ev.EV_REL && e.Code == Ev.REL_WHEEL_HI_RES).ToList();
            var lo = ev.Where(e => e.Type == Ev.EV_REL && e.Code == Ev.REL_WHEEL).Sum(e => e.Value);
            Assert.Equal(240, hi.Sum(e => e.Value));
            Assert.True(hi.Count >= 20, $"apenas {hi.Count} eventos — não está suave");
            Assert.Equal(2, lo); // legacy clicks: one per 120 hi-res units
        }
    }

    [IntegrationFact]
    public void Pointer_motion_and_buttons_pass_through_untouched()
    {
        var cfg = new LinuxConfig { FrameRate = 120 };
        var (fake, daemon, mirror) = Start("Creamy Test Mouse B", hiRes: true, cfg);
        using (fake) using (daemon) using (mirror)
        {
            Send(fake, (Ev.EV_REL, Ev.REL_X, 7), (Ev.EV_REL, Ev.REL_Y, -3));
            Send(fake, (Ev.EV_KEY, Ev.BTN_LEFT, 1));
            Send(fake, (Ev.EV_KEY, Ev.BTN_LEFT, 0));
            var ev = Collect(mirror, 400);
            Assert.Contains(ev, e => e.Type == Ev.EV_REL && e.Code == Ev.REL_X && e.Value == 7);
            Assert.Contains(ev, e => e.Type == Ev.EV_REL && e.Code == Ev.REL_Y && e.Value == -3);
            Assert.Contains(ev, e => e.Type == Ev.EV_KEY && e.Code == Ev.BTN_LEFT && e.Value == 1);
            Assert.Contains(ev, e => e.Type == Ev.EV_KEY && e.Code == Ev.BTN_LEFT && e.Value == 0);
        }
    }

    [IntegrationFact]
    public void Low_res_mice_are_smoothed_too_and_compensation_front_loads_the_start()
    {
        var cfg = new LinuxConfig { FrameRate = 180, LibinputCompensation = true, LibinputThreshold = 60 };
        var (fake, daemon, mirror) = Start("Creamy Test Mouse C", hiRes: false, cfg);
        using (fake) using (daemon) using (mirror)
        {
            Send(fake, (Ev.EV_REL, Ev.REL_WHEEL, -1));
            var hi = Collect(mirror, 1200).Where(e => e.Type == Ev.EV_REL && e.Code == Ev.REL_WHEEL_HI_RES).Select(e => e.Value).ToList();
            Assert.Equal(-95, hi.Sum());
            Assert.True(hi[0] <= -60, $"primeiro evento {hi[0]}: compensação do libinput não aplicada");
            Assert.All(hi, v => Assert.True(v < 0, "nunca deve inverter a direção"));
        }
    }

    [IntegrationFact]
    public void Disabled_config_leaves_the_mouse_alone()
    {
        var cfg = new LinuxConfig { Enabled = false };
        var fake = FakeMouse("Creamy Test Mouse D", hiRes: true);
        Thread.Sleep(300);
        cfg.IncludeDevices.Add("Creamy Test Mouse D");
        using var daemon = new Daemon(() => cfg);
        daemon.Start();
        Thread.Sleep(1500);
        var mirrors = EvdevDevice.EventNodes().Select(p => EvdevDevice.Open(p, out _)).Where(d => d != null).ToList();
        try
        {
            Assert.DoesNotContain(mirrors, d => d!.IsOurs && d.Name == "Creamy Test Mouse D");
        }
        finally
        {
            foreach (var d in mirrors) d!.Dispose();
            fake.Dispose();
        }
    }
}
