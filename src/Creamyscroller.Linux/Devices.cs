// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Runtime.InteropServices;
using System.Text;
using static Creamyscroller.Linux.LibC;

namespace Creamyscroller.Linux;

/// <summary>An opened /dev/input/event* node with its capabilities.</summary>
internal sealed unsafe class EvdevDevice : IDisposable
{
    public string Path { get; }
    public int Fd { get; private set; }
    public string Name { get; private set; } = "";
    public string Phys { get; private set; } = "";
    public InputId Id { get; private set; }
    public byte[] EvBits { get; private set; } = [];
    public byte[] KeyBits { get; private set; } = [];
    public byte[] RelBits { get; private set; } = [];
    public byte[] MscBits { get; private set; } = [];
    public byte[] PropBits { get; private set; } = [];
    public bool Grabbed { get; private set; }

    private EvdevDevice(string path, int fd)
    {
        Path = path;
        Fd = fd;
    }

    public static EvdevDevice? Open(string path, out int errno)
    {
        var fd = open(path, O_RDONLY | O_NONBLOCK | O_CLOEXEC);
        errno = fd < 0 ? Marshal.GetLastPInvokeError() : 0;
        if (fd < 0) return null;
        var d = new EvdevDevice(path, fd);
        d.Query();
        return d;
    }

    public static IEnumerable<string> EventNodes() =>
        Directory.Exists("/dev/input")
            ? Directory.GetFiles("/dev/input", "event*").OrderBy(p => int.TryParse(p.AsSpan(16), out var n) ? n : 0)
            : [];

    private void Query()
    {
        Name = QueryString(EVIOCGNAME(256));
        Phys = QueryString(EVIOCGPHYS(256));
        InputId id;
        if (ioctl(Fd, EVIOCGID, &id) >= 0) Id = id;
        EvBits = QueryBits(0, Ev.EV_MAX);
        KeyBits = QueryBits(Ev.EV_KEY, Ev.KEY_MAX);
        RelBits = QueryBits(Ev.EV_REL, Ev.REL_MAX);
        MscBits = QueryBits(Ev.EV_MSC, Ev.MSC_MAX);
        var props = new byte[Ev.PROP_MAX / 8 + 1];
        fixed (byte* p = props) ioctl(Fd, EVIOCGPROP((uint)props.Length), p);
        PropBits = props;
    }

    private string QueryString(nuint request)
    {
        var buf = stackalloc byte[256];
        var n = ioctl(Fd, request, buf);
        if (n <= 0) return "";
        var len = 0;
        while (len < n && buf[len] != 0) len++;
        return Encoding.UTF8.GetString(buf, len);
    }

    private byte[] QueryBits(uint ev, int max)
    {
        var bits = new byte[max / 8 + 1];
        fixed (byte* p = bits) ioctl(Fd, EVIOCGBIT(ev, (uint)bits.Length), p);
        return bits;
    }

    public static bool Has(byte[] bits, int code) => code / 8 < bits.Length && (bits[code / 8] & (1 << (code % 8))) != 0;

    public bool HasRel(int code) => Has(EvBits, Ev.EV_REL) && Has(RelBits, code);
    public bool HasHiResWheel => HasRel(Ev.REL_WHEEL_HI_RES);
    public bool HasHiResHWheel => HasRel(Ev.REL_HWHEEL_HI_RES);

    public bool IsOurs => Phys.StartsWith(Ev.OurPhysPrefix, StringComparison.Ordinal);

    /// <summary>A pointing device with a scroll wheel (mice, trackballs). Touchpads report ABS axes and are left alone.</summary>
    public bool IsWheelMouse => !IsOurs && HasRel(Ev.REL_X) && HasRel(Ev.REL_Y) && (HasRel(Ev.REL_WHEEL) || HasRel(Ev.REL_WHEEL_HI_RES));

    public bool IsKeyboard => !IsOurs && Has(EvBits, Ev.EV_KEY) && Has(KeyBits, Ev.KEY_A) && Has(KeyBits, Ev.KEY_LEFTSHIFT);

    public string IdString => $"{Id.Vendor:x4}:{Id.Product:x4}";

    public bool Grab(bool on)
    {
        if (ioctl(Fd, EVIOCGRAB, on ? 1 : 0) < 0) return false;
        Grabbed = on;
        return true;
    }

