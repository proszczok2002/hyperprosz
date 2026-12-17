using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms.Automation;

namespace HyperProsz;

internal sealed partial class MainForm : Form
{
    private readonly TimerChoice[] offTimes =
        [new(0, T("Nigdy", "Never")), new(600, T("10 minut", "10 minutes")),
         new(1200, T("20 minut", "20 minutes")), new(1800, T("30 minut", "30 minutes"))];

    private readonly CancellationTokenSource closing = new();
    private readonly NativeTabs tabs = new() { Dock = DockStyle.Fill, TabIndex = 2 };
    private readonly TabPage[] devicePages;
    private TabPage? tabToRestore;
    private readonly TabPage quadPage = new(T("Ustawienia mikrofonu", "Microphone settings"));
    private readonly TextBox headsetStatus = Readout(T("Stan słuchawek", "Headset status"), 62);
    private readonly TextBox physicalMute = Readout(T("Wyciszenie sprzętowe QuadCast 2", "QuadCast 2 hardware mute"), 42);
    private readonly TextBox result = Readout(T("Komunikat hyperprosz", "hyperprosz message"), 42);
    private readonly DeviceCheckBox headsetMute = Check(T("Wycisz &mikrofon w słuchawkach", "Hardware &mute for headset microphone"));
    private readonly DeviceCheckBox sidetone = Check(T("Włącz po&dsłuch mikrofonu", "Enable m&icrophone sidetone"));
    private readonly DeviceCheckBox voicePrompts = Check(T("Włącz komunikaty &głosowe", "Enable voice &prompts"));
    private readonly ComboBox timer = Choices();
    private readonly DeviceEdit<int> autoOffEdit;
    private readonly Button applyHeadset = Push(T("Zastosuj ustawienia słu&chawek", "&Apply headset settings"));
    private readonly Button applyEq = Push(T("Zastosuj &korektor w słuchawkach", "Apply e&qualizer to headset"));
    private readonly Button flattenEq = Push(T("Wstaw płask&i profil korektora", "Loa&d flat equalizer profile"));
    private readonly NumericUpDown[] bands = new NumericUpDown[CloudProtocol.BandCount];
    private readonly AudioControls cloudAudio;
    private readonly AudioControls quadAudio;
    private CloudState cloud = new();
    private bool fillingBands;
    private bool busy;
    private bool monitoringDisposed;
    private bool monitoringStarted;
    private readonly bool startHardware;

