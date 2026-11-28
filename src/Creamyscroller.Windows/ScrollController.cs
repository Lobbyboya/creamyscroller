// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using static Creamyscroller.Native;

namespace Creamyscroller;

/// <summary>Glues hook, filters and engine together and decides, per wheel event, whether to smooth it.</summary>
internal sealed class ScrollController : IDisposable
{
    private readonly SettingsStore _store;
    private readonly AppFilter _filter = new();
    private readonly ScrollEngine _engine;
    private readonly MouseHook _hook;

    public ScrollController(SettingsStore store)
    {
        _store = store;
        _engine = new ScrollEngine(() => _store.Current);
        _hook = new MouseHook(OnWheel, OnButtonDown);
    }

    public AppFilter Filter => _filter;
    public bool HookInstalled => _hook.IsInstalled;

    /// <summary>Human-readable description of the last wheel event, for the diagnostics panel.</summary>
    public string LastEvent
    {
        get => _lastEvent;
        private set
        {
            _lastEvent = value;
            if (_store.Current.DebugLog) ThreadPool.QueueUserWorkItem(_ => Log.Write(value));
        }
    }
    private volatile string _lastEvent = "Nenhum evento ainda — gire a roda do mouse.";
    public long EventCount;

    public void ReinstallHook() => _hook.Reinstall();

    private void OnButtonDown()
    {
        if (_store.Current.StopOnClick) _engine.Cancel();
    }

    private bool OnWheel(WheelEvent e)
    {
        Interlocked.Increment(ref EventCount);
        var s = _store.Current;
        var window = _filter.RootWindowAt(e.Point);
        var app = _filter.ProcessNameOf(window);
        var axis = e.Horizontal ? "horizontal" : "vertical";

        bool Pass(string why)
        {
            LastEvent = $"{app ?? "?"} · {axis} · Δ{e.Delta} → nativo ({why})";
            return false;
        }

        if (!s.Enabled) return Pass("desativado");
        if (e.Injected && s.PassThroughForeignInjected) return Pass("injetado por outro programa");
        if (s.PassThroughHighResolution && e.Delta % 120 != 0) return Pass("entrada de alta resolução/touchpad");

        var fast = SpeedKeyDown(s.FastKey);
        var slow = SpeedKeyDown(s.SlowKey);

        if (s.PassThroughCtrl && !UsesKey(s, SpeedKey.Ctrl, SpeedKey.RightCtrl) && IsDown(VK_CONTROL)) return Pass("Ctrl pressionado");
        if (s.PassThroughAlt && !UsesKey(s, SpeedKey.Alt, SpeedKey.RightAlt) && IsDown(VK_MENU)) return Pass("Alt pressionado");
        if (s.PassThroughWin && !UsesKey(s, SpeedKey.Win) && (IsDown(VK_LWIN) || IsDown(VK_RWIN))) return Pass("Win pressionado");

        var listed = AppFilter.IsListed(s.FilterApps, app);
        if (s.FilterMode == FilterMode.Blacklist && listed) return Pass("app excluído");
        if (s.FilterMode == FilterMode.Whitelist && !listed) return Pass("app fora da lista branca");
        if (s.DisableInFullscreen && _filter.IsFullscreen(window)) return Pass("tela cheia");

        var profile = s.ProfileFor(app);
        var horizontal = e.Horizontal;
        var delta = e.Delta;

        var shiftIsSpeedKey = UsesKey(s, SpeedKey.Shift);
        if (!horizontal && s.ShiftHorizontal && !shiftIsSpeedKey && IsDown(VK_SHIFT))
        {
            horizontal = true;
            delta = -delta; // wheel up scrolls left
        }

        if (horizontal && !profile.SmoothHorizontal) return Pass("suavização horizontal desligada");
        if (horizontal ? profile.ReverseHorizontal : profile.ReverseVertical) delta = -delta;

        var speed = 1.0;
        if (fast) speed *= s.FastMultiplier;
        if (slow) speed *= s.SlowMultiplier;

        _engine.Add(horizontal, delta, profile, speed, window);

        var profileName = ReferenceEquals(profile, s.Default) ? "padrão" : $"perfil {app}";
        var speedText = speed != 1 ? $" · velocidade ×{speed:0.##}" : "";
        LastEvent = $"{app ?? "?"} · {axis}{(horizontal != e.Horizontal ? "→horizontal" : "")} · Δ{e.Delta} → suavizado ({profileName}{speedText})";
        return true;
    }

    private static bool UsesKey(AppSettings s, params SpeedKey[] keys) => keys.Contains(s.FastKey) || keys.Contains(s.SlowKey);

    public static bool SpeedKeyDown(SpeedKey k) => k switch
    {
        SpeedKey.Alt => IsDown(VK_MENU),
        SpeedKey.Ctrl => IsDown(VK_CONTROL),
        SpeedKey.Shift => IsDown(VK_SHIFT),
        SpeedKey.Win => IsDown(VK_LWIN) || IsDown(VK_RWIN),
        SpeedKey.RightAlt => IsDown(VK_RMENU),
        SpeedKey.RightCtrl => IsDown(VK_RCONTROL),
        SpeedKey.MouseButton4 => IsDown(VK_XBUTTON1),
        SpeedKey.MouseButton5 => IsDown(VK_XBUTTON2),
        SpeedKey.MiddleButton => IsDown(VK_MBUTTON),
        _ => false,
    };

    public void Dispose()
    {
        _hook.Dispose();
        _engine.Dispose();
    }
}
