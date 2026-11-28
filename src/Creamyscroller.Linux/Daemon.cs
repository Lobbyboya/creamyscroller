// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

namespace Creamyscroller.Linux;

/// <summary>
/// Owns device discovery and hot-plug. For each wheel mouse it grabs the physical device and
/// mirrors it through a virtual one; keyboards are only watched (never grabbed) for modifiers.
/// </summary>
internal sealed class Daemon : IDisposable
{
    private readonly Func<LinuxConfig> _config;
    private readonly LinuxScrollEngine _engine;
    private readonly Dictionary<string, MouseBridge> _mice = new();
    private readonly Dictionary<string, KeyboardWatcher> _keyboards = new();
    private readonly HashSet<string> _ignored = new();
    private readonly HashSet<string> _denied = new();
    private readonly object _gate = new();
    private readonly ModifierState _mods = new();
    private Timer? _scan;
    private volatile int _frameRate;

    public Daemon(Func<LinuxConfig> config)
    {
        _config = config;
        _engine = new LinuxScrollEngine(config, () => _frameRate);
        UpdateFrameRate();
    }

    public long EmittedFrames => Interlocked.Read(ref _engine.Emitted);
    public int FrameRate => _frameRate;

    public static void Log(string message) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {message}");

    public void UpdateFrameRate()
    {
        var cfg = _config();
        if (cfg.FrameRate > 0)
        {
            _frameRate = cfg.FrameRate;
            Log($"Animação a {_frameRate} Hz (fixo na configuração).");
            return;
        }
        var (hz, source) = RefreshRate.Detect();
        _frameRate = hz;
        Log($"Animação a {hz} Hz (detectado via {source}).");
    }

    public void Start()
    {
        Rescan();
        _scan = new Timer(_ => { try { Rescan(); } catch (Exception ex) { Log("Erro na varredura: " + ex.Message); } }, null, 1000, 1000);
    }

    /// <summary>Applies a new configuration: ungrabs everything when disabled, regrabs on enable or device-filter change.</summary>
    public void ConfigChanged()
    {
        lock (_gate)
        {
            foreach (var m in _mice.Values) m.Dispose();
            _mice.Clear();
            _ignored.Clear();
        }
        _engine.Cancel();
        UpdateFrameRate();
        Log(_config().Enabled ? "Configuração recarregada." : "Pausado: mouses devolvidos ao sistema.");
        Rescan();
    }

    private void Rescan()
    {
        var cfg = _config();
        lock (_gate)
        {
            var present = EvdevDevice.EventNodes().ToHashSet();

            foreach (var gone in _mice.Keys.Where(p => !present.Contains(p) || _mice[p].Dead).ToList())
            {
                Log($"Mouse removido: {_mice[gone].Name}");
                _engine.Detach(_mice[gone].Virtual);
                _mice[gone].Dispose();
                _mice.Remove(gone);
            }
            foreach (var gone in _keyboards.Keys.Where(p => !present.Contains(p) || _keyboards[p].Dead).ToList())
            {
                _keyboards[gone].Dispose();
                _keyboards.Remove(gone);
            }
            _ignored.RemoveWhere(p => !present.Contains(p));

            foreach (var path in present)
            {
                if (_mice.ContainsKey(path) || _keyboards.ContainsKey(path) || _ignored.Contains(path)) continue;

                var dev = EvdevDevice.Open(path, out var errno);
                if (dev == null)
                {
                    // EACCES is retried every scan: with the uaccess rule, access appears once the user's session becomes active.
                    if (errno == 13) { if (_denied.Add(path)) Log($"Sem permissão para {path} ainda (aguardando sessão ativa; veja 'creamyscroller doctor')."); }
                    else _ignored.Add(path);
                    continue;
                }
                _denied.Remove(path);

                if (dev.IsWheelMouse && cfg.Enabled && cfg.WantsDevice(dev.Name))
                {
                    try
                    {
                        var bridge = new MouseBridge(dev, _config, _engine, _mods);
                        _mice[path] = bridge;
                        Log($"Mouse assumido: {dev.Name} [{dev.IdString}] em {path}{(dev.HasHiResWheel ? " (roda hi-res)" : "")}");
                    }
                    catch (Exception ex)
                    {
                        Log($"Não foi possível assumir {dev.Name}: {ex.Message}");
                        dev.Dispose();
                        _ignored.Add(path);
                    }
                }
                else if (dev.IsKeyboard)
                {
                    _keyboards[path] = new KeyboardWatcher(dev, _mods);
                }
                else
                {
                    dev.Dispose();
                    _ignored.Add(path);
                }
            }
        }
    }

    public void Dispose()
    {
        _scan?.Dispose();
        lock (_gate)
        {
            foreach (var m in _mice.Values) m.Dispose();
            foreach (var k in _keyboards.Values) k.Dispose();
            _mice.Clear();
            _keyboards.Clear();
        }
        _engine.Dispose();
    }
}

