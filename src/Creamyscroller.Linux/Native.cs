// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Runtime.InteropServices;

namespace Creamyscroller.Linux;

/// <summary>evdev / uinput constants and libc interop (x86-64 and arm64 Linux).</summary>
internal static unsafe class LibC
{
    public const int O_RDONLY = 0, O_WRONLY = 1, O_RDWR = 2, O_NONBLOCK = 0x800, O_CLOEXEC = 0x80000;
    public const short POLLIN = 0x1;
    public const int EINTR = 4, EAGAIN = 11, ENODEV = 19;
    public const int CLOCK_MONOTONIC = 1, TIMER_ABSTIME = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd { public int fd; public short events; public short revents; }

    [StructLayout(LayoutKind.Sequential)]
    public struct TimeSpec { public long tv_sec; public long tv_nsec; }

    [DllImport("libc", SetLastError = true)]
    public static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", SetLastError = true)]
    public static extern int close(int fd);
    [DllImport("libc", SetLastError = true)]
    public static extern nint read(int fd, void* buf, nint count);
    [DllImport("libc", SetLastError = true)]
    public static extern nint write(int fd, void* buf, nint count);
    [DllImport("libc", SetLastError = true)]
    public static extern int poll(PollFd* fds, nuint nfds, int timeoutMs);
    [DllImport("libc", SetLastError = true, EntryPoint = "ioctl")]
    public static extern int ioctl(int fd, nuint request, nint arg);
    [DllImport("libc", SetLastError = true, EntryPoint = "ioctl")]
    public static extern int ioctl(int fd, nuint request, void* arg);
    [DllImport("libc")]
    public static extern int clock_gettime(int clock, TimeSpec* ts);
    [DllImport("libc")]
    public static extern int clock_nanosleep(int clock, int flags, TimeSpec* request, TimeSpec* remain);
    [DllImport("libc")]
    public static extern uint geteuid();

    private static nuint Ioc(uint dir, char type, uint nr, uint size) => (nuint)((dir << 30) | (size << 16) | ((uint)type << 8) | nr);
    private static nuint IoR(char type, uint nr, uint size) => Ioc(2, type, nr, size);
    private static nuint IoW(char type, uint nr, uint size) => Ioc(1, type, nr, size);

    // evdev
    public static nuint EVIOCGID => IoR('E', 0x02, 8);
    public static nuint EVIOCGNAME(uint len) => IoR('E', 0x06, len);
    public static nuint EVIOCGPHYS(uint len) => IoR('E', 0x07, len);
    public static nuint EVIOCGPROP(uint len) => IoR('E', 0x09, len);
    public static nuint EVIOCGBIT(uint ev, uint len) => IoR('E', 0x20 + ev, len);
    public static nuint EVIOCGRAB => IoW('E', 0x90, 4);

    // uinput
    public static nuint UI_DEV_CREATE => Ioc(0, 'U', 1, 0);
    public static nuint UI_DEV_DESTROY => Ioc(0, 'U', 2, 0);
    public static nuint UI_DEV_SETUP => IoW('U', 3, (uint)sizeof(UinputSetup));
    public static nuint UI_SET_EVBIT => IoW('U', 100, 4);
    public static nuint UI_SET_KEYBIT => IoW('U', 101, 4);
    public static nuint UI_SET_RELBIT => IoW('U', 102, 4);
    public static nuint UI_SET_MSCBIT => IoW('U', 104, 4);
    public static nuint UI_SET_PHYS => IoW('U', 108, (uint)sizeof(nint));
    public static nuint UI_SET_PROPBIT => IoW('U', 110, 4);

    public static double MonotonicMs()
    {
        TimeSpec ts;
        clock_gettime(CLOCK_MONOTONIC, &ts);
        return ts.tv_sec * 1000.0 + ts.tv_nsec / 1_000_000.0;
    }

    /// <summary>Sleeps until an absolute CLOCK_MONOTONIC time — precise frame pacing without drift.</summary>
    public static void SleepUntilMs(double deadlineMs)
    {
        var ts = new TimeSpec { tv_sec = (long)(deadlineMs / 1000), tv_nsec = (long)(deadlineMs % 1000 * 1_000_000) };
        while (clock_nanosleep(CLOCK_MONOTONIC, TIMER_ABSTIME, &ts, null) == EINTR) { }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct InputEvent
{
    public long Sec, Usec;
    public ushort Type, Code;
    public int Value;

    public InputEvent(ushort type, ushort code, int value)
    {
        Sec = Usec = 0;
        Type = type;
        Code = code;
        Value = value;
    }

    public override string ToString() => $"type={Type} code={Code} value={Value}";
}

[StructLayout(LayoutKind.Sequential)]
internal struct InputId { public ushort Bustype, Vendor, Product, Version; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct UinputSetup
{
    public InputId Id;
    public fixed byte Name[80];
    public uint FfEffectsMax;
}

internal static class Ev
{
    public const ushort EV_SYN = 0, EV_KEY = 1, EV_REL = 2, EV_ABS = 3, EV_MSC = 4;
    public const ushort SYN_REPORT = 0, SYN_DROPPED = 3;
    public const ushort REL_X = 0, REL_Y = 1, REL_HWHEEL = 6, REL_WHEEL = 8, REL_WHEEL_HI_RES = 11, REL_HWHEEL_HI_RES = 12;
    public const ushort BTN_LEFT = 0x110, BTN_RIGHT = 0x111, BTN_MIDDLE = 0x112, BTN_SIDE = 0x113, BTN_EXTRA = 0x114, BTN_TASK = 0x117;
    public const ushort KEY_A = 30, KEY_LEFTCTRL = 29, KEY_LEFTSHIFT = 42, KEY_RIGHTSHIFT = 54, KEY_LEFTALT = 56;
    public const ushort KEY_RIGHTCTRL = 97, KEY_RIGHTALT = 100, KEY_LEFTMETA = 125, KEY_RIGHTMETA = 126;
    public const int KEY_MAX = 0x2ff, REL_MAX = 0x0f, MSC_MAX = 0x07, PROP_MAX = 0x1f, EV_MAX = 0x1f;

    /// <summary>Marks the virtual devices we create, so discovery never grabs its own output.</summary>
    public const string OurPhysPrefix = "creamyscroller/";
}
