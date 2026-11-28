// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Text;
using static Creamyscroller.Native;

namespace Creamyscroller;

/// <summary>Answers "which app is under the cursor" and "is a fullscreen app in front", fast enough for the hook.</summary>
internal sealed class AppFilter
{
    private readonly object _gate = new();
    private readonly Dictionary<uint, (string Name, long Tick)> _names = new();
    private readonly StringBuilder _buf = new(1024);

    public nint RootWindowAt(POINT pt)
    {
        var w = WindowFromPoint(pt);
        return w == 0 ? 0 : GetAncestor(w, GA_ROOT);
    }

    public string? ProcessNameOf(nint window)
    {
        if (window == 0) return null;
        GetWindowThreadProcessId(window, out var pid);
        return pid == 0 ? null : ProcessName(pid);
    }

    public string? ProcessName(uint pid)
    {
        lock (_gate)
        {
            var now = Environment.TickCount64;
            if (_names.TryGetValue(pid, out var hit) && now - hit.Tick < 10_000) return hit.Name;

            string name = "";
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != 0)
            {
                try
                {
                    _buf.Clear();
                    _buf.EnsureCapacity(1024);
                    var size = _buf.Capacity;
                    if (QueryFullProcessImageNameW(h, 0, _buf, ref size))
                        name = Path.GetFileNameWithoutExtension(_buf.ToString(0, size));
                }
                finally
                {
                    CloseHandle(h);
                }
            }

            if (_names.Count > 512) _names.Clear();
            _names[pid] = (name, now);
            return name.Length == 0 ? null : name;
        }
    }

    /// <summary>True when <paramref name="window"/> is the foreground window and covers its whole monitor without being merely maximised.</summary>
    public bool IsFullscreen(nint window)
    {
        if (window == 0 || window != GetForegroundWindow()) return false;
        if (window == GetShellWindow() || window == GetDesktopWindow() || IsZoomed(window)) return false;

        var cls = new StringBuilder(64);
        GetClassNameW(window, cls, cls.Capacity);
        var c = cls.ToString();
        if (c is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        if (!GetWindowRect(window, out var r)) return false;
        var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), ref mi)) return false;
        var m = mi.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public static bool IsListed(IEnumerable<string> list, string? processName) =>
        processName is not null && list.Any(x => SettingsStore.SameApp(x, processName));
}
