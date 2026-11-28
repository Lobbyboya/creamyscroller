// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Runtime.InteropServices;
using static Creamyscroller.Native;

namespace Creamyscroller;

internal readonly record struct WheelEvent(bool Horizontal, int Delta, POINT Point, bool Injected);

/// <summary>
/// Global low-level mouse hook on a dedicated thread with its own message loop, so the UI
/// thread can never stall input (Windows silently drops hooks that answer too slowly).
/// </summary>
internal sealed class MouseHook : IDisposable
{
    private const uint WM_REINSTALL = WM_APP + 1;

    private readonly Func<WheelEvent, bool> _onWheel;
    private readonly Action _onButtonDown;
    private readonly LowLevelMouseProc _proc; // kept alive: the GC must not collect the delegate
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private uint _threadId;
    private nint _hook;

    /// <param name="onWheel">Return true to swallow the original event.</param>
    public MouseHook(Func<WheelEvent, bool> onWheel, Action onButtonDown)
    {
        _onWheel = onWheel;
        _onButtonDown = onButtonDown;
        _proc = Callback;
        _thread = new Thread(Run) { IsBackground = true, Name = "Creamyscroller.Hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait(3000);
    }

    public bool IsInstalled => _hook != 0;

    /// <summary>Re-registers the hook (after sleep/unlock, or periodically as a watchdog).</summary>
    public void Reinstall() => PostThreadMessageW(_threadId, WM_REINSTALL, 0, 0);

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        Install();
        _ready.Set();

        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (msg.message == WM_REINSTALL)
            {
                Uninstall();
                Install();
            }
        }
        Uninstall();
    }

    private void Install()
    {
        _hook = SetWindowsHookExW(WH_MOUSE_LL, _proc, GetModuleHandleW(null), 0);
        if (_hook == 0) Log.Write("SetWindowsHookEx falhou: " + Marshal.GetLastWin32Error());
    }

    private void Uninstall()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    private nint Callback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            if (msg is WM_MOUSEWHEEL or WM_MOUSEHWHEEL)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                if (data.dwExtraInfo != InjectedMarker)
                {
                    var delta = (short)(data.mouseData >> 16);
                    var ev = new WheelEvent(msg == WM_MOUSEHWHEEL, delta, data.pt, (data.flags & LLMHF_INJECTED) != 0);
                    try
                    {
                        if (_onWheel(ev)) return 1;
                    }
                    catch (Exception ex)
                    {
                        Log.Write("Erro no hook: " + ex);
                    }
                }
            }
            else if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN)
            {
                try { _onButtonDown(); } catch { /* never block input */ }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        _thread.Join(500);
        _ready.Dispose();
    }
}
