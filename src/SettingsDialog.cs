namespace HyperProsz;

internal sealed class SettingsDialog : Form
{
    private readonly AppSettings initial;
    private readonly Dictionary<HardwareSignal, CheckBox> boxes = [];
    private readonly ComboBox language;
    private readonly ComboBox theme;
    private readonly CheckBox startup;
    private readonly CheckBox windowShortcut;
    private readonly CheckBox microphoneShortcut;
    private readonly CheckBox automatic;
    private readonly CheckBox automaticUpdates;
    private readonly ComboBox updateInterval;
    private readonly int[] updateIntervals;

    internal ReleaseUpdate? AcceptedUpdate { get; private set; }

    public SettingsDialog(AppSettings settings, bool notifications = false,
        Func<SettingsDialog, Task<ReleaseUpdate?>>? checkUpdate = null, string? windowShortcutProblem = null,
        string? microphoneShortcutProblem = null, bool headsetAvailable = true, bool microphoneAvailable = true)
    {
        initial = settings;
        Text = T("Ustawienia hyperprosz", "hyperprosz settings");
        AccessibleName = Text;
        Font = SystemFonts.MessageBoxFont;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(510, 350);
        ClientSize = new Size(570, 425);
        ShowInTaskbar = false;

        var tabs = new NativeTabs { Dock = DockStyle.Fill, TabIndex = 0 };
        var general = new TabPage(T("Ogólne", "General"));
        var fields = Fields(general);
        language = Choice(fields, T("Język &interfejsu", "&Interface language"), (int)settings.Language,
            ["Polski", "English", T("Język Windows", "Windows language")]);
        theme = Choice(fields, T("&Motyw interfejsu", "Interface the&me"), (int)settings.Theme,
            [T("Ciemny", "Dark"), T("Jasny", "Light"), T("Systemowy", "System")]);
        startup = AddCheck(fields, T("Uruchamiaj z &Windows", "Start with &Windows"), settings.StartWithWindows);
        startup.AccessibleDescription = T("Uruchamia aplikację w zasobniku przy logowaniu do Windows.",
            "Starts the app in the notification area when you sign in to Windows.");
        windowShortcut = AddCheck(fields, T("Ctrl+Shift+F11 pokazuje i chowa &okno", "Ctrl+Shift+F11 shows and &hides the window"),
            settings.ToggleWindowShortcut);
        string shortcutDescription = T("Skrót działa w całym Windows. JAWS używa tej samej kombinacji.",
            "This shortcut works across Windows. JAWS uses the same keys.");
        windowShortcut.AccessibleDescription = windowShortcutProblem is null
            ? shortcutDescription : $"{shortcutDescription} {windowShortcutProblem}";
        if (windowShortcutProblem is not null)
        {
            fields.Controls.Add(new Label { Text = windowShortcutProblem, AutoSize = true, MaximumSize = new Size(420, 0) });
        }
        microphoneShortcut = AddCheck(fields, T("Ctrl+Shift+F10 przełącza wyciszenie &QuadCast 2",
            "Ctrl+Shift+F10 toggles QuadCast 2 mu&te"), settings.ToggleMicrophoneShortcut);
        microphoneShortcut.AccessibleDescription = T(
            "Skrót działa w tle i przełącza sprzętowe wyciszenie mikrofonu QuadCast 2.",
            "Works in the background and toggles hardware mute on the QuadCast 2 microphone.");
        if (microphoneShortcutProblem is not null)
        {
            microphoneShortcut.AccessibleDescription += " " + microphoneShortcutProblem;
            fields.Controls.Add(new Label { Text = microphoneShortcutProblem, AutoSize = true, MaximumSize = new Size(420, 0) });
        }
        automatic = AddCheck(fields, T("Czytaj zmiany &sprzętu przez NVDA", "Read &device changes through NVDA"), settings.Announcements.Enabled);
        var updateFields = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, TabStop = false
        };
        string updatesTitle = T("Aktualizacje", "Updates");
        var updateGroup = new GroupBox
        {
            Text = updatesTitle, AccessibleName = updatesTitle, TabStop = false, TabIndex = fields.Controls.Count,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(7)
        };
        automaticUpdates = AddCheck(updateFields, T("Sprawdzaj aktualizacje a&utomatycznie",
            "Check for updates a&utomatically"), settings.AutomaticUpdates);
        int[] intervals = [5, 15, 30, 60, 120, 360, 1440, 10080, 43200];
        updateIntervals = intervals.Append(settings.UpdateIntervalMinutes).Distinct().Order().ToArray();
        updateInterval = Choice(updateFields, T("&Częstotliwość sprawdzania w tle", "Background check &interval"),
            Array.IndexOf(updateIntervals, settings.UpdateIntervalMinutes),
            updateIntervals.Select(minutes => $"{minutes} min").ToArray());
        updateInterval.Enabled = automaticUpdates.Checked;
        automaticUpdates.CheckedChanged += (_, _) => updateInterval.Enabled = automaticUpdates.Checked;
        var check = new Button
        {
            Text = T("Sprawdź aktualizacje &teraz", "Check for updates &now"),
            AccessibleName = T("Sprawdź aktualizacje teraz", "Check for updates now"),
            TabIndex = updateFields.Controls.Count, AutoSize = true, Enabled = checkUpdate is not null
        };
        if (checkUpdate is not null)
        {
            check.Click += async (_, _) =>
            {
                check.Enabled = false;
                try
                {
                    var update = await checkUpdate(this);
                    if (update is not null && !IsDisposed && Visible)
                    {
                        AcceptedUpdate = update;
                        DialogResult = DialogResult.OK;
                    }
                }
                finally
                {
                    if (!check.IsDisposed)
                    {
                        check.Enabled = true;
                        if (DialogResult == DialogResult.None)
                            check.Select();
                    }
                }
            };
        }
        updateFields.Controls.Add(check);
        updateGroup.Controls.Add(updateFields);
        fields.Controls.Add(updateGroup);
        tabs.TabPages.Add(general);
        if (headsetAvailable)
            tabs.TabPages.Add(Page(T("Słuchawki Cloud III S", "Cloud III S headset"), settings.Announcements, [
            (HardwareSignal.HeadsetVolume, T("Głośność słuchawek", "Headset playback volume")),
            (HardwareSignal.HeadsetPlaybackMute, T("Wyciszenie odtwarzania w Windows", "Playback mute in Windows")),
            (HardwareSignal.HeadsetInput, T("Poziom mikrofonu słuchawek", "Headset microphone level")),
            (HardwareSignal.HeadsetMicrophone, T("Sprzętowe wyciszenie mikrofonu", "Hardware microphone mute")),
            (HardwareSignal.HeadsetInputMute, T("Wyciszenie mikrofonu w Windows", "Microphone mute in Windows")),
            (HardwareSignal.HeadsetSidetone, T("Podsłuch mikrofonu", "Microphone sidetone")),
            (HardwareSignal.HeadsetLink, T("Połączenie z odbiornikiem", "USB receiver connection")),
            (HardwareSignal.HeadsetCharging, T("Ładowanie słuchawek", "Headset charging")),
            (HardwareSignal.HeadsetVoicePrompts, T("Zmiana komunikatów głosowych i tonów", "Voice prompts and tones")),
            (HardwareSignal.HeadsetAutoOff, T("Zmiana czasu automatycznego wyłączenia", "Automatic power-off time")),
            (HardwareSignal.HeadsetEqualizer, T("Zastosowanie korektora", "Equalizer applied"))
        ]));
        if (microphoneAvailable)
            tabs.TabPages.Add(Page(T("Mikrofon QuadCast 2", "QuadCast 2 microphone"), settings.Announcements, [
            (HardwareSignal.QuadCastPattern, T("Charakterystyka kierunkowa", "Polar pattern")),
            (HardwareSignal.QuadCastInput, T("Poziom mikrofonu QuadCast 2", "QuadCast 2 microphone level")),
            (HardwareSignal.QuadCastTouchMute, T("Sprzętowe wyciszenie QuadCast 2", "QuadCast 2 hardware mute")),
            (HardwareSignal.QuadCastInputMute, T("Wyciszenie QuadCast 2 w Windows", "QuadCast 2 mute in Windows")),
            (HardwareSignal.QuadCastHighPass, T("Filtr górnoprzepustowy", "High-pass filter"))
        ]));

