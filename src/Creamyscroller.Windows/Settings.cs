// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Creamyscroller;


public enum FilterMode { Blacklist, Whitelist }

public enum SpeedKey { None, Alt, Ctrl, Shift, Win, RightAlt, RightCtrl, MouseButton4, MouseButton5, MiddleButton }

public enum TrayClickAction { Toggle, OpenSettings, Nothing }

public sealed class AppProfile
{
    public string ProcessName { get; set; } = "";
    public ScrollProfile Scroll { get; set; } = new();
}

public sealed class Hotkey
{
    public bool Enabled { get; set; } = true;
    public bool Ctrl { get; set; } = true;
    public bool Alt { get; set; } = true;
    public bool Shift { get; set; } = true;
    public bool Win { get; set; }
    public Keys Key { get; set; } = Keys.S;

    public override string ToString()
    {
        if (Key == Keys.None) return "(nenhum)";
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join(" + ", parts);
    }
}

public sealed class AppSettings
{
    public bool Enabled { get; set; } = true;
    public ScrollProfile Default { get; set; } = new();
    public List<AppProfile> AppProfiles { get; set; } = new();

    public FilterMode FilterMode { get; set; } = FilterMode.Blacklist;
    public List<string> FilterApps { get; set; } = new();
    public bool DisableInFullscreen { get; set; } = true;

    public bool ShiftHorizontal { get; set; } = true;
    public bool PassThroughCtrl { get; set; } = true;
    public bool PassThroughAlt { get; set; }
    public bool PassThroughWin { get; set; } = true;
    public bool PassThroughHighResolution { get; set; } = true;
    public bool PassThroughForeignInjected { get; set; }

    public SpeedKey FastKey { get; set; } = SpeedKey.None;
    public double FastMultiplier { get; set; } = 3.0;
    public SpeedKey SlowKey { get; set; } = SpeedKey.None;
    public double SlowMultiplier { get; set; } = 0.33;

    public bool StopOnClick { get; set; } = true;
    public bool StopOnWindowChange { get; set; } = true;
    /// <summary>0 = follow the monitor refresh rate.</summary>
    public int FrameRate { get; set; }

    public Hotkey ToggleHotkey { get; set; } = new();
    public TrayClickAction TrayClick { get; set; } = TrayClickAction.Toggle;
    public bool ShowTrayIcon { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;
    /// <summary>Writes every wheel decision to log.txt (for troubleshooting).</summary>
    public bool DebugLog { get; set; }

    public AppSettings Clone() => SettingsStore.Deserialize(SettingsStore.Serialize(this));

    public ScrollProfile ProfileFor(string? processName)
    {
        if (processName is null) return Default;
        foreach (var p in AppProfiles)
            if (SettingsStore.SameApp(p.ProcessName, processName)) return p.Scroll;
        return Default;
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = JsonDefaults.Create();

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Creamyscroller");

    public static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>Settings of the project's previous name, imported once on first run.</summary>
    private static string LegacyFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FluidScroll", "settings.json");

    private volatile AppSettings _current;

    public SettingsStore()
    {
        MigrateLegacy();
        _current = Load();
    }

    private static void MigrateLegacy()
    {
        try
        {
            if (File.Exists(FilePath) || !File.Exists(LegacyFilePath)) return;
            Directory.CreateDirectory(Folder);
            File.Copy(LegacyFilePath, FilePath);
            Log.Write("Configurações importadas da versão anterior (FluidScroll).");
        }
        catch (Exception ex)
        {
            Log.Write("Falha ao importar configurações antigas: " + ex.Message);
        }
    }

    /// <summary>Immutable-by-convention snapshot: never mutate it, call <see cref="Update"/>.</summary>
    public AppSettings Current => _current;

    public event Action<AppSettings>? Changed;

    public void Update(AppSettings next)
    {
        _current = next.Clone();
        Save(_current);
        Changed?.Invoke(_current);
    }

    public static string Serialize(AppSettings s) => JsonSerializer.Serialize(s, Options);

    public static AppSettings Deserialize(string json) =>
        JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();

    public static bool SameApp(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return Deserialize(File.ReadAllText(FilePath));
        }
        catch (Exception ex)
        {
            Log.Write("Falha ao ler configurações, usando padrões: " + ex.Message);
            try
            {
                // Keep the user's file so a later save cannot silently destroy it.
                File.Copy(FilePath, FilePath + $".invalido-{DateTime.Now:yyyyMMdd-HHmmss}.json", overwrite: true);
            }
            catch
            {
                // best effort
            }
        }
        return new AppSettings();
    }

    private static void Save(AppSettings s)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Serialize(s));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Write("Falha ao salvar configurações: " + ex.Message);
        }
    }
}

internal static class Log
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var path = Path.Combine(SettingsStore.Folder, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