/// <summary>Modifier and button state shared by all devices.</summary>
internal sealed class ModifierState
{
    private readonly HashSet<int> _down = new();

    public void Set(int code, bool down)
    {
        lock (_down)
        {
            if (down) _down.Add(code);
            else _down.Remove(code);
        }
    }

    public bool IsDown(params int[] codes)
    {
        lock (_down) return codes.Any(_down.Contains);
    }

    public bool Ctrl => IsDown(Ev.KEY_LEFTCTRL, Ev.KEY_RIGHTCTRL);
    public bool Alt => IsDown(Ev.KEY_LEFTALT, Ev.KEY_RIGHTALT);
    public bool Shift => IsDown(Ev.KEY_LEFTSHIFT, Ev.KEY_RIGHTSHIFT);
    public bool Super => IsDown(Ev.KEY_LEFTMETA, Ev.KEY_RIGHTMETA);

    public bool SpeedKey(SpeedKey k) => k switch
    {
        Linux.SpeedKey.Alt => Alt,
        Linux.SpeedKey.Ctrl => Ctrl,
        Linux.SpeedKey.Shift => Shift,
        Linux.SpeedKey.Super => Super,
        Linux.SpeedKey.RightAlt => IsDown(Ev.KEY_RIGHTALT),
        Linux.SpeedKey.RightCtrl => IsDown(Ev.KEY_RIGHTCTRL),
        Linux.SpeedKey.MouseSide => IsDown(Ev.BTN_SIDE),
        Linux.SpeedKey.MouseExtra => IsDown(Ev.BTN_EXTRA),
        Linux.SpeedKey.MouseMiddle => IsDown(Ev.BTN_MIDDLE),
        _ => false,
    };
}

/// <summary>Reads a keyboard without grabbing it, only to know which modifiers are held.</summary>
internal sealed class KeyboardWatcher : IDisposable
{
    private readonly EvdevDevice _dev;
    private readonly Thread _thread;
    private volatile bool _running = true;

    public bool Dead { get; private set; }

    public KeyboardWatcher(EvdevDevice dev, ModifierState mods)
    {
        _dev = dev;
        _thread = new Thread(() =>
        {
            var buf = new InputEvent[64];
            while (_running)
            {
                var n = _dev.Read(buf, 500);
                if (n < 0) { Dead = true; break; }
                for (var i = 0; i < n; i++)
                {
                    var e = buf[i];
                    if (e.Type == Ev.EV_KEY && e.Code is Ev.KEY_LEFTCTRL or Ev.KEY_RIGHTCTRL or Ev.KEY_LEFTSHIFT or Ev.KEY_RIGHTSHIFT
                            or Ev.KEY_LEFTALT or Ev.KEY_RIGHTALT or Ev.KEY_LEFTMETA or Ev.KEY_RIGHTMETA)
                        mods.Set(e.Code, e.Value != 0);
                }
            }
        }) { IsBackground = true, Name = "creamyscroller-kbd" };
        _thread.Start();
    }

    public void Dispose()
    {
        _running = false;
        _thread.Join(1000);
        _dev.Dispose();
    }
}

/// <summary>
/// One physical mouse ⇄ one virtual twin. Every event is forwarded unchanged in the same frame,
/// except wheel events chosen for smoothing, which go to the engine instead.
/// </summary>
internal sealed class MouseBridge : IDisposable
{
    private readonly EvdevDevice _dev;
    private readonly Func<LinuxConfig> _config;
    private readonly LinuxScrollEngine _engine;
    private readonly ModifierState _mods;
    private readonly Thread _thread;
    private volatile bool _running = true;

    public UinputDevice Virtual { get; }
    public string Name => _dev.Name;
    public bool Dead { get; private set; }