        var save = new Button { Text = T("&Zapisz", "&Save"), AccessibleName = T("Zapisz ustawienia", "Save settings"),
            AutoSize = true, DialogResult = DialogResult.OK, TabIndex = 0 };
        var cancel = new Button { Text = T("&Anuluj", "&Cancel"), AccessibleName = T("Anuluj zmiany", "Cancel changes"),
            AutoSize = true, DialogResult = DialogResult.Cancel, TabIndex = 1 };
        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, Anchor = AnchorStyles.Right, AutoSize = true, WrapContents = false,
            TabIndex = 1, TabStop = false
        };
        buttons.Controls.AddRange([save, cancel]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(7) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(tabs, 0, 0);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
        tabs.SelectedIndex = notifications && tabs.TabPages.Count > 1 ? 1 : 0;
        AcceptButton = save;
        CancelButton = cancel;
        Shown += (_, _) =>
        {
            if (tabs.SelectedIndex > 0)
                tabs.Focus();
            else
                language.Focus();
        };
        AppAppearance.Apply(this, settings.Theme);
    }

    public AppSettings Selection => initial with
    {
        Language = (UiLanguage)language.SelectedIndex,
        Theme = (AppTheme)theme.SelectedIndex,
        StartWithWindows = startup.Checked,
        ToggleWindowShortcut = windowShortcut.Checked,
        ToggleMicrophoneShortcut = microphoneShortcut.Checked,
        AutomaticUpdates = automaticUpdates.Checked,
        UpdateIntervalMinutes = updateIntervals[updateInterval.SelectedIndex],
        Announcements = new(automatic.Checked, Enum.GetValues<HardwareSignal>().Where(signal =>
            boxes.TryGetValue(signal, out var box) ? !box.Checked : !initial.Announcements.Includes(signal)))
    };

    private static FlowLayoutPanel Fields(TabPage page)
    {
        var fields = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(8), TabStop = false
        };
        page.Controls.Add(fields);
        return fields;
    }

    private static ComboBox Choice(FlowLayoutPanel fields, string caption, int selected, string[] values)
    {
        var label = new Label { Text = caption, AutoSize = true, TabIndex = fields.Controls.Count };
        fields.Controls.Add(label);
        var choice = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, TabIndex = fields.Controls.Count,
            AccessibleName = caption.Replace("&", "", StringComparison.Ordinal)
        };
        choice.Items.AddRange(values);
        choice.SelectedIndex = selected;
        fields.Controls.Add(choice);
        return choice;
    }

    private static CheckBox AddCheck(FlowLayoutPanel fields, string label, bool value)
    {
        var check = new CheckBox
        {
            Text = label, AccessibleName = label.Replace("&", "", StringComparison.Ordinal), AutoSize = true,
            Checked = value, TabIndex = fields.Controls.Count
        };
        fields.Controls.Add(check);
        return check;
    }

    private TabPage Page(string name, AnnouncementPreferences settings, (HardwareSignal Signal, string Label)[] options)
    {
        var page = new TabPage(name);
        var fields = Fields(page);
        foreach (var (signal, label) in options)
            boxes.Add(signal, AddCheck(fields, label, settings.Includes(signal)));
        return page;
    }
}
