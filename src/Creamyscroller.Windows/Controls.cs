// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using System.Drawing.Drawing2D;

namespace Creamyscroller;

/// <summary>
/// Sends wheel messages to the scrollable page instead of changing the control's value,
/// so scrolling the settings never edits a setting by accident.
/// </summary>
internal static class WheelForwarding
{
    private const int WM_MOUSEWHEEL = 0x020A;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessageW(nint hwnd, int msg, nint wParam, nint lParam);

    public static bool Forward(Control c, ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL) return false;
        if (c is ComboBox { DroppedDown: true }) return false;
        var target = c.Parent;
        while (target is not null && !(target is ScrollableControl { AutoScroll: true })) target = target.Parent;
        if (target is not null) SendMessageW(target.Handle, m.Msg, m.WParam, m.LParam);
        m.Result = 0;
        return true;
    }
}

internal sealed class PageTrackBar : TrackBar
{
    protected override void WndProc(ref Message m)
    {
        if (!WheelForwarding.Forward(this, ref m)) base.WndProc(ref m);
    }
}

internal sealed class PageComboBox : ComboBox
{
    protected override void WndProc(ref Message m)
    {
        if (!WheelForwarding.Forward(this, ref m)) base.WndProc(ref m);
    }
}

/// <summary>Plots the current easing curve so changes to the profile are visible immediately.</summary>
internal sealed class EasingPreview : Control
{
    private ScrollProfile _profile = new();

    public EasingPreview()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Height = 150;
    }

    public ScrollProfile Profile
    {
        get => _profile;
        set { _profile = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var dark = Application.IsDarkModeEnabled;
        var bg = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(248, 249, 251);
        var grid = dark ? Color.FromArgb(60, 60, 60) : Color.FromArgb(222, 225, 230);
        var text = dark ? Color.FromArgb(170, 170, 170) : Color.FromArgb(100, 105, 115);
        var accent = Color.FromArgb(0x25, 0x8B, 0xF6);
        g.Clear(bg);

        var pad = (int)(12 * DeviceDpi / 96f);
        var area = new Rectangle(pad * 3, pad, Width - pad * 4, Height - pad * 3);
        if (area.Width < 10 || area.Height < 10) return;

        using (var gp = new Pen(grid))
        {
            for (var i = 0; i <= 4; i++)
            {
                var y = area.Top + area.Height * i / 4;
                g.DrawLine(gp, area.Left, y, area.Right, y);
                var x = area.Left + area.Width * i / 4;
                g.DrawLine(gp, x, area.Top, x, area.Bottom);
            }
        }

        var pts = new PointF[121];
        for (var i = 0; i <= 120; i++)
        {
            var t = i / 120.0;
            var v = EasingFunctions.Apply(_profile.Easing, t, _profile.PulseScale);
            pts[i] = new PointF(area.Left + (float)(t * area.Width), area.Bottom - (float)(v * area.Height));
        }
        using (var pen = new Pen(accent, 2.5f * DeviceDpi / 96f))
            g.DrawLines(pen, pts);

        TextRenderer.DrawText(g, "distância", Font, new Point(2, area.Top - 2), text);
        TextRenderer.DrawText(g, $"0 ms", Font, new Point(area.Left - 4, area.Bottom + 2), text);
        var end = $"{_profile.AnimationTimeMs} ms";
        var sz = TextRenderer.MeasureText(end, Font);
        TextRenderer.DrawText(g, end, Font, new Point(area.Right - sz.Width, area.Bottom + 2), text);
    }
}

/// <summary>
/// Pixel-precise scroll surface used to feel the settings. Native controls often round
/// scrolling to whole lines; this one honours every fractional wheel delta.
/// </summary>
internal sealed class ScrollTestCanvas : Control
{
    private const int WM_MOUSEHWHEEL = 0x020E;
    private const int Lines = 400;
    private double _offsetY, _offsetX;
    private int _messagesThisSecond, _messagesPerSecond;
    private readonly System.Windows.Forms.Timer _rate = new() { Interval = 1000 };