    public MouseBridge(EvdevDevice dev, Func<LinuxConfig> config, LinuxScrollEngine engine, ModifierState mods)
    {
        _dev = dev;
        _config = config;
        _engine = engine;
        _mods = mods;

        // Same name and IDs as the real mouse, so desktop settings (acceleration, natural scrolling) keep applying.
        Virtual = UinputDevice.Create(dev.Name, dev.Id, Ev.OurPhysPrefix + Path.GetFileName(dev.Path),
            dev.EvBits, dev.KeyBits, dev.RelBits, dev.MscBits, dev.PropBits,
            Ev.REL_WHEEL, Ev.REL_WHEEL_HI_RES, Ev.REL_HWHEEL, Ev.REL_HWHEEL_HI_RES);

        if (!dev.Grab(true))
        {
            Virtual.Dispose();
            throw new IOException("EVIOCGRAB falhou (outro programa já tem o mouse?)");
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "creamyscroller-mouse", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    private void Run()
    {
        var buf = new InputEvent[128];
        var outFrame = new List<InputEvent>(16);
        int hiV = 0, loV = 0, hiH = 0, loH = 0;
        bool sawWheel = false;

        while (_running)
        {
            var n = _dev.Read(buf, 500);
            if (n < 0) { Dead = true; break; }

            for (var i = 0; i < n; i++)
            {
                var e = buf[i];
                if (e.Type == Ev.EV_REL && e.Code is Ev.REL_WHEEL or Ev.REL_WHEEL_HI_RES or Ev.REL_HWHEEL or Ev.REL_HWHEEL_HI_RES)
                {
                    switch (e.Code)
                    {
                        case Ev.REL_WHEEL: loV += e.Value; break;
                        case Ev.REL_WHEEL_HI_RES: hiV += e.Value; break;
                        case Ev.REL_HWHEEL: loH += e.Value; break;
                        case Ev.REL_HWHEEL_HI_RES: hiH += e.Value; break;
                    }
                    sawWheel = true;
                    continue;
                }

                if (e.Type == Ev.EV_KEY)
                {
                    _mods.Set(e.Code, e.Value != 0);
                    if (e.Value == 1 && e.Code is Ev.BTN_LEFT or Ev.BTN_RIGHT or Ev.BTN_MIDDLE && _config().StopOnClick)
                        _engine.Cancel();
                }

                if (e.Type == Ev.EV_SYN && e.Code == Ev.SYN_REPORT)
                {
                    if (sawWheel)
                    {
                        HandleWheel(false, hiV, loV, outFrame);
                        HandleWheel(true, hiH, loH, outFrame);
                        hiV = loV = hiH = loH = 0;
                        sawWheel = false;
                    }
                    if (outFrame.Count > 0)
                    {
                        outFrame.Add(e);
                        Virtual.Write(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(outFrame));
                        outFrame.Clear();
                    }
                    continue;
                }

                if (e.Type == Ev.EV_SYN) continue; // SYN_DROPPED etc.: nothing to forward
                outFrame.Add(e);
            }
        }
    }

    private void HandleWheel(bool horizontal, int hi, int lo, List<InputEvent> forward)
    {
        if (hi == 0 && lo == 0) return;
        var hasHiRes = horizontal ? _dev.HasHiResHWheel : _dev.HasHiResWheel;
        var delta = hasHiRes ? hi : lo * 120;
        var cfg = _config();
        var p = cfg.Profile;

        string? reason = null;
        if (cfg.PassThroughCtrl && _mods.Ctrl && !Uses(cfg, SpeedKey.Ctrl, SpeedKey.RightCtrl)) reason = "Ctrl";
        else if (cfg.PassThroughAlt && _mods.Alt && !Uses(cfg, SpeedKey.Alt, SpeedKey.RightAlt)) reason = "Alt";
        else if (cfg.PassThroughSuper && _mods.Super && !Uses(cfg, SpeedKey.Super)) reason = "Super";
        else if (cfg.PassThroughHighResolution && delta % 120 != 0) reason = "alta resolução";
        else if (horizontal && !p.SmoothHorizontal) reason = "horizontal sem suavização";

        if (reason != null)
        {
            if (hi != 0) forward.Add(new InputEvent(Ev.EV_REL, horizontal ? Ev.REL_HWHEEL_HI_RES : Ev.REL_WHEEL_HI_RES, hi));
            if (lo != 0) forward.Add(new InputEvent(Ev.EV_REL, horizontal ? Ev.REL_HWHEEL : Ev.REL_WHEEL, lo));
            if (cfg.Verbose) Daemon.Log($"{Name}: Δ{delta} {(horizontal ? "horizontal" : "vertical")} → nativo ({reason})");
            return;
        }

        if (horizontal ? p.ReverseHorizontal : p.ReverseVertical) delta = -delta;
        var speed = 1.0;
        if (_mods.SpeedKey(cfg.FastKey)) speed *= cfg.FastMultiplier;
        if (_mods.SpeedKey(cfg.SlowKey)) speed *= cfg.SlowMultiplier;
        _engine.Add(Virtual, horizontal, delta, p, speed);
        if (cfg.Verbose) Daemon.Log($"{Name}: Δ{delta} {(horizontal ? "horizontal" : "vertical")} → suavizado{(speed != 1 ? $" ×{speed:0.##}" : "")}");
    }

    private static bool Uses(LinuxConfig c, params SpeedKey[] keys) => keys.Contains(c.FastKey) || keys.Contains(c.SlowKey);

    public void Dispose()
    {
        _running = false;
        _thread.Join(1000);
        _engine.Detach(Virtual);
        _dev.Dispose(); // releases the grab first, so the real mouse works again immediately
        Virtual.Dispose();
    }
}