    internal MainForm(bool startHardware = true, AppSettings? settings = null, string? settingsPath = null,
        UpdateService? updates = null, bool checkAtStartup = false)
    {
        this.settings = settings ?? new();
        this.settingsPath = settingsPath;
        this.startHardware = startHardware;
        this.updates = updates;
        this.checkAtStartup = checkAtStartup;
        Text = ProductInfo.Caption;
        AccessibleName = Text;
        Icon = ProductInfo.ApplicationIcon;
        Font = SystemFonts.MessageBoxFont;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(575, 470);
        ClientSize = new Size(705, 675);

        var menu = new MenuStrip { Dock = DockStyle.Fill, TabIndex = 0 };
        var file = new ToolStripMenuItem(T("&Plik", "&File"));
        file.DropDownItems.Add(CreateMenuItem(T("&Odśwież urządzenia", "&Refresh devices"), Keys.F5, RefreshAsync));
        file.DropDownItems.Add(CreateMenuItem(T("&Wczytaj profil korektora…", "&Open equalizer profile…"), Keys.Control | Keys.O, () => EditProfile(save: false)));
        file.DropDownItems.Add(CreateMenuItem(T("&Zapisz profil korektora…", "&Save equalizer profile…"), Keys.Control | Keys.Shift | Keys.S, () => EditProfile(save: true)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(CreateMenuItem(T("Schowaj do zasob&nika", "&Hide to tray"), Keys.None, () =>
        {
            Close();
            return Task.CompletedTask;
        }));
        file.DropDownItems.Add(CreateMenuItem(T("Za&kończ program", "E&xit"), Keys.None, () =>
        {
            ExitApplication();
            return Task.CompletedTask;
        }));
        var help = new ToolStripMenuItem(T("Pom&oc", "&Help"));
        help.DropDownItems.Add(CreateMenuItem(T("&Obsługa klawiaturą", "&Keyboard controls"), Keys.F1, () =>
        {
            MessageBox.Show(this,
                T("Tab i Shift+Tab przechodzą między polami. Na liście zakładek użyj strzałek. Ctrl+Tab zmienia zakładkę. " +
                    "F5 odświeża sprzęt. F6 przenosi do komunikatu, a F7 przypomina ostatnią zmianę sprzętu. " +
                    "Domyślnie zmiany urządzeń działają w locie. Po odznaczeniu tego pola użyj Zastosuj przy ustawieniach urządzenia. " +
                    "Wpisaną liczbę zatwierdzisz klawiszem Enter lub przejściem do innego pola.\n\n" +
                    "Alt+F4 chowa okno do zasobnika. Windows+B przenosi do zasobnika, a Shift+F10 otwiera menu wybranej ikony. " +
                    "Opcjonalny Ctrl+Shift+F11 pokazuje i chowa okno. Włączysz go w Ustawieniach. " +
                    "Domyślne kombinacje Ctrl+Shift+F10 i Ctrl+Shift+F8 przełączają wyciszenie i charakterystykę QuadCast 2. Każdy skrót włączysz i zmienisz w ustawieniach. " +
                    "Cloud III S Wireless sterujesz przez odbiornik USB 2,4 GHz.",
                  "Use Tab and Shift+Tab to move between fields, arrow keys on the tab list, and Ctrl+Tab to switch tabs. " +
                    "F5 refreshes devices. F6 focuses the status message and F7 recalls the last device change. " +
                    "Device changes apply automatically by default. Clear the checkbox to use Apply in the device settings. " +
                    "Press Enter or leave a numeric field to confirm a typed value.\n\n" +
                    "Alt+F4 hides the window. Windows+B moves focus to the notification area. Shift+F10 opens the selected icon's menu. " +
                    "Enable the optional Ctrl+Shift+F11 shortcut in Settings to show and hide the window. " +
                    "The default Ctrl+Shift+F10 and Ctrl+Shift+F8 combinations toggle mute and cycle the QuadCast 2 polar pattern. Enable or edit each shortcut in Settings. " +
                    "Control the Cloud III S Wireless through its 2.4 GHz USB receiver."),
                T("Obsługa hyperprosz", "Using hyperprosz"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return Task.CompletedTask;
        }));
        var check = CreateMenuItem(T("Sprawdź &aktualizacje…", "Check for &updates…"), Keys.None, CheckFromMenuAsync);
        check.Enabled = updates is not null;
        help.DropDownItems.Add(check);
        menu.Items.AddRange([file, CreateNvdaMenu(), help]);
        MainMenuStrip = menu;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, TabStop = false };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(menu, 0, 0);
        AddLiveMode(root);
        root.Controls.Add(tabs, 0, 2);
        result.TabIndex = 3;
        result.Margin = new Padding(9, 4, 9, 3);
        root.Controls.Add(result, 0, 3);
        root.Controls.Add(Footer(), 0, 4);
        Controls.Add(root);

        var headsetPage = new TabPage(T("Ustawienia słuchawek", "Headset settings"));
        var eqPage = new TabPage(T("Korektor słuchawek", "Headset equalizer"));
        var quadSoundPage = new TabPage(T("Ustawienia dźwięku mikrofonu", "Microphone sound settings"));
        devicePages = [headsetPage, eqPage, quadPage, quadSoundPage];
        tabs.TabPages.AddRange(devicePages);

        var headsetGrid = Page(headsetPage);
        Add(headsetGrid, headsetStatus);
        var cloudControls = Group(headsetGrid, T("Ustawienia w słuchawkach", "Headset settings"));
        Add(cloudControls, headsetMute);
        Add(cloudControls, sidetone);
        Add(cloudControls, voicePrompts);
        BindHeadsetSwitch(headsetMute, HardwareSignal.HeadsetMicrophone);
        BindHeadsetSwitch(sidetone, HardwareSignal.HeadsetSidetone);
        BindHeadsetSwitch(voicePrompts, HardwareSignal.HeadsetVoicePrompts);
        autoOffEdit = new(DisplayTimer);
        WhenChoiceChanges(timer, () =>
        {
            if (timer.SelectedItem is TimerChoice choice && autoOffEdit.Edit(choice.Seconds))
                QueueLiveChange(HardwareSignal.HeadsetAutoOff, () => ApplyHeadsetAsync(HardwareSignal.HeadsetAutoOff));
        });
        AddField(cloudControls, T("Wyłącz po &bezczynności", "Power &off when idle"), timer);
        Add(cloudControls, applyHeadset);
        applyHeadset.Click += async (_, _) => await ApplyHeadsetAsync();
        cloudAudio = new AudioControls(this, headsetGrid, T("Poziomy w Windows", "Windows audio levels"), T("słuchawek", "headset"), hasPlayback: true);
        var soundSettings = Push(T("Otwórz &ustawienia dźwięku Windows", "Open Windows &sound settings"));
        soundSettings.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true })?.Dispose(); }
            catch (Win32Exception error) { Report(error.Message, error: true); }
        };
        Add(headsetGrid, soundSettings);

