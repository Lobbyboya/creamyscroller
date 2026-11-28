// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Creamyscroller;

public enum Easing { Pulse, EaseOutCubic, EaseOutQuint, EaseOutExpo, EaseOutCirc, Linear }

/// <summary>How one scroll should feel. Shared by the Windows and Linux front-ends.</summary>
public sealed class ScrollProfile
{
    /// <summary>Wheel units travelled per notch (120 = one standard notch).</summary>
    public int StepSize { get; set; } = 95;
    public int AnimationTimeMs { get; set; } = 600;
    /// <summary>Notches closer together than this accelerate.</summary>
    public int AccelerationDeltaMs { get; set; } = 90;
    /// <summary>Upper bound of the acceleration multiplier (1 = no acceleration).</summary>
    public double AccelerationMax { get; set; } = 6.0;
    public Easing Easing { get; set; } = Easing.EaseOutQuint;
    /// <summary>Shape of the Pulse curve: higher = faster start and longer glide.</summary>
    public double PulseScale { get; set; } = 4.0;
    public bool ReverseVertical { get; set; }
    public bool ReverseHorizontal { get; set; }
    public bool SmoothHorizontal { get; set; } = true;
    public double HorizontalMultiplier { get; set; } = 1.0;
    /// <summary>Smallest wheel delta sent at once. 1 = finest; 120 = whole notches for legacy apps.</summary>
    public int MinChunk { get; set; } = 1;

    public ScrollProfile Clone() => (ScrollProfile)MemberwiseClone();

    /// <summary>Copies the "feel" of <paramref name="preset"/> while keeping direction and horizontal choices.</summary>
    public void ApplyFeel(ScrollProfile preset)
    {
        StepSize = preset.StepSize;
        AnimationTimeMs = preset.AnimationTimeMs;
        AccelerationDeltaMs = preset.AccelerationDeltaMs;
        AccelerationMax = preset.AccelerationMax;
        Easing = preset.Easing;
        PulseScale = preset.PulseScale;
        MinChunk = preset.MinChunk;
    }
}

/// <summary>Ready-made feels. Each call returns a fresh profile.</summary>
public static class Presets
{
    public static readonly (string Id, string Name, string Description, Func<ScrollProfile> Make)[] All =
    {
        ("macos", "macOS", "Resposta imediata, desaceleração por atrito e aceleração forte em giros rápidos.",
            () => new ScrollProfile { StepSize = 95, AnimationTimeMs = 600, AccelerationDeltaMs = 90, AccelerationMax = 6, Easing = Easing.EaseOutQuint }),
        ("classic", "Suave clássico", "Deslize longo com inércia (curva Pulso), aceleração moderada.",
            () => new ScrollProfile { StepSize = 120, AnimationTimeMs = 400, AccelerationDeltaMs = 50, AccelerationMax = 3, Easing = Easing.Pulse }),
        ("responsive", "Responsivo", "Animação curta e precisa, para quem quer suavidade sem atraso.",
            () => new ScrollProfile { StepSize = 120, AnimationTimeMs = 250, AccelerationDeltaMs = 50, AccelerationMax = 2.5, Easing = Easing.EaseOutCubic }),
        ("reading", "Leitura longa", "Passos maiores e deslize longo para documentos e feeds.",
            () => new ScrollProfile { StepSize = 180, AnimationTimeMs = 750, AccelerationDeltaMs = 100, AccelerationMax = 7, Easing = Easing.EaseOutQuint }),
    };

    public static ScrollProfile? Find(string idOrName)
    {
        foreach (var p in All)
            if (string.Equals(p.Id, idOrName, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Name, idOrName, StringComparison.OrdinalIgnoreCase))
                return p.Make();
        return null;
    }
}

/// <summary>Lenient JSON settings shared by both front-ends (hand-edited files are common on Linux).</summary>
public static class JsonDefaults
{
    public static JsonSerializerOptions Create() => new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };
}
