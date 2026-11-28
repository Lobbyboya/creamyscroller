// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Creamyscroller.Linux;

public enum SpeedKey { None, Alt, Ctrl, Shift, Super, RightAlt, RightCtrl, MouseSide, MouseExtra, MouseMiddle }

/// <summary>Linux daemon configuration (~/.config/creamyscroller/config.json).</summary>
public sealed class LinuxConfig
{
    public bool Enabled { get; set; } = true;
    public ScrollProfile Profile { get; set; } = new();

    public bool PassThroughCtrl { get; set; } = true;
    public bool PassThroughAlt { get; set; }
    public bool PassThroughSuper { get; set; } = true;
    /// <summary>Free-spinning / high-resolution wheels already scroll smoothly.</summary>
    public bool PassThroughHighResolution { get; set; } = true;

    public SpeedKey FastKey { get; set; } = SpeedKey.None;
    public double FastMultiplier { get; set; } = 3.0;
    public SpeedKey SlowKey { get; set; } = SpeedKey.None;
    public double SlowMultiplier { get; set; } = 0.33;

    public bool StopOnClick { get; set; } = true;

    /// <summary>0 = detect (highest refresh rate among connected monitors).</summary>
    public int FrameRate { get; set; }

    /// <summary>
    /// libinput holds back high-resolution wheel input until about half a notch has accumulated.
    /// When true, the first frame of a fresh scroll delivers that amount immediately so the
    /// animation starts without delay; the rest of the glide is shortened to keep the distance exact.
    /// </summary>
    public bool LibinputCompensation { get; set; } = true;
    public int LibinputThreshold { get; set; } = 60;

    /// <summary>Case-insensitive name substrings. Empty = every wheel mouse.</summary>
    public List<string> IncludeDevices { get; set; } = new();
    public List<string> ExcludeDevices { get; set; } = new();

    public bool Verbose { get; set; }

    public bool WantsDevice(string name) =>
        (IncludeDevices.Count == 0 || IncludeDevices.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) &&
        !ExcludeDevices.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase));
}

public sealed class ConfigStore : IDisposable
{
    private static readonly JsonSerializerOptions Options = JsonDefaults.Create();
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private volatile LinuxConfig _current;

    public ConfigStore(string? path = null)
    {
        FilePath = path ?? DefaultPath;
        _current = Load();
    }

    public static string DefaultPath
    {
        get
        {
            var root = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(root, "creamyscroller", "config.json");
        }
    }

    public string FilePath { get; }
    public LinuxConfig Current => _current;
    public event Action<LinuxConfig>? Changed;

    public static string Serialize(LinuxConfig c) => JsonSerializer.Serialize(c, Options);
    public static LinuxConfig Deserialize(string json) => JsonSerializer.Deserialize<LinuxConfig>(json, Options) ?? new LinuxConfig();

    public LinuxConfig Load()
    {
        try
        {
            if (File.Exists(FilePath)) return Deserialize(File.ReadAllText(FilePath));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[config] arquivo inválido ({ex.Message}); usando padrões. Backup salvo.");
            try { File.Copy(FilePath, FilePath + $".invalido-{DateTime.Now:yyyyMMdd-HHmmss}.json", true); } catch { /* best effort */ }
        }
        return new LinuxConfig();
    }

    public void Save(LinuxConfig c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, Serialize(c));
        File.Move(tmp, FilePath, overwrite: true);
        _current = c;
    }

    /// <summary>Edits one setting by dotted path, e.g. "profile.stepSize" or "enabled". Values are parsed as JSON when possible.</summary>
    public void Set(string path, string value)
    {
        var root = JsonNode.Parse(Serialize(Load()))!.AsObject();
        var parts = path.Split('.');
        JsonObject node = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var key = FindKey(node, parts[i]) ?? throw new ArgumentException($"Chave desconhecida: {parts[i]}");
            node = node[key] as JsonObject ?? throw new ArgumentException($"{parts[i]} não é um grupo");
        }
        var leaf = FindKey(node, parts[^1]) ?? throw new ArgumentException($"Chave desconhecida: {parts[^1]}");
        JsonNode? parsed;
        try { parsed = JsonNode.Parse(value); }
        catch (JsonException) { parsed = JsonValue.Create(value); }
        node[leaf] = parsed;
        Save(Deserialize(root.ToJsonString())); // round-trip validates types
    }

    private static string? FindKey(JsonObject o, string name) =>
        o.Select(kv => kv.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reloads automatically when the file is edited (by hand or by the CLI).</summary>
    public void Watch()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        _debounce = new Timer(_ =>
        {
            _current = Load();
            Changed?.Invoke(_current);
        });
        _watcher = new FileSystemWatcher(dir, Path.GetFileName(FilePath))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        FileSystemEventHandler h = (_, _) => _debounce.Change(200, Timeout.Infinite);
        _watcher.Changed += h;
        _watcher.Created += h;
        _watcher.Renamed += (_, _) => _debounce.Change(200, Timeout.Infinite);
    }

    public void Reload()
    {
        _current = Load();
        Changed?.Invoke(_current);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
    }
}