        BuildEqualizer(Page(eqPage));

        var quadGrid = Page(quadPage);
        Add(quadGrid, physicalMute);
        quadPatternEdit = new(pattern =>
        {
            quadPattern.Enabled = pattern is not null;
            quadPattern.SelectedIndex = pattern is { } value ? (int)value : -1;
        });
        BuildQuadSettings(quadGrid);
        var quadSound = Page(quadSoundPage);
        BuildQuadPanel(quadGrid, quadSound);
        quadAudio = new AudioControls(this, quadSound, T("Wejście QuadCast 2 w Windows", "QuadCast 2 input in Windows"), "QuadCast 2", hasPlayback: false);

        result.Text = T("F5 odświeża stan. F6 przenosi do komunikatu.", "F5 refreshes devices. F6 focuses the status message.");
        Shown += async (_, _) =>
        {
            FocusDevicePage();
            await StartSessionAsync();
        };
        if (settingsPath is not null)
            CreateTray();
        AppAppearance.Apply(this, this.settings.Theme, trayMenu);
        DisplayCloud(new());
        DisplayQuadSettings(new());
    }

    private async Task StartSessionAsync()
    {
        await StartDevicesAsync();
        if (!monitoringDisposed)
            StartAutomaticUpdateChecks();
    }

    private async Task StartDevicesAsync()
    {
        if (!startHardware || monitoringStarted || monitoringDisposed)
            return;
        monitoringStarted = true;
        var cancellation = closing.Token;
        await RefreshAsync();
        if (!cancellation.IsCancellationRequested)
            StartMonitoring(cancellation);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !monitoringDisposed)
        {
            monitoringDisposed = true;
            closing.Cancel();
            applyTimer.Dispose();
            hardwareTimer.Dispose();
            headsetReadTimer.Dispose();
            trayFocusDelay.Dispose();
            trayFocus?.Dispose();
            updateTimer.Dispose();
            tray?.Dispose();
            trayMenu?.Dispose();
            _ = Task.Run(speaker.Dispose);
            closing.Dispose();
            foreach (var page in devicePages)
                if (page.Parent is null)
                    page.Dispose();
        }
        base.Dispose(disposing);
    }

    private Control Footer()
    {
        var panel = new FlowLayoutPanel
        {
            Padding = new Padding(7, 2, 7, 5), Anchor = AnchorStyles.Right, FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true, WrapContents = false, TabIndex = 4, TabStop = false
        };
        var close = Push(T("Schowa&j do zasobnika", "Hide to tra&y"));
        close.TabIndex = 3;
        close.Click += (_, _) => Close();
        var settingsButton = Push(T("Ustawienia…", "Settings…"));
        settingsButton.TabIndex = 1;
        settingsButton.Click += async (_, _) => await ShowSettingsAsync();
        var support = Push(T("Wspa&rcie i kontakt…", "Suppor&t and contact…"));
        support.TabIndex = 2;
        support.Click += (_, _) =>
        {
            using var dialog = new SupportDialog(settings.Theme);
            dialog.ShowDialog(this);
        };
        var refresh = Push(T("Odśwież (F5)", "Refresh (F5)"));
        refresh.TabIndex = 0;
        refresh.Click += async (_, _) => await RefreshAsync();
        panel.Controls.AddRange([refresh, settingsButton, support, close]);
        return panel;
    }

    private void BuildEqualizer(TableLayoutPanel grid)
    {
        Add(grid, new Label
        {
            Text = T("Edytor profilu. Słuchawki nie udostępniają odczytu zapisanych wartości pasm.", "Profile editor. Saved band values cannot be read from the headset."),
            AutoSize = true,
            UseMnemonic = false
        });
        var preset = Choices();
        preset.Items.AddRange([T("Płasko", "Flat"), T("Podbity bas", "Bass boost"), T("Wyraźna mowa", "Clear speech")]);
        preset.SelectedIndex = 0;
        AddField(grid, T("Profil &startowy", "&Preset"), preset);
        var loadPreset = Push(T("Wstaw &wartości profilu", "Load preset va&lues"));
        Add(grid, loadPreset);

        var bandGrid = Group(grid, T("Pasma korektora", "Equalizer bands"));
        for (int index = 0; index < bands.Length; index++)
        {
            var band = Number(-CloudProtocol.MaxGain, CloudProtocol.MaxGain, decimals: 2, increment: 0.5m);
            bands[index] = band;
            band.ValueChanged += (_, _) =>
            {
                if (!fillingBands)
                    QueueEqualizerChange();
            };
            int hertz = CloudProtocol.Frequencies[index];
            AddField(bandGrid, $"{hertz} Hz (dB)", band, T($"Pasmo {hertz} herców, decybele", $"Band {hertz} hertz, decibels"));
        }
        WhenChoiceChanges(preset, LoadPreset);
        loadPreset.Click += (_, _) => LoadPreset();

        void LoadPreset()
        {
            decimal[] values = preset.SelectedIndex switch
            {
                1 => [3, 4, 3, 1, 0, 0, 0, 0, 0, 0],
                2 => [-3, -2, -2, -1, 0, 1, 2, 3, 1, 0],
                _ => new decimal[bands.Length]
            };
            LoadGains(values);
        }

        var files = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, TabStop = false };
        var open = Push(T("Wcz&ytaj profil…", "&Open profile…"));
        open.Click += async (_, _) => await EditProfile(save: false);
        var save = Push(T("Z&apisz profil…", "&Save profile…"));
        save.TabIndex = 1;
        save.Click += async (_, _) => await EditProfile(save: true);
        files.Controls.AddRange([open, save]);
        Add(grid, files);
        applyEq.Click += async (_, _) => await SendEqualizerAsync();
        flattenEq.Click += (_, _) => LoadGains(new decimal[bands.Length]);
        Add(grid, applyEq);
        Add(grid, flattenEq);
    }

    private Task RefreshAsync() => WorkAsync(T("Odczytuję urządzenia.", "Reading devices."), async () =>
    {
        var errors = new List<string>();
        DisplayCloud(await TryReadAsync(() => CloudHeadset.ReadAsync(closing.Token), errors, new CloudState()));
        cloudAudio.Display(await TryReadAsync(() => Task.FromResult(WindowsAudio.Read(WindowsAudio.CloudName)),
            errors, new AudioPair(null, null)));
        quadAudio.Display(await TryReadAsync(() => Task.FromResult(WindowsAudio.Read(WindowsAudio.QuadCastName)),
            errors, new AudioPair(null, null)));
        DisplayQuadSettings(await TryReadAsync(() => QuadCastController.ReadAsync(closing.Token), errors, new QuadSettings()));
        UpdateDeviceTabs();
        tabToRestore = null;
        string message = tabs.TabPages.Count == 0 ? NoDevicesMessage :
            T("Odczyt zakończony. Stan znajdziesz na zakładkach.", "Refresh complete. Device status is available on each tab.");
        Report(errors.Count == 0 ? message : string.Join(" ", errors), errors.Count > 0);
    });

    private static async Task<T> TryReadAsync<T>(Func<Task<T>> read, List<string> errors, T empty)
    {
        try { return await Task.Run(read); }
        catch (Exception error) when (DeviceError(error))
        {
            errors.Add(error.Message);
            return empty;
        }
    }

    internal void DisplayCloud(CloudState state, bool completed = false, bool announceLink = false)
    {
        cloud = state;
        Stage(new(HardwareSignal.HeadsetLink, Bit(state.Linked), announceLink));
        Stage(new(HardwareSignal.HeadsetCharging, state.Charging, false));
        Stage(new(HardwareSignal.HeadsetMicrophone, Bit(state.MicrophoneMuted), false));
        Stage(new(HardwareSignal.HeadsetSidetone, Bit(state.Sidetone), false));
        Stage(new(HardwareSignal.HeadsetVoicePrompts, Bit(state.VoicePrompts), false));
        Stage(new(HardwareSignal.HeadsetAutoOff, state.AutoOff, false));
        headsetStatus.Text = state switch
        {
            { Receiver: null } => T("Podłącz odbiornik USB Cloud III S Wireless.", "Connect the Cloud III S Wireless USB receiver."),
            { Linked: false } => T("Odbiornik podłączony. Włącz słuchawki i wybierz tryb 2,4 GHz.", "Receiver connected. Turn on the headset and select 2.4 GHz mode."),
            { Linked: null } => T("Odbiornik podłączony. Słuchawki nie odpowiedziały.", "Receiver connected. The headset did not respond."),
            _ => T("HyperX Cloud III S Wireless. Połączono przez USB 2,4 GHz. ",
                   "HyperX Cloud III S Wireless. Connected through the 2.4 GHz USB receiver. ") +
                T("Bateria: ", "Battery: ") + (state.Battery is int value ? $"{value}%. " : T("Brak odczytu. ", "Unavailable. ")) +
                (state.Charging switch
                {
                    0 => T("Nie ładuje się.", "Not charging."),
                    1 => T("Ładowanie.", "Charging."),
                    2 => T("Naładowane.", "Fully charged."),
                    _ => T("Brak odczytu ładowania.", "Charging status unavailable.")
                })
        };

        headsetMute.Display(state.MicrophoneMuted, completed);
        sidetone.Display(state.Sidetone, completed);
        voicePrompts.Display(state.VoicePrompts, completed);
        autoOffEdit.Display(state.Linked == true ? state.AutoOff : null, completed);
        applyHeadset.Enabled = state.Linked == true;
        applyEq.Enabled = state.Linked == true;
        flattenEq.Enabled = state.Linked == true;
        UpdateDeviceTabs();
    }

    private void DisplayTimer(int? shownTimer)
    {
        if (timer.Items.Count == 0)
            timer.Items.AddRange(offTimes);
        var current = timer.Items.Cast<TimerChoice>().FirstOrDefault(item => item.Seconds == shownTimer);
        if (current is null && shownTimer is int seconds)
        {
            current = new(seconds, T($"Niestandardowo: {seconds} sekund", $"Custom: {seconds} seconds"));
            timer.Items.Add(current);
        }
        if (!ReferenceEquals(timer.SelectedItem, current))
            timer.SelectedIndex = current is null ? -1 : timer.Items.IndexOf(current);
        for (int index = timer.Items.Count - 1; index >= offTimes.Length; index--)
        {
            if (!ReferenceEquals(timer.Items[index], current))
                timer.Items.RemoveAt(index);
        }
        timer.Enabled = cloud.Linked == true;
    }

    private void BindHeadsetSwitch(DeviceCheckBox check, HardwareSignal signal) =>
        check.Edited += () => QueueLiveChange(signal, () => ApplyHeadsetAsync(signal));

    private Task ApplyHeadsetAsync(HardwareSignal? only = null) => WorkAsync("", async () =>
    {
        if (cloud.Linked != true)
            return;

        (DeviceCheckBox Field, CloudSwitch Command, HardwareSignal Signal)[] switches =
        [
            (headsetMute, CloudSwitch.MicrophoneMute, HardwareSignal.HeadsetMicrophone),
            (sidetone, CloudSwitch.Sidetone, HardwareSignal.HeadsetSidetone),
            (voicePrompts, CloudSwitch.VoicePrompts, HardwareSignal.HeadsetVoicePrompts)
        ];
        var changes = new List<(HardwareSignal Signal, int Value, Func<Task> Write)>();
        foreach (var (field, command, signal) in switches)
        {
            if ((only is null || only == signal) && field.BeginWrite() is bool value)
                changes.Add((signal, value ? 1 : 0, () => CloudHeadset.SetSwitchAsync(command, value, closing.Token)));
        }

        if ((only is null or HardwareSignal.HeadsetAutoOff) && autoOffEdit.BeginWrite() is int seconds)
            changes.Add((HardwareSignal.HeadsetAutoOff, seconds, () => CloudHeadset.SetAutoOffAsync(seconds, closing.Token)));

        if (changes.Count == 0)
        {
            if (only is null)
                ReportDeviceChanges([]);
            return;
        }

        result.Text = T("Zapisuję ustawienia słuchawek.", "Saving headset settings.");
        var errors = new List<string>();
        var saved = new List<HardwareMessage>();
        writingHeadset = true;
        try
        {
            foreach (var (signal, value, write) in changes)
            {
                try
                {
                    await Task.Run(write);
                    saved.Add(HardwareNotifications.Describe(signal, value));
                }
                catch (Exception error) when (DeviceError(error))
                {
                    errors.Add(signal == HardwareSignal.HeadsetSidetone && value == 1 && cloud.MicrophoneMuted == true
                        ? T("Słuchawki nie przyjęły zmiany podsłuchu. Sprawdź wyciszenie sprzętowe mikrofonu.",
                            "The headset rejected the sidetone change. Check its hardware microphone mute.")
                        : error.Message);
                }
            }

            DisplayCloud(await TryReadAsync(() => CloudHeadset.ReadAsync(closing.Token), errors, new CloudState()), completed: true);
        }
        finally { writingHeadset = false; }
        ReportDeviceChanges(saved, errors);
    });

    private void QueueEqualizerChange()
    {
        if (cloud.Linked == true)
            QueueLiveChange(HardwareSignal.HeadsetEqualizer, () => cloud.Linked == true ? SendEqualizerAsync() : Task.CompletedTask);
    }

    private Task SendEqualizerAsync()
    {
        var gains = bands.Select(band => band.Value).ToArray();
        return WorkAsync(T("Wysyłam pasma korektora.", "Sending equalizer bands."), async () =>
        {
            await Task.Run(() => CloudHeadset.ApplyEqualizerAsync(gains, closing.Token));
            ReportDeviceChanges([HardwareNotifications.Describe(HardwareSignal.HeadsetEqualizer, gains.All(gain => gain == 0) ? 0 : 1)]);
        });
    }

    private Task EditProfile(bool save) => WorkAsync("", () =>
    {
        using FileDialog dialog = save ? new SaveFileDialog() : new OpenFileDialog();
        dialog.Title = save ? T("Zapisz profil korektora", "Save equalizer profile") : T("Wczytaj profil korektora", "Open equalizer profile");
        dialog.Filter = T("Profil korektora hyperprosz (*.json)|*.json", "hyperprosz equalizer profile (*.json)|*.json");
        dialog.DefaultExt = "json";
        dialog.RestoreDirectory = true;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (save)
            {
                EqualizerProfile.Save(dialog.FileName, bands.Select(band => band.Value).ToArray());
                Report(T("Zapisano plik profilu korektora.", "Equalizer profile saved."));
            }
            else
            {
                LoadGains(EqualizerProfile.Read(dialog.FileName).Gains);
                tabs.SelectTab(1);
                bands[0].Focus();
            }
        }
        return Task.CompletedTask;
    });

    private void LoadGains(decimal[] gains)
    {
        fillingBands = true;
        try
        {
            for (int index = 0; index < bands.Length; index++)
                bands[index].Value = gains[index];
        }
        finally { fillingBands = false; }

        if (settings.ApplyDeviceChangesImmediately && cloud.Linked == true)
            QueueEqualizerChange();
        else
            Report(T("Profil wczytany do edytora. Wybierz Zastosuj, aby wysłać go do słuchawek.",
                "Profile loaded into the editor. Choose Apply to send it to the headset."));
    }

    internal void DisplayQuadCastMute(bool? state)
    {
        physicalMute.Text = state switch
        {
            true => T("QuadCast 2. Wyciszenie sprzętowe włączone.", "QuadCast 2. Microphone muted on the device."),
            false => T("QuadCast 2. Wyciszenie sprzętowe wyłączone.", "QuadCast 2. Microphone unmuted on the device."),
            null => T("Wyciszenie sprzętowe. Czekam na sygnał z mikrofonu.", "Hardware mute. Waiting for a signal from the microphone.")
        };
    }

    private async Task WorkAsync(string pending, Func<Task> action)
    {
        if (busy || monitoringDisposed)
            return;
        var cancellation = closing.Token;
        busy = true;
        if (pending.Length > 0)
            result.Text = pending;
        try { await action(); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (DeviceError(error) || error is JsonException or InvalidDataException or ArgumentException)
        {
            Report(error is JsonException ? T("Plik profilu zawiera nieprawidłowy JSON.", "The profile file contains invalid JSON.") : error.Message, error: true);
        }
        finally { busy = false; }
    }

    private static bool DeviceError(Exception error) =>
        error is IOException or Win32Exception or COMException or UnauthorizedAccessException;

    private void Report(string message, bool error = false)
    {
        result.Text = message;
        Announce(result, message, error);
    }

    private static void Announce(TextBox output, string text, bool error)
    {
        if (output.IsHandleCreated)
            output.AccessibilityObject.RaiseAutomationNotification(
                error ? AutomationNotificationKind.ActionAborted : AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.ImportantMostRecent, text);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F6)
        {
            result.Focus();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!handingOffUpdate && !exiting && tray?.IsRegistered == true && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        else if (!handingOffUpdate && busy && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Report(T("Poczekaj na zakończenie bieżącej operacji.", "Wait for the current operation to finish."));
        }
        base.OnFormClosing(e);
    }

    private static ToolStripMenuItem CreateMenuItem(string text, Keys keys, Func<Task> action)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeys = keys };
        item.Click += async (_, _) => await action();
        return item;
    }

    private static TableLayoutPanel Page(TabPage page)
    {
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabStop = false };
        var grid = Grid();
        grid.Padding = new Padding(10, 8, 10, 8);
        scroller.Controls.Add(grid);
        page.Controls.Add(scroller);
        return grid;
    }

    private static TableLayoutPanel Group(TableLayoutPanel parent, string name)
    {
        var box = new GroupBox
        {
            Text = name, AccessibleName = name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 6), TabStop = false
        };
        var grid = Grid();
        box.Controls.Add(grid);
        Add(parent, box);
        return grid;
    }

    private static TableLayoutPanel Grid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 0, TabStop = false
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return grid;
    }

    private static void Add(TableLayoutPanel grid, Control control)
    {
        int row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.TabIndex = row * 2;
        grid.Controls.Add(control, 0, row);
        grid.SetColumnSpan(control, grid.ColumnCount);
    }

    private static void AddField(TableLayoutPanel grid, string text, Control field, string? name = null)
    {
        int row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label
        {
            Text = text, AutoSize = true, Anchor = AnchorStyles.Left, TabIndex = row * 2
        }, 0, row);
        field.AccessibleName = name ?? Clean(text);
        field.TabIndex = row * 2 + 1;
        grid.Controls.Add(field, 1, row);
    }

    private static TextBox Readout(string name, int height) => new()
    {
        ReadOnly = true, Multiline = true, AccessibleName = name, Dock = DockStyle.Fill,
        Height = height, ScrollBars = ScrollBars.Vertical, TabStop = true
    };

    private static DeviceCheckBox Check(string text) => new(text);

    private static Button Push(string text) => new()
    {
        Text = text, AccessibleName = Clean(text), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(6, 3, 6, 3)
    };

    private static ComboBox Choices() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };

    private static DeviceNumber Number(decimal min, decimal max, int decimals = 0, decimal increment = 1m) =>
        new() { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = increment, Width = 106 };

    private sealed class DeviceNumber : NumericUpDown
    {
        public bool IsTyping => UserEdit;
    }

    private static string Clean(string text) => text.Replace("&", "", StringComparison.Ordinal);

    private sealed record TimerChoice(int Seconds, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class AudioControls
    {
        private readonly MainForm owner;
        private readonly TextBox status;
        private readonly Button apply;
        private readonly AudioFields? playback;
        private readonly AudioFields capture;

        public AudioControls(MainForm owner, TableLayoutPanel parent, string heading, string name, bool hasPlayback)
        {
            this.owner = owner;
            var grid = Group(parent, heading);
            status = Readout(T($"Stan audio w Windows, {name}", $"Windows audio status, {name}"), 40);
            Add(grid, status);
            if (hasPlayback)
            {
                playback = new AudioFields(grid, T("Głośność od&twarzania (%)", "Playbac&k volume (%)"),
                    T("Wyci&sz odtwarzanie w Windows", "Mute play&back in Windows"),
                    HardwareSignal.HeadsetVolume, HardwareSignal.HeadsetPlaybackMute, Queue);
            }

            capture = new AudioFields(grid, T("Po&ziom wejścia mikrofonu (%)", "Microphone leve&l (%)"),
                T("Wycisz mikrofon w W&indows", "Mute microphone in &Windows"),
                hasPlayback ? HardwareSignal.HeadsetInput : HardwareSignal.QuadCastInput,
                hasPlayback ? HardwareSignal.HeadsetInputMute : HardwareSignal.QuadCastInputMute, Queue);
            apply = Push(T("Zastosuj zmiany w Wi&ndows", "Apply Windows audio chang&es"));
            apply.AccessibleName = T($"Zastosuj zmiany w Windows, {name}", $"Apply Windows audio changes, {name}");
            apply.Click += async (_, _) => await ApplyAudioAsync();
            Add(grid, apply);
            Display(new AudioPair(null, null));
        }

        private void Queue(HardwareSignal signal) =>
            owner.QueueLiveChange(signal, () => ApplyAudioAsync(signal));

        public void Display(AudioPair state)
        {
            playback?.Display(state.Playback);
            capture.Display(state.Capture);
            UpdateAvailability();
        }

        public bool HasEndpoint => capture.State is not null || playback?.State is not null;

        public void UpdateLive(AudioFlow flow, EndpointState? state)
        {
            (flow == AudioFlow.Playback ? playback : capture)?.Display(state);
            UpdateAvailability();
        }

        private void UpdateAvailability()
        {
            apply.Enabled = playback?.State is not null || capture.State is not null;
            string captureText = capture.State is not null ? T("Wejście dostępne.", "Input available.") : T("Brak aktywnego wejścia.", "No active input.");
            status.Text = playback is null ? captureText
                : (playback.State is not null ? T("Odtwarzanie dostępne. ", "Playback available. ") + captureText
                                              : T("Brak aktywnego odtwarzania. ", "No active playback. ") + captureText);
        }

        private Task ApplyAudioAsync(HardwareSignal? only = null) => owner.WorkAsync("", async () =>
        {
            var changeOutput = playback?.BeginWrite(only);
            var changeMic = capture.BeginWrite(only);
            if (changeOutput is null && changeMic is null)
            {
                if (only is null)
                    owner.ReportDeviceChanges([]);
                return;
            }

            owner.result.Text = T("Zapisuję ustawienia dźwięku Windows.", "Saving Windows audio settings.");
            var results = new List<HardwareMessage>();
            var errors = new List<string>();
            await TryChange(playback, changeOutput);
            await TryChange(capture, changeMic);
            UpdateAvailability();
            owner.ReportDeviceChanges(results, errors);

            async Task TryChange(AudioFields? fields, AudioChange? edit)
            {
                if (fields is null || edit is null || fields.State is not { } before || edit.Id != before.Id)
                    return;

                try
                {
                    bool? mute = edit.Muted;
                    if (fields.MuteSignal == HardwareSignal.HeadsetInputMute && mute == false)
                    {
                        var headset = await Task.Run(() => CloudHeadset.ReadAsync(owner.closing.Token));
                        if (CloudHeadset.WindowsInputUnmuteProblem(headset) is { } reason)
                        {
                            errors.Add(reason);
                            mute = null;
                        }
                    }

                    var current = mute is null && edit.Percent is null ? before
                        : await Task.Run(() => WindowsAudio.Change(before,
                            edit.Percent is int percent ? percent / 100f : before.Scalar, mute ?? before.Muted));
                    if (fields.State?.Id != before.Id)
                        return;
                    fields.Display(current, completed: true);
                    if (edit.Percent is not null)
                    {
                        owner.Stage(new(fields.LevelSignal, current.Percent, false));
                        results.Add(HardwareNotifications.Describe(fields.LevelSignal, current.Percent));
                    }
                    if (mute is not null)
                    {
                        owner.Stage(new(fields.MuteSignal, Bit(current.Muted), false));
                        if (current.Muted == mute)
                            results.Add(HardwareNotifications.Describe(fields.MuteSignal, current.Muted ? 1 : 0));
                        else
                            errors.Add(T("Windows nie potwierdził zmiany wyciszenia.", "Windows did not confirm the mute change."));
                    }
                }
                catch (Exception error) when (DeviceError(error))
                {
                    fields.Display(fields.State, completed: true);
                    errors.Add(T($"{error.Message} Odśwież stan klawiszem F5.", $"{error.Message} Press F5 to refresh."));
                }
            }
        });
    }

    private sealed record AudioChange(string Id, int? Percent, bool? Muted);

    private sealed class AudioFields
    {
        private readonly DeviceEdit<int> level;
        private readonly DeviceCheckBox mute;

        public HardwareSignal LevelSignal { get; }
        public HardwareSignal MuteSignal { get; }
        public EndpointState? State { get; private set; }

        public AudioFields(TableLayoutPanel grid, string levelLabel, string muteText,
            HardwareSignal levelSignal, HardwareSignal muteSignal, Action<HardwareSignal> queue)
        {
            LevelSignal = levelSignal;
            MuteSignal = muteSignal;
            var number = Number(0, 100);
            level = new(value =>
            {
                number.Enabled = value is not null;
                if (!number.IsTyping || value is null)
                    number.Value = value ?? 0;
            });
            number.ValueChanged += (_, _) =>
            {
                if (number.Enabled && level.Edit((int)number.Value))
                    queue(LevelSignal);
            };
            mute = Check(muteText);
            mute.Edited += () => queue(MuteSignal);
            AddField(grid, levelLabel, number);
            Add(grid, mute);
        }

        public void Display(EndpointState? endpoint, bool completed = false)
        {
            bool changedEndpoint = State?.Id != endpoint?.Id;
            State = endpoint;
            level.Display(endpoint?.Percent, completed, reset: changedEndpoint);
            mute.Display(endpoint?.Muted, completed, reset: changedEndpoint);
        }

        public AudioChange? BeginWrite(HardwareSignal? only)
        {
            if (State is not { } state)
                return null;

            int? percent = only is null || only == LevelSignal ? level.BeginWrite() : null;
            bool? muted = only is null || only == MuteSignal ? mute.BeginWrite() : null;
            return percent is null && muted is null ? null : new(state.Id, percent, muted);
        }
    }
}
