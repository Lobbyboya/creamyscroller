// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Creamyscroller.Linux;

return Cli.Execute(args);

internal static class Cli
{
    private static string Version =>
        typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";

    public static int Execute(string[] args)
    {
        var cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        var rest = args.Skip(1).ToArray();
        string? configPath = null;
        var cfgIdx = Array.IndexOf(rest, "--config");
        if (cfgIdx >= 0 && cfgIdx + 1 < rest.Length)
        {
            configPath = rest[cfgIdx + 1];
            rest = rest.Where((_, i) => i != cfgIdx && i != cfgIdx + 1).ToArray();
        }

        try
        {
            return cmd switch
            {
                "run" => Run(configPath, rest.Contains("--verbose") || rest.Contains("-v")),
                "devices" => Devices(configPath),
                "doctor" => Doctor(),
                "preset" => Preset(configPath, rest),
                "set" => Set(configPath, rest),
                "get" or "config" => Get(configPath),
                "enable" => SetEnabled(configPath, true),
                "disable" => SetEnabled(configPath, false),
                "toggle" => SetEnabled(configPath, null),
                "status" => Status(configPath),
                "version" or "--version" => Print($"creamyscroller {Version}\n{License}"),
                _ => Help(),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Erro: " + ex.Message);
            return 1;
        }
    }

    private const string License =
        "Copyright (C) 2026 Renan Leitão. Software livre sob a GNU GPL v3 ou posterior, SEM QUALQUER GARANTIA.\n" +
        "Código-fonte: https://github.com/Lobbyboya/creamyscroller";

    private static int Print(string s)
    {
        Console.WriteLine(s);
        return 0;
    }

    private static int Help() => Print($"""
        creamyscroller {Version} — rolagem suave estilo macOS para Linux (Wayland e X11)

        Uso: creamyscroller <comando> [--config arquivo]

          run [-v]           inicia o daemon (normalmente via systemd: systemctl --user start creamyscroller)
          status             estado do serviço e resumo da configuração
          devices            lista dispositivos de entrada e quais serão suavizados
          doctor             verifica permissões, uinput e grupo 'input'
          preset [nome]      aplica um preset (sem nome: lista os presets)
          set <chave> <val>  altera uma opção, ex.: set profile.animationTimeMs 500
          get                mostra a configuração atual
          enable | disable | toggle
          version

        Configuração: {ConfigStore.DefaultPath}

        {License}
        O daemon recarrega o arquivo automaticamente quando ele muda.
        """);

    private static int Run(string? configPath, bool verbose)
    {
        if (!OperatingSystem.IsLinux()) return Fail("o daemon só roda no Linux.");

        using var store = new ConfigStore(configPath);
        if (!File.Exists(store.FilePath)) store.Save(store.Current);
        LinuxConfig Cfg() => verbose ? WithVerbose(store.Current) : store.Current;

        Daemon.Log($"creamyscroller {Version} iniciando. Configuração: {store.FilePath}");
        using var daemon = new Daemon(Cfg);
        store.Changed += _ => daemon.ConfigChanged();
        store.Watch();
        daemon.Start();

        using var done = new ManualResetEventSlim();
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; done.Set(); });
        using var intr = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; done.Set(); });
        using var hup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, c => { c.Cancel = true; store.Reload(); });
        done.Wait();
        Daemon.Log("Encerrando: devolvendo os mouses ao sistema.");
        return 0;
    }

    private static LinuxConfig WithVerbose(LinuxConfig c)
    {
        c.Verbose = true;
        return c;
    }

    private static int Devices(string? configPath)
    {
        var cfg = new ConfigStore(configPath).Current;
        var any = false;
        foreach (var path in EvdevDevice.EventNodes())
        {
            using var d = EvdevDevice.Open(path, out var errno);
            if (d == null)
            {
                if (errno == 13) Console.WriteLine($"  {path,-20} (sem permissão)");
                continue;
            }
            any = true;
            string role;
            if (d.IsOurs) role = "virtual do creamyscroller";
            else if (d.IsWheelMouse) role = cfg.WantsDevice(d.Name) ? "MOUSE → suavizado" : "mouse (filtrado pela configuração)";
            else if (d.IsKeyboard) role = "teclado (só modificadores)";
            else role = "-";
            var hires = d.IsWheelMouse && d.HasHiResWheel ? " hi-res" : "";
            Console.WriteLine($"  {path,-20} {d.IdString}  {d.Name,-45} {role}{hires}");
        }
        if (!any) Console.WriteLine("Nenhum dispositivo legível. Rode 'creamyscroller doctor'.");
        return 0;
    }

    private static int Doctor()
    {
        var ok = true;
        void Check(bool cond, string good, string bad)
        {
            Console.WriteLine((cond ? "  [ok]   " : "  [FALHA] ") + (cond ? good : bad));
            ok &= cond;
        }

        Check(OperatingSystem.IsLinux(), "Linux", "não é Linux");
        Check(File.Exists("/dev/uinput"), "/dev/uinput existe", "/dev/uinput não existe — rode: sudo modprobe uinput");
        var uinputFd = File.Exists("/dev/uinput") ? LibC.open("/dev/uinput", LibC.O_WRONLY | LibC.O_CLOEXEC) : -1;
        if (uinputFd >= 0) LibC.close(uinputFd);
        Check(uinputFd >= 0, "/dev/uinput gravável", "sem permissão em /dev/uinput — rode o install.sh (regra udev) ou: sudo udevadm trigger");

        Check(File.Exists("/etc/udev/rules.d/60-creamyscroller.rules") || File.Exists("/usr/lib/udev/rules.d/60-creamyscroller.rules"),
            "regra udev instalada", "regra udev ausente — rode o install.sh ou instale o pacote");

        var readable = EvdevDevice.EventNodes().Count(p => { using var d = EvdevDevice.Open(p, out _); return d != null; });
        Check(readable > 0, $"{readable} dispositivos de entrada legíveis", "nenhum /dev/input/event* legível");

        var mice = EvdevDevice.EventNodes().Select(p => EvdevDevice.Open(p, out _)).Where(d => d != null).ToList();
        var wheelMice = mice.Count(d => d!.IsWheelMouse);
        foreach (var d in mice) d!.Dispose();
        Check(wheelMice > 0, $"{wheelMice} mouse(s) com roda encontrado(s)", "nenhum mouse com roda encontrado");

        var (hz, source) = RefreshRate.Detect();
        Console.WriteLine($"  [info] taxa de atualização: {hz} Hz ({source})");
        var service = Run("systemctl", "--user is-active creamyscroller")?.Trim() ?? "indisponível";
        Console.WriteLine($"  [info] serviço systemd do usuário: {service}");
        Console.WriteLine(ok ? "Tudo certo." : "Corrija os itens acima e rode o doctor de novo.");
        return ok ? 0 : 1;
    }

    private static int Preset(string? configPath, string[] rest)
    {
        if (rest.Length == 0)
        {
            foreach (var p in Creamyscroller.Presets.All) Console.WriteLine($"  {p.Id,-12} {p.Name,-16} {p.Description}");
            return 0;
        }
        var preset = Creamyscroller.Presets.Find(rest[0]) ?? throw new ArgumentException($"preset desconhecido: {rest[0]}");
        var store = new ConfigStore(configPath);
        var c = store.Load();
        c.Profile.ApplyFeel(preset);
        store.Save(c);
        return Print($"Preset '{rest[0]}' aplicado.");
    }

    private static int Set(string? configPath, string[] rest)
    {
        if (rest.Length < 2) return Fail("uso: creamyscroller set <chave> <valor>   (ex.: set profile.reverseVertical true)");
        new ConfigStore(configPath).Set(rest[0], string.Join(' ', rest.Skip(1)));
        return Print($"{rest[0]} = {string.Join(' ', rest.Skip(1))}");
    }

    private static int Get(string? configPath)
    {
        var store = new ConfigStore(configPath);
        Console.WriteLine($"// {store.FilePath}");
        return Print(ConfigStore.Serialize(store.Load()));
    }

    private static int SetEnabled(string? configPath, bool? value)
    {
        var store = new ConfigStore(configPath);
        var c = store.Load();
        c.Enabled = value ?? !c.Enabled;
        store.Save(c);
        if (Run("notify-send", $"-a Creamyscroller -t 1500 Creamyscroller \"{(c.Enabled ? "Rolagem suave ativada" : "Rolagem suave pausada")}\"") == null) { }
        return Print(c.Enabled ? "Ativado." : "Pausado.");
    }

    private static int Status(string? configPath)
    {
        var c = new ConfigStore(configPath).Load();
        var service = Run("systemctl", "--user is-active creamyscroller")?.Trim() ?? "indisponível";
        var p = c.Profile;
        return Print($"""
            serviço:     {service}
            estado:      {(c.Enabled ? "ativado" : "pausado")}
            perfil:      passo {p.StepSize * 100 / 120}% · {p.AnimationTimeMs} ms · {p.Easing} · aceleração até ×{p.AccelerationMax} (janela {p.AccelerationDeltaMs} ms)
            direção:     {(p.ReverseVertical ? "natural (invertida)" : "padrão")}
            quadros:     {(c.FrameRate > 0 ? $"{c.FrameRate} Hz (fixo)" : "automático")}
            """);
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("Erro: " + message);
        return 1;
    }

    private static string? Run(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var p = Process.Start(psi);
            if (p == null) return null;
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            return o;
        }
        catch
        {
            return null;
        }
    }
}
