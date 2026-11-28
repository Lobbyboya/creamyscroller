// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using Microsoft.Win32;

namespace Creamyscroller;

internal sealed class TrayApp : ApplicationContext
{
    private readonly SettingsStore _store = new();
    private readonly ScrollController _controller;
    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkey = new();
    private readonly Control _invoker = new();
    private readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 5 * 60 * 1000 };
    private readonly RegisteredWaitHandle _showWait;
    private readonly ToolStripMenuItem _enabledItem, _startupItem;
    private Icon? _icon;
    private SettingsForm? _form;

    public TrayApp(EventWaitHandle showSignal, bool openSettings)
    {
        _invoker.CreateControl();
        _controller = new ScrollController(_store);

        _enabledItem = new ToolStripMenuItem("Rolagem suave ativada", null, (_, _) => SetEnabled(!_store.Current.Enabled));
        _startupItem = new ToolStripMenuItem("Iniciar com o Windows", null, (_, _) => ToggleStartup());
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add("Configurações...", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_startupItem);
        menu.Items.Add("Abrir pasta de configurações", null, (_, _) => OpenFolder());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitThread());
        menu.Opening += (_, _) => RefreshMenu();

        _tray = new NotifyIcon { ContextMenuStrip = menu, Text = "Creamyscroller" };
        _tray.MouseClick += OnTrayClick;
        _tray.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

        _hotkey.Pressed += () => SetEnabled(!_store.Current.Enabled, notify: true);
        _store.Changed += _ => _invoker.BeginInvoke(ApplySettings);

        _watchdog.Tick += (_, _) => _controller.ReinstallHook();
        _watchdog.Start();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        // A second launch of the exe signals us to show the settings window.
        _showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => _invoker.BeginInvoke(ShowSettings), null, -1, false);

        ApplySettings();
        if (!_controller.HookInstalled)
            MessageBox.Show("Não foi possível instalar o hook do mouse. Veja o log na pasta de configurações.", "Creamyscroller", MessageBoxButtons.OK, MessageBoxIcon.Error);

        if (openSettings || !_store.Current.ShowTrayIcon) ShowSettings();
    }

    public SettingsStore Store => _store;
    public ScrollController Controller => _controller;

    private void ApplySettings()
    {
        var s = _store.Current;
        _icon?.Dispose();
        _icon = AppIcons.Create(s.Enabled);
        _tray.Icon = _icon;
        _tray.Text = s.Enabled ? "Creamyscroller — ativado" : "Creamyscroller — pausado";
        _tray.Visible = s.ShowTrayIcon;
        HotkeyOk = _hotkey.Register(s.ToggleHotkey);
    }

    public bool HotkeyOk { get; private set; } = true;

    private void RefreshMenu()
    {
        _enabledItem.Checked = _store.Current.Enabled;
        _startupItem.Checked = Startup.IsEnabled;
    }

    private void SetEnabled(bool enabled, bool notify = false)
    {
        var s = _store.Current.Clone();
        s.Enabled = enabled;
        _store.Update(s);
        if (notify && s.ShowNotifications && s.ShowTrayIcon)
            _tray.ShowBalloonTip(1500, "Creamyscroller", enabled ? "Rolagem suave ativada" : "Rolagem suave pausada", ToolTipIcon.None);
    }

    private void ToggleStartup()
    {
        try
        {
            Startup.Set(!Startup.IsEnabled);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Não foi possível alterar a inicialização: " + ex.Message, "Creamyscroller");
        }
    }

    private void OnTrayClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        switch (_store.Current.TrayClick)
        {
            case TrayClickAction.Toggle: SetEnabled(!_store.Current.Enabled, notify: true); break;
            case TrayClickAction.OpenSettings: ShowSettings(); break;
        }
    }

    public void ShowSettings()
    {
        if (_form is { IsDisposed: false })
        {
            if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;
            _form.Activate();
            return;
        }
        _form = new SettingsForm(this);
        // Without a tray icon the app keeps running; relaunching the exe reopens this window.
        _form.FormClosed += (_, _) => _form = null;
        _form.Show();
        _form.Activate();
    }

    private static void OpenFolder()
    {
        Directory.CreateDirectory(SettingsStore.Folder);
        System.Diagnostics.Process.Start("explorer.exe", SettingsStore.Folder);
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) _controller.ReinstallHook();
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            _controller.ReinstallHook();
    }

    protected override void ExitThreadCore()
    {
        _form?.Close();
        _tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _showWait.Unregister(null);
            _watchdog.Dispose();
            _controller.Dispose();
            _hotkey.Dispose();
            _tray.Dispose();
            _icon?.Dispose();
            _invoker.Dispose();
        }
        base.Dispose(disposing);
    }
}
