// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

namespace Creamyscroller;

/// <summary>All settings, applied live: every change is saved and takes effect immediately.</summary>
internal sealed class SettingsForm : Form
{
    private readonly TrayApp _app;
    private readonly SettingsStore _store;
    private readonly List<Action> _refreshers = new();
    private readonly ToolTip _tips = new() { AutoPopDelay = 20000, InitialDelay = 300 };
    private readonly PageComboBox _profilePicker = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly EasingPreview _preview = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer _diagTimer = new() { Interval = 100 };
    private bool _loading;

    public SettingsForm(TrayApp app)
    {
        _app = app;
        _store = app.Store;

        Text = "Creamyscroller — Configurações";
        Icon = AppIcons.Create(true, 32);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(860, 760);
        MinimumSize = new Size(700, 560);

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        tabs.TabPages.Add(BuildScrollTab());
        tabs.TabPages.Add(BuildBehaviourTab());
        tabs.TabPages.Add(BuildAppsTab());
        tabs.TabPages.Add(BuildSystemTab());
        tabs.TabPages.Add(BuildTestTab());

        Controls.Add(tabs);
        Controls.Add(BuildFooter());

        Reload();
        _diagTimer.Start();
        FormClosed += (_, _) => { _diagTimer.Dispose(); _tips.Dispose(); };
    }

    // ───────────────────────── helpers ─────────────────────────

    private void Mutate(Action<AppSettings> change)
    {
        if (_loading) return;
        var s = _store.Current.Clone();
        change(s);
        _store.Update(s);
    }

    private ScrollProfile EditedProfile(AppSettings s)
    {
        var i = _profilePicker.SelectedIndex;
        return i <= 0 || i > s.AppProfiles.Count ? s.Default : s.AppProfiles[i - 1].Scroll;
    }

    private void MutateProfile(Action<ScrollProfile> change) => Mutate(s => change(EditedProfile(s)));

    private ScrollProfile CurrentProfile => EditedProfile(_store.Current);

    private void Reload()
    {
        _loading = true;
        try
        {
            foreach (var r in _refreshers) r();
            _preview.Profile = CurrentProfile;
        }
        finally
        {
            _loading = false;
        }
    }

    private static TabPage Page(string title, out TableLayoutPanel table)
    {
        var page = new TabPage(title) { AutoScroll = true, Padding = new Padding(16, 10, 16, 10) };
        table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        page.Controls.Add(table);
        return page;
    }

    private void Header(TableLayoutPanel t, string text)
    {
        var l = new Label
        {
            Text = text,
            AutoSize = true,
            Font = new Font(Font.FontFamily, 11.5f, FontStyle.Bold),
            Margin = new Padding(0, t.Controls.Count == 0 ? 4 : 18, 0, 6),
        };
        t.Controls.Add(l);
        t.SetColumnSpan(l, 3);
    }

    private void Help(TableLayoutPanel t, string? help)
    {
        if (string.IsNullOrEmpty(help)) return;
        var l = new Label
        {
            Text = help,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Font = new Font(Font.FontFamily, 8.5f),
            Margin = new Padding(3, 0, 3, 8),
            MaximumSize = new Size(760, 0),
        };
        t.Controls.Add(l);
        t.SetColumnSpan(l, 3);
    }