    /// <summary>Waits up to <paramref name="timeoutMs"/> and reads available events. Returns -1 when the device is gone.</summary>
    public int Read(InputEvent[] buffer, int timeoutMs)
    {
        var pfd = new PollFd { fd = Fd, events = POLLIN };
        var r = poll(&pfd, 1, timeoutMs);
        if (r < 0) return Marshal.GetLastPInvokeError() == EINTR ? 0 : -1;
        if (r == 0) return 0;
        if ((pfd.revents & ~POLLIN) != 0 && (pfd.revents & POLLIN) == 0) return -1; // POLLERR/POLLHUP: unplugged
        fixed (InputEvent* p = buffer)
        {
            var n = read(Fd, p, buffer.Length * sizeof(InputEvent));
            if (n < 0)
            {
                var e = Marshal.GetLastPInvokeError();
                return e is EAGAIN or EINTR ? 0 : -1;
            }
            return (int)(n / sizeof(InputEvent));
        }
    }

    public void Dispose()
    {
        if (Fd < 0) return;
        if (Grabbed) Grab(false);
        close(Fd);
        Fd = -1;
    }
}

/// <summary>A virtual input device created through /dev/uinput.</summary>
internal sealed unsafe class UinputDevice : IDisposable
{
    private readonly object _gate = new();
    private int _fd;

    public string Name { get; }

    private UinputDevice(int fd, string name)
    {
        _fd = fd;
        Name = name;
    }

    /// <summary>Creates a device with the given capability bitmaps (missing ones can be forced with <paramref name="extraRel"/>).</summary>
    public static UinputDevice Create(string name, InputId id, string phys,
        byte[] evBits, byte[] keyBits, byte[] relBits, byte[] mscBits, byte[] propBits, params int[] extraRel)
    {
        var fd = open("/dev/uinput", O_WRONLY | O_NONBLOCK | O_CLOEXEC);
        if (fd < 0)
            throw new IOException($"Não foi possível abrir /dev/uinput (errno {Marshal.GetLastPInvokeError()}). Rode 'creamyscroller doctor'.");

        try
        {
            void Set(nuint req, int code)
            {
                if (ioctl(fd, req, code) < 0) throw new IOException($"ioctl uinput falhou para código {code} (errno {Marshal.GetLastPInvokeError()})");
            }

            for (var ev = 0; ev <= Ev.EV_MAX; ev++)
                if (EvdevDevice.Has(evBits, ev) && ev is Ev.EV_KEY or Ev.EV_REL or Ev.EV_MSC) Set(UI_SET_EVBIT, ev);
            Set(UI_SET_EVBIT, Ev.EV_SYN);
            Set(UI_SET_EVBIT, Ev.EV_REL);
            for (var k = 0; k <= Ev.KEY_MAX; k++) if (EvdevDevice.Has(keyBits, k)) Set(UI_SET_KEYBIT, k);
            for (var r = 0; r <= Ev.REL_MAX; r++) if (EvdevDevice.Has(relBits, r) || extraRel.Contains(r)) Set(UI_SET_RELBIT, r);
            for (var m = 0; m <= Ev.MSC_MAX; m++) if (EvdevDevice.Has(mscBits, m)) Set(UI_SET_MSCBIT, m);
            for (var p = 0; p <= Ev.PROP_MAX; p++) if (EvdevDevice.Has(propBits, p)) Set(UI_SET_PROPBIT, p);

            var physPtr = Marshal.StringToCoTaskMemUTF8(phys);
            try { ioctl(fd, UI_SET_PHYS, (void*)physPtr); }
            finally { Marshal.FreeCoTaskMem(physPtr); }

            var setup = new UinputSetup { Id = id };
            var bytes = Encoding.UTF8.GetBytes(name);
            for (var i = 0; i < Math.Min(bytes.Length, 79); i++) setup.Name[i] = bytes[i];
            if (ioctl(fd, UI_DEV_SETUP, &setup) < 0) throw new IOException($"UI_DEV_SETUP falhou (errno {Marshal.GetLastPInvokeError()})");
            if (ioctl(fd, UI_DEV_CREATE, 0) < 0) throw new IOException($"UI_DEV_CREATE falhou (errno {Marshal.GetLastPInvokeError()})");
            return new UinputDevice(fd, name);
        }
        catch
        {
            close(fd);
            throw;
        }
    }

    /// <summary>Writes a batch of events atomically (one syscall). Include your own SYN_REPORT.</summary>
    public void Write(ReadOnlySpan<InputEvent> events)
    {
        if (events.IsEmpty) return;
        lock (_gate)
        {
            if (_fd < 0) return;
            fixed (InputEvent* p = events) write(_fd, p, events.Length * sizeof(InputEvent));
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_fd < 0) return;
            ioctl(_fd, UI_DEV_DESTROY, 0);
            close(_fd);
            _fd = -1;
        }
    }
}
