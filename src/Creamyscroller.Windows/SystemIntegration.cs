// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Drawing.Drawing2D;
using Microsoft.Win32;
using static Creamyscroller.Native;

namespace Creamyscroller;

internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Creamyscroller";

    private static string Command => $"\"{Environment.ProcessPath}\" --background";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string v && v.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue("FluidScroll", throwOnMissingValue: false); // entry from the project's previous name
        if (enabled) key.SetValue(ValueName, Command);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

internal static class AppIcons
{
    public static Icon Create(bool enabled, int size = 0)
    {
        if (size <= 0) size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = Render(enabled, size);
        var h = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(h).Clone();
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    public static Bitmap Render(bool enabled, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        var accent = enabled ? Color.FromArgb(0x25, 0x8B, 0xF6) : Color.FromArgb(0x8A, 0x8F, 0x98);
        float s = size / 32f;

        // Mouse body
        var body = new RectangleF(8 * s, 2 * s, 16 * s, 28 * s);
        using (var path = RoundRect(body, 8 * s))
        using (var fill = new SolidBrush(accent))
            g.FillPath(fill, path);

        // Wheel
        using (var white = new SolidBrush(Color.White))
        using (var wheel = RoundRect(new RectangleF(14.5f * s, 6 * s, 3 * s, 8 * s), 1.5f * s))
            g.FillPath(white, wheel);

        // Flow lines
        using var pen = new Pen(Color.FromArgb(enabled ? 230 : 160, Color.White), Math.Max(1, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, 12 * s, 19 * s, 20 * s, 19 * s);
        g.DrawLine(pen, 13.5f * s, 23 * s, 18.5f * s, 23 * s);

        return bmp;
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Hidden message window that owns the global toggle hotkey.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int Id = 0xF1D0;
    private bool _registered;

    public event Action? Pressed;

    public HotkeyWindow() => CreateHandle(new CreateParams());

    /// <returns>False when another program already owns the combination.</returns>
    public bool Register(Hotkey hk)
    {
        Unregister();
        if (!hk.Enabled || hk.Key == Keys.None) return true;
        uint mods = MOD_NOREPEAT;
        if (hk.Ctrl) mods |= MOD_CONTROL;
        if (hk.Alt) mods |= MOD_ALT;
        if (hk.Shift) mods |= MOD_SHIFT;
        if (hk.Win) mods |= MOD_WIN;
        _registered = RegisterHotKey(Handle, Id, mods, (uint)hk.Key);
        return _registered;
    }

    private void Unregister()
    {
        if (_registered) UnregisterHotKey(Handle, Id);
        _registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam == Id) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }
}