    public ScrollTestCanvas()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        _rate.Tick += (_, _) => { _messagesPerSecond = _messagesThisSecond; _messagesThisSecond = 0; Invalidate(); };
        _rate.Start();
    }

    private int LineHeight => (int)(Font.Height * 1.6);
    private int ContentHeight => Lines * LineHeight;
    private int ContentWidth => (int)(2400 * DeviceDpi / 96f);

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Focus();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _messagesThisSecond++;
        var px = e.Delta / 120.0 * SystemInformation.MouseWheelScrollLines * LineHeight;
        _offsetY = Math.Clamp(_offsetY - px, 0, Math.Max(0, ContentHeight - Height));
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEHWHEEL)
        {
            _messagesThisSecond++;
            var delta = (short)((long)m.WParam >> 16);
            var px = delta / 120.0 * 3 * Font.Height * 2;
            _offsetX = Math.Clamp(_offsetX + px, 0, Math.Max(0, ContentWidth - Width));
            Invalidate();
            m.Result = 0;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var dark = Application.IsDarkModeEnabled;
        var bg = dark ? Color.FromArgb(28, 28, 28) : Color.White;
        var stripe = dark ? Color.FromArgb(36, 36, 36) : Color.FromArgb(246, 248, 250);
        var fg = dark ? Color.FromArgb(220, 220, 220) : Color.FromArgb(30, 34, 40);
        var muted = dark ? Color.FromArgb(130, 130, 130) : Color.FromArgb(140, 145, 155);
        g.Clear(bg);

        var lh = LineHeight;
        var first = Math.Max(0, (int)(_offsetY / lh));
        var last = Math.Min(Lines - 1, (int)((_offsetY + Height) / lh) + 1);
        using var stripeBrush = new SolidBrush(stripe);
        for (var i = first; i <= last; i++)
        {
            var y = (int)Math.Round(i * lh - _offsetY);
            var x = (int)Math.Round(-_offsetX);
            if (i % 2 == 0) g.FillRectangle(stripeBrush, 0, y, Width, lh);
            if (i % 25 == 0)
            {
                using var band = new SolidBrush(Color.FromArgb(dark ? 70 : 40, Color.FromArgb(0x25, 0x8B, 0xF6)));
                g.FillRectangle(band, 0, y, Width, lh);
            }
            var text = $"{i + 1,4}   Linha de teste — gire a roda e observe a fluidez. Shift + roda rola na horizontal →  " +
                       new string('·', 40) + "  fim da linha " + (i + 1);
            TextRenderer.DrawText(g, text, Font, new Point(x + 12, y + (lh - Font.Height) / 2), i % 25 == 0 ? fg : (i % 5 == 0 ? fg : muted),
                TextFormatFlags.NoPadding | TextFormatFlags.NoClipping);
        }

        var badge = $"{_messagesPerSecond} eventos de roda/s";
        var size = TextRenderer.MeasureText(badge, Font);
        var r = new Rectangle(Width - size.Width - 20, 8, size.Width + 12, size.Height + 6);
        using (var b = new SolidBrush(Color.FromArgb(200, dark ? Color.Black : Color.White)))
            g.FillRectangle(b, r);
        TextRenderer.DrawText(g, badge, Font, new Point(r.X + 6, r.Y + 3), fg);

        // Scroll position indicator
        var track = Height - 16;
        var thumb = Math.Max(24, track * Height / Math.Max(1, ContentHeight));
        var pos = (int)((track - thumb) * (_offsetY / Math.Max(1, ContentHeight - Height)));
        using var tb = new SolidBrush(Color.FromArgb(120, muted));
        g.FillRectangle(tb, Width - 6, 8 + pos, 4, thumb);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _rate.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Asks for a process name, offering running apps and a "capture the window under the cursor" button.</summary>
internal sealed class AppPickerDialog : Form
{
    private readonly ComboBox _name = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };

    public string? Result => string.IsNullOrWhiteSpace(_name.Text) ? null : SettingsStore.Normalize(_name.Text);

    public AppPickerDialog(string title, AppFilter filter)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var running = System.Diagnostics.Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != 0; } catch { return false; } })
            .Select(p => p.ProcessName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _name.Items.AddRange(running);

        var capture = new Button { Text = "Capturar janela sob o cursor (3 s)", AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok;
        CancelButton = cancel;

        var countdown = 0;
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            countdown--;
            if (countdown > 0)
            {
                capture.Text = $"Posicione o cursor... {countdown}";
                return;
            }
            timer.Stop();
            Native.GetCursorPos(out var p);
            var app = filter.ProcessNameOf(filter.RootWindowAt(p));
            if (app != null) _name.Text = app;
            capture.Text = "Capturar janela sob o cursor (3 s)";
            capture.Enabled = true;
        };
        capture.Click += (_, _) =>
        {
            countdown = 3;
            capture.Enabled = false;
            capture.Text = $"Posicione o cursor... {countdown}";
            timer.Start();
        };
        FormClosed += (_, _) => timer.Dispose();

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = "Nome do processo (ex.: chrome, Code, notepad):", AutoSize = true });
        _name.Width = 360;
        layout.Controls.Add(_name);
        layout.Controls.Add(capture);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
    }
}