    private Label RowLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) };

    private TrackBar Slider(TableLayoutPanel t, string label, string? help, int min, int max, int step,
        Func<int> get, Action<int> set, Func<int, string> format)
    {
        var bar = new PageTrackBar
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = Math.Max(step, (max - min) / 10),
            TickStyle = TickStyle.None,
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 34,
        };
        var value = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3), Font = new Font(Font, FontStyle.Bold) };
        bar.ValueChanged += (_, _) =>
        {
            var v = (int)Math.Round((double)bar.Value / step) * step;
            v = Math.Clamp(v, min, max);
            value.Text = format(v);
            if (!_loading) set(v);
        };
        _refreshers.Add(() =>
        {
            bar.Value = Math.Clamp(get(), min, max);
            value.Text = format(bar.Value);
        });
        var name = RowLabel(label);
        t.Controls.Add(name);
        t.Controls.Add(bar);
        t.Controls.Add(value);
        if (help != null) { _tips.SetToolTip(name, help); _tips.SetToolTip(bar, help); }
        Help(t, help);
        return bar;
    }

    private CheckBox Check(TableLayoutPanel t, string text, string? help, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 2) };
        c.CheckedChanged += (_, _) => { if (!_loading) set(c.Checked); };
        _refreshers.Add(() => c.Checked = get());
        t.Controls.Add(c);
        t.SetColumnSpan(c, 3);
        if (help != null) _tips.SetToolTip(c, help);
        Help(t, help);
        return c;
    }

    private ComboBox Combo<T>(TableLayoutPanel t, string label, string? help, (T Value, string Text)[] items, Func<T> get, Action<T> set)
        where T : notnull
    {
        var c = new PageComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300, Anchor = AnchorStyles.Left };
        foreach (var it in items) c.Items.Add(it.Text);
        c.SelectedIndexChanged += (_, _) => { if (!_loading && c.SelectedIndex >= 0) set(items[c.SelectedIndex].Value); };
        _refreshers.Add(() =>
        {
            var v = get();
            var idx = Array.FindIndex(items, x => x.Value.Equals(v));
            c.SelectedIndex = idx >= 0 ? idx : 0;
        });
        var name = RowLabel(label);
        t.Controls.Add(name);
        t.Controls.Add(c);
        t.SetColumnSpan(c, 2);
        if (help != null) { _tips.SetToolTip(name, help); _tips.SetToolTip(c, help); }
        Help(t, help);
        return c;
    }

    private static string Fx(int tenths) => $"×{tenths / 10.0:0.0#}";

    // ───────────────────────── tabs ─────────────────────────

    private TabPage BuildScrollTab()
    {
        var page = Page("Rolagem", out var t);

        Header(t, "Perfil em edição");
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
        var add = new Button { Text = "Novo perfil de app...", AutoSize = true };
        var remove = new Button { Text = "Remover perfil", AutoSize = true };
        bar.Controls.Add(_profilePicker);
        bar.Controls.Add(add);
        bar.Controls.Add(remove);
        t.Controls.Add(bar);
        t.SetColumnSpan(bar, 3);
        Help(t, "O perfil Padrão vale para todos os aplicativos. Um perfil de app sobrescreve todas as opções desta aba só para aquele programa.");

        void FillProfiles()
        {
            var keep = Math.Max(0, _profilePicker.SelectedIndex);
            _profilePicker.Items.Clear();
            _profilePicker.Items.Add("Padrão (todos os apps)");
            foreach (var p in _store.Current.AppProfiles) _profilePicker.Items.Add("App: " + p.ProcessName);
            _profilePicker.SelectedIndex = Math.Min(keep, _profilePicker.Items.Count - 1);
            remove.Enabled = _profilePicker.SelectedIndex > 0;
        }
        _refreshers.Insert(0, FillProfiles);
        _profilePicker.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            remove.Enabled = _profilePicker.SelectedIndex > 0;
            Reload();
        };
        add.Click += (_, _) =>
        {
            using var dlg = new AppPickerDialog("Novo perfil de aplicativo", _app.Controller.Filter);
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is not { } name) return;
            var existing = _store.Current.AppProfiles.FindIndex(p => SettingsStore.SameApp(p.ProcessName, name));
            if (existing < 0)
            {
                Mutate(s => s.AppProfiles.Add(new AppProfile { ProcessName = name, Scroll = s.Default.Clone() }));
                existing = _store.Current.AppProfiles.Count - 1;
            }
            _loading = true;
            FillProfiles();
            _profilePicker.SelectedIndex = existing + 1;
            _loading = false;
            Reload();
        };
        remove.Click += (_, _) =>
        {
            var i = _profilePicker.SelectedIndex - 1;
            if (i < 0) return;
            Mutate(s => s.AppProfiles.RemoveAt(i));
            _profilePicker.SelectedIndex = 0;
            Reload();
        };

        Header(t, "Presets");
        var presets = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        foreach (var preset in Presets.All)
        {
            var b = new Button { Text = preset.Name, AutoSize = true };
            _tips.SetToolTip(b, preset.Description);
            b.Click += (_, _) =>
            {
                // Presets define the feel; direction and horizontal choices stay as the user set them.
                MutateProfile(p => p.ApplyFeel(preset.Make()));
                Reload();
            };
            presets.Controls.Add(b);
        }
        t.Controls.Add(presets);
        t.SetColumnSpan(presets, 3);
        Help(t, "Aplica a sensação ao perfil em edição (não altera inversão de direção nem opções horizontais). Passe o mouse sobre um botão para ver a descrição.");

        Header(t, "Distância e tempo");
        Slider(t, "Tamanho do passo", "Distância de cada clique da roda. 100% = distância normal do Windows.",
            20, 600, 5, () => CurrentProfile.StepSize, v => MutateProfile(p => p.StepSize = v), v => $"{v * 100 / 120}%");
        Slider(t, "Duração da animação", "Quanto tempo cada clique leva para deslizar até parar. Maior = mais \"macio\".",
            50, 1500, 10, () => CurrentProfile.AnimationTimeMs, v => { MutateProfile(p => p.AnimationTimeMs = v); _preview.Profile = CurrentProfile; }, v => $"{v} ms");

        Header(t, "Aceleração");
        Slider(t, "Janela de aceleração", "Cliques mais próximos que isto aceleram a rolagem. 0 desliga a aceleração.",
            0, 300, 5, () => CurrentProfile.AccelerationDeltaMs, v => MutateProfile(p => p.AccelerationDeltaMs = v), v => v == 0 ? "desligada" : $"{v} ms");
        Slider(t, "Aceleração máxima", "Multiplicador máximo quando você gira a roda rápido.",
            10, 100, 1, () => (int)Math.Round(CurrentProfile.AccelerationMax * 10), v => MutateProfile(p => p.AccelerationMax = v / 10.0), Fx);

        Header(t, "Curva de movimento");
        Combo(t, "Curva (easing)", "Como a velocidade diminui ao longo da animação.",
            new[]
            {
                (Easing.Pulse, "Pulso (inércia com arranque suave)"),
                (Easing.EaseOutCubic, "Suave (cúbica)"),
                (Easing.EaseOutQuint, "Quíntica (atrito, estilo macOS)"),
                (Easing.EaseOutExpo, "Exponencial (arranque rápido)"),
                (Easing.EaseOutCirc, "Circular"),
                (Easing.Linear, "Linear (velocidade constante)"),
            },
            () => CurrentProfile.Easing,
            v => { MutateProfile(p => p.Easing = v); _preview.Profile = CurrentProfile; });
        Slider(t, "Intensidade do pulso", "Só para a curva Pulso: maior = arranque mais rápido e deslize final mais longo.",
            5, 100, 1, () => (int)Math.Round(CurrentProfile.PulseScale * 10),
            v => { MutateProfile(p => p.PulseScale = v / 10.0); _preview.Profile = CurrentProfile; }, v => $"{v / 10.0:0.0}");

        var previewHost = new Panel { Height = 160, Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 8) };
        previewHost.Controls.Add(_preview);
        t.Controls.Add(previewHost);
        t.SetColumnSpan(previewHost, 3);

        Header(t, "Direção e eixo horizontal");
        Check(t, "Inverter rolagem vertical (\"natural\", como no Mac)", null,
            () => CurrentProfile.ReverseVertical, v => MutateProfile(p => p.ReverseVertical = v));
        Check(t, "Inverter rolagem horizontal", null,
            () => CurrentProfile.ReverseHorizontal, v => MutateProfile(p => p.ReverseHorizontal = v));
        Check(t, "Suavizar rolagem horizontal", "Inclui a roda inclinável e o Shift + roda.",
            () => CurrentProfile.SmoothHorizontal, v => MutateProfile(p => p.SmoothHorizontal = v));
        Slider(t, "Multiplicador horizontal", "Escala a distância da rolagem horizontal em relação à vertical.",
            3, 40, 1, () => (int)Math.Round(CurrentProfile.HorizontalMultiplier * 10), v => MutateProfile(p => p.HorizontalMultiplier = v / 10.0), Fx);

        Header(t, "Compatibilidade");
        Slider(t, "Granularidade mínima", "Menor pedaço enviado de uma vez. 1 = máxima fluidez. Use valores altos (ex.: 120) num perfil de app que role rápido demais ou aos saltos — alguns programas antigos tratam qualquer evento como um clique inteiro.",
            1, 120, 1, () => CurrentProfile.MinChunk, v => MutateProfile(p => p.MinChunk = v), v => v == 1 ? "1 (fluida)" : v.ToString());

        return page;
    }

    private TabPage BuildBehaviourTab()
    {
        var page = Page("Comportamento", out var t);
        var s = () => _store.Current;

        Header(t, "Teclas modificadoras");
        Check(t, "Shift + roda rola na horizontal", null, () => s().ShiftHorizontal, v => Mutate(x => x.ShiftHorizontal = v));
        Check(t, "Ctrl + roda usa o comportamento nativo (zoom)", "Recomendado: zoom suave costuma ficar estranho.", () => s().PassThroughCtrl, v => Mutate(x => x.PassThroughCtrl = v));
        Check(t, "Alt + roda usa o comportamento nativo", null, () => s().PassThroughAlt, v => Mutate(x => x.PassThroughAlt = v));
        Check(t, "Win + roda usa o comportamento nativo", null, () => s().PassThroughWin, v => Mutate(x => x.PassThroughWin = v));

        var keys = new[]
        {
            (SpeedKey.None, "Nenhuma"), (SpeedKey.Alt, "Alt"), (SpeedKey.Ctrl, "Ctrl"), (SpeedKey.Shift, "Shift"), (SpeedKey.Win, "Win"),
            (SpeedKey.RightAlt, "Alt direito (AltGr)"), (SpeedKey.RightCtrl, "Ctrl direito"),
            (SpeedKey.MouseButton4, "Botão lateral 4 do mouse (voltar)"), (SpeedKey.MouseButton5, "Botão lateral 5 do mouse (avançar)"),
            (SpeedKey.MiddleButton, "Botão do meio do mouse"),
        };
        Header(t, "Velocidade sob demanda");
        Help(t, "Segure a tecla escolhida enquanto gira a roda. Uma tecla usada aqui deixa de ter o comportamento nativo acima.");
        Combo(t, "Tecla de rolagem rápida", null, keys, () => s().FastKey, v => Mutate(x => x.FastKey = v));
        Slider(t, "Multiplicador rápido", null, 11, 100, 1, () => (int)Math.Round(s().FastMultiplier * 10), v => Mutate(x => x.FastMultiplier = v / 10.0), Fx);
        Combo(t, "Tecla de rolagem precisa", null, keys, () => s().SlowKey, v => Mutate(x => x.SlowKey = v));
        Slider(t, "Multiplicador preciso", null, 1, 9, 1, () => (int)Math.Round(s().SlowMultiplier * 10), v => Mutate(x => x.SlowMultiplier = v / 10.0), Fx);

        Header(t, "Interrupção da animação");
        Check(t, "Parar a rolagem ao clicar com o mouse", null, () => s().StopOnClick, v => Mutate(x => x.StopOnClick = v));
        Check(t, "Parar a rolagem quando o cursor sai da janela", "Evita que o resto do deslize role outra janela.", () => s().StopOnWindowChange, v => Mutate(x => x.StopOnWindowChange = v));

        Header(t, "Origem da entrada");
        Check(t, "Não suavizar entrada de alta resolução (touchpad de precisão, mouses com roda livre)",
            "Esses dispositivos já são suaves por natureza; suavizar de novo deixa a rolagem lenta e \"borrachuda\".",
            () => s().PassThroughHighResolution, v => Mutate(x => x.PassThroughHighResolution = v));
        Check(t, "Não suavizar rolagem gerada por outros programas",
            "Ex.: softwares de mouse (Logitech, Razer), área de trabalho remota, macros.",
            () => s().PassThroughForeignInjected, v => Mutate(x => x.PassThroughForeignInjected = v));

        Header(t, "Desempenho");
        Combo(t, "Taxa de atualização da animação",
            "Automático: cada monitor é animado na sua própria taxa, com timer de alta precisão. " +
            "V-Sync: segue a composição do Windows (em algumas máquinas fica menos regular). Monitores: " + ScrollEngine.DescribeMonitors() + ".",
            new[] { (0, "Automático: taxa do monitor sob o cursor — recomendado"), (-1, "V-Sync do Windows (DWM) — experimental"), (60, "60 Hz"), (75, "75 Hz"), (100, "100 Hz"), (120, "120 Hz"), (144, "144 Hz"), (165, "165 Hz"), (180, "180 Hz"), (240, "240 Hz"), (360, "360 Hz"), (500, "500 Hz") },
            () => s().FrameRate, v => Mutate(x => x.FrameRate = v));

        return page;
    }

    private TabPage BuildAppsTab()
    {
        var page = Page("Aplicativos", out var t);
        var s = () => _store.Current;

        Header(t, "Onde suavizar");
        var black = new RadioButton { Text = "Em todos os aplicativos, exceto os da lista (lista negra)", AutoSize = true };
        var white = new RadioButton { Text = "Somente nos aplicativos da lista (lista branca)", AutoSize = true };
        black.CheckedChanged += (_, _) => { if (!_loading && black.Checked) Mutate(x => x.FilterMode = FilterMode.Blacklist); };
        white.CheckedChanged += (_, _) => { if (!_loading && white.Checked) Mutate(x => x.FilterMode = FilterMode.Whitelist); };
        _refreshers.Add(() => { black.Checked = s().FilterMode == FilterMode.Blacklist; white.Checked = !black.Checked; });
        t.Controls.Add(black); t.SetColumnSpan(black, 3);
        t.Controls.Add(white); t.SetColumnSpan(white, 3);

        Header(t, "Lista de aplicativos");
        var list = new ListBox { Height = 260, Dock = DockStyle.Fill, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
        _refreshers.Add(() =>
        {
            list.Items.Clear();
            foreach (var a in s().FilterApps.OrderBy(a => a, StringComparer.OrdinalIgnoreCase)) list.Items.Add(a);
        });
        t.Controls.Add(list);
        t.SetColumnSpan(list, 3);

        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var add = new Button { Text = "Adicionar aplicativo...", AutoSize = true };
        var del = new Button { Text = "Remover selecionados", AutoSize = true };
        buttons.Controls.Add(add);
        buttons.Controls.Add(del);
        t.Controls.Add(buttons);
        t.SetColumnSpan(buttons, 3);
        add.Click += (_, _) =>
        {
            using var dlg = new AppPickerDialog("Adicionar aplicativo à lista", _app.Controller.Filter);
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is not { } name) return;
            if (AppFilter.IsListed(s().FilterApps, name)) return;
            Mutate(x => x.FilterApps.Add(name));
            Reload();
        };
        del.Click += (_, _) =>
        {
            var selected = list.SelectedItems.Cast<string>().ToList();
            Mutate(x => x.FilterApps.RemoveAll(a => selected.Any(sel => SettingsStore.SameApp(a, sel))));
            Reload();
        };
        Help(t, "Dica: adicione jogos e programas que já têm rolagem própria. O nome é o do processo (como aparece no Gerenciador de Tarefas, sem .exe).");

        Header(t, "Tela cheia");
        Check(t, "Desativar automaticamente quando a janela sob o cursor estiver em tela cheia (jogos, vídeos)", null,
            () => s().DisableInFullscreen, v => Mutate(x => x.DisableInFullscreen = v));

        return page;
    }

    private TabPage BuildSystemTab()
    {
        var page = Page("Sistema", out var t);
        var s = () => _store.Current;

        Header(t, "Geral");
        Check(t, "Rolagem suave ativada", null, () => s().Enabled, v => Mutate(x => x.Enabled = v));
        Check(t, "Iniciar com o Windows", null, () => Startup.IsEnabled, v =>
        {
            try { Startup.Set(v); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Creamyscroller"); }
        });
        Check(t, "Mostrar ícone na área de notificação", "Sem o ícone, abra o Creamyscroller de novo pelo executável para ver esta janela.",
            () => s().ShowTrayIcon, v => Mutate(x => x.ShowTrayIcon = v));
        Check(t, "Mostrar notificação ao ativar/pausar", null, () => s().ShowNotifications, v => Mutate(x => x.ShowNotifications = v));
        Combo(t, "Clique esquerdo no ícone", null,
            new[] { (TrayClickAction.Toggle, "Ativar / pausar"), (TrayClickAction.OpenSettings, "Abrir configurações"), (TrayClickAction.Nothing, "Nada") },
            () => s().TrayClick, v => Mutate(x => x.TrayClick = v));

        Header(t, "Atalho global para ativar/pausar");
        Check(t, "Usar atalho global", null, () => s().ToggleHotkey.Enabled, v => Mutate(x => x.ToggleHotkey.Enabled = v));
        var box = new TextBox { ReadOnly = true, Width = 300, Anchor = AnchorStyles.Left, Cursor = Cursors.Hand };
        var status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 3, 3) };
        void ShowHotkey()
        {
            box.Text = s().ToggleHotkey.ToString();
            status.Text = _app.HotkeyOk ? "" : "⚠ em uso por outro programa";
            status.ForeColor = Color.IndianRed;
        }
        _refreshers.Add(ShowHotkey);
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Tab && e.Modifiers is Keys.None or Keys.Shift) return; // keep keyboard navigation
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
            if (e.KeyCode is Keys.Back or Keys.Delete or Keys.Escape)
            {
                Mutate(x => x.ToggleHotkey.Key = Keys.None);
            }
            else
            {
                var win = Native.IsDown(Native.VK_LWIN) || Native.IsDown(Native.VK_RWIN);
                if (!e.Control && !e.Alt && !win && !e.Shift && e.KeyCode is not (>= Keys.F1 and <= Keys.F24)) return; // require a modifier for normal keys
                Mutate(x =>
                {
                    x.ToggleHotkey.Key = e.KeyCode;
                    x.ToggleHotkey.Ctrl = e.Control;
                    x.ToggleHotkey.Alt = e.Alt;
                    x.ToggleHotkey.Shift = e.Shift;
                    x.ToggleHotkey.Win = win;
                });
            }
            BeginInvoke(ShowHotkey);
        };
        t.Controls.Add(RowLabel("Combinação"));
        t.Controls.Add(box);
        t.Controls.Add(status);
        Help(t, "Clique na caixa e pressione a combinação desejada. Backspace remove o atalho.");

        Check(t, "Registrar cada evento da roda no log (diagnóstico)", "Útil para descobrir por que um app não está suave. Deixe desligado no uso normal.",
            () => s().DebugLog, v => Mutate(x => x.DebugLog = v));

        Header(t, "Configurações");
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        var export = new Button { Text = "Exportar...", AutoSize = true };
        var import = new Button { Text = "Importar...", AutoSize = true };
        var reset = new Button { Text = "Restaurar padrões", AutoSize = true };
        var folder = new Button { Text = "Abrir pasta (config e log)", AutoSize = true };
        row.Controls.AddRange(new Control[] { export, import, reset, folder });
        t.Controls.Add(row);
        t.SetColumnSpan(row, 3);

        export.Click += (_, _) =>
        {
            using var d = new SaveFileDialog { Filter = "Configurações Creamyscroller (*.json)|*.json", FileName = "creamyscroller-config.json" };
            if (d.ShowDialog(this) == DialogResult.OK) File.WriteAllText(d.FileName, SettingsStore.Serialize(_store.Current));
        };
        import.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Configurações Creamyscroller (*.json)|*.json" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                _store.Update(SettingsStore.Deserialize(File.ReadAllText(d.FileName)));
                Reload();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Arquivo inválido: " + ex.Message, "Creamyscroller");
            }
        };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Restaurar todas as configurações para o padrão? Perfis e listas de apps serão apagados.", "Creamyscroller",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _store.Update(new AppSettings());
            Reload();
        };
        folder.Click += (_, _) =>
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            System.Diagnostics.Process.Start("explorer.exe", SettingsStore.Folder);
        };

        Header(t, "Sobre");
        var version = typeof(SettingsForm).Assembly.GetName().Version?.ToString(3) ?? "";
        var about = new LinkLabel
        {
            AutoSize = true,
            MaximumSize = new Size(760, 0),
            Margin = new Padding(3, 0, 3, 8),
            Text = $"Creamyscroller {version} · Copyright © 2026 Renan Leitão\r\n" +
                   "Software livre sob a GNU GPL v3 ou posterior, SEM QUALQUER GARANTIA. Você pode usar, estudar, modificar e " +
                   "redistribuir este programa nos termos da licença.\r\n" +
                   "Código-fonte: https://github.com/Lobbyboya/creamyscroller",
        };
        const string Url = "https://github.com/Lobbyboya/creamyscroller";
        about.Links.Add(about.Text.IndexOf(Url, StringComparison.Ordinal), Url.Length, Url);
        about.LinkClicked += (_, e) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo((string)e.Link!.LinkData!) { UseShellExecute = true });
        t.Controls.Add(about);
        t.SetColumnSpan(about, 3);

        return page;
    }

    private TabPage BuildTestTab()
    {
        var page = new TabPage("Teste") { Padding = new Padding(12) };
        var canvas = new ScrollTestCanvas { Dock = DockStyle.Fill };
        var diag = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 70, Padding = new Padding(4, 8, 4, 4) };
        var hint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 44,
            Text = "Passe o mouse sobre a área abaixo e gire a roda. Mude as opções nas outras abas e volte aqui — tudo é aplicado na hora. " +
                   "O diagnóstico mostra o que o Creamyscroller decidiu para cada evento, em qualquer programa.",
        };
        page.Controls.Add(canvas);
        page.Controls.Add(diag);
        page.Controls.Add(hint);

        _diagTimer.Tick += (_, _) =>
        {
            if (!page.Visible) return;
            var c = _app.Controller;
            diag.Text = $"Último evento: {c.LastEvent}\r\n" +
                        $"Eventos recebidos: {Interlocked.Read(ref c.EventCount)}   ·   Hook: {(c.HookInstalled ? "ativo" : "FALHOU")}   ·   " +
                        $"Monitores: {ScrollEngine.DescribeMonitors()}   ·   Estado: {(_store.Current.Enabled ? "ativado" : "pausado")}";
        };
        return page;
    }

    private Control BuildFooter()
    {
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(8),
        };
        var close = new Button { Text = "Fechar", AutoSize = true };
        close.Click += (_, _) => Close();
        var note = new Label
        {
            Text = "As alterações são salvas e aplicadas automaticamente.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 8, 20, 3),
        };
        footer.Controls.Add(close);
        footer.Controls.Add(note);
        CancelButton = close;
        return footer;
    }
}
