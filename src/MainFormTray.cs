namespace HyperProsz;

internal sealed partial class MainForm
{
    private static readonly HardwareSignal[] TrayHeadsetSignals =
    [
        HardwareSignal.HeadsetMicrophone, HardwareSignal.HeadsetSidetone,
        HardwareSignal.HeadsetVolume, HardwareSignal.HeadsetPlaybackMute,
        HardwareSignal.HeadsetInput, HardwareSignal.HeadsetInputMute,
        HardwareSignal.HeadsetVoicePrompts, HardwareSignal.HeadsetAutoOff
    ];

    private static readonly HardwareSignal[] TrayQuadCastSignals =
    [
        HardwareSignal.QuadCastPattern, HardwareSignal.QuadCastTouchMute,
        HardwareSignal.QuadCastInput, HardwareSignal.QuadCastInputMute
    ];

    private ContextMenuStrip? trayMenu;
    private TrayIcon? tray;
    private bool exiting;

    private void CreateTray()
    {
        trayMenu = new ContextMenuStrip { AccessibleName = T("Menu hyperprosz w zasobniku", "hyperprosz tray menu") };
        trayMenu.Items.Add(CreateMenuItem(T("&Otwórz hyperprosz", "&Open hyperprosz"), Keys.None, () =>
        {
            RevealWindow();
            return Task.CompletedTask;
        }));
        trayMenu.Items.Add(CreateMenuItem(T("Odczy&taj stan sprzętu i NVDA", "&Read device and NVDA status"), Keys.None,
            () => ReadTrayStatusAsync(hover: false)));
        trayMenu.Items.Add(CreateMenuItem(T("&Ustawienia…", "&Settings…"), Keys.None, () =>
        {
            RevealWindow();
            return ShowSettingsAsync();
        }));
        var check = CreateMenuItem(T("Sprawdź &aktualizacje…", "Check for &updates…"),
            Keys.None, CheckFromMenuAsync);
        check.Enabled = updates is not null;
        trayMenu.Items.Add(check);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(CreateMenuItem(T("&Zakończ hyperprosz", "E&xit hyperprosz"), Keys.None, () =>
        {
            ExitApplication();
            return Task.CompletedTask;
        }));

        // Opening the form and opening its menu are also available through Windows keyboard shortcuts.
        tray = new TrayIcon(Icon ?? SystemIcons.Application, trayMenu, TrayTooltip());
        tray.Activated += RevealWindow;
        tray.Hover += async () => await ReadTrayStatusAsync(hover: true);
    }

    internal void StartInTray()
    {
        _ = Handle;
        BeginInvoke(async () => await StartSessionAsync());
    }

    private void RevealWindow()
    {
        if (!Visible)
            Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        tabs.Focus();
    }

    private void ExitApplication()
    {
        if (busy)
        {
            Report(T("Poczekaj na zakończenie bieżącej operacji.", "Wait for the current operation to finish."));
            return;
        }
        exiting = true;
        Close();
    }

    private string NvdaState => announcementPreferences.Enabled
        ? T("Komunikaty NVDA włączone.", "NVDA announcements on.")
        : T("Komunikaty NVDA wyłączone.", "NVDA announcements off.");

    internal string TrayTooltip()
    {
        string nvda = announcementPreferences.Enabled ? T("NVDA wł.", "NVDA on") : T("NVDA wył.", "NVDA off");
        string headset = ObservedLink == true
            ? cloud.Battery is int percent ? $"Cloud III S {percent}%" : T("Cloud III S połączone", "Cloud III S connected")
            : T("Cloud III S rozłączone", "Cloud III S disconnected");
        string microphone = quad.Pattern is { } pattern ? $"QuadCast 2 {QuadCastController.Label(pattern)}" : "QuadCast 2";
        return $"{ProductInfo.Caption} | {nvda} | {headset} | {microphone}";
    }

    private bool? ObservedLink => hardwareNotifications.Observed(HardwareSignal.HeadsetLink) switch
    {
        1 => true,
        0 => false,
        _ => null
    };

    private void UpdateTrayTooltip()
    {
        if (tray is not null)
            tray.Tooltip = TrayTooltip();
    }

    internal string TrayStatus(bool hover)
    {
        var lines = new List<string> { $"{ProductInfo.Caption}.", NvdaState };
        if (!hover || TrayHeadsetSignals.Any(IncludesHoverSignal) ||
            announcementPreferences.Includes(HardwareSignal.HeadsetLink) || announcementPreferences.Includes(HardwareSignal.HeadsetCharging))
        {
            lines.Add(T("Słuchawki.", "Headset."));
            if (ObservedLink != true)
                lines.Add(T("Rozłączone.", "Disconnected."));
            else
                lines.Add(cloud.Battery is int battery
                    ? T($"Bateria {battery} procent.", $"Battery {battery} percent.")
                    : T("Połączone.", "Connected."));
            AddSignals(TrayHeadsetSignals);
        }

        lines.Add("QuadCast 2.");
        if (quad.Pattern is null && quad.Muted is null &&
            hardwareNotifications.Observed(HardwareSignal.QuadCastInput) is null)
            lines.Add(T("Brak odczytu.", "Status unavailable."));
        AddSignals(TrayQuadCastSignals);
        return string.Join(" ", lines);

        void AddSignals(HardwareSignal[] signals)
        {
            foreach (var signal in signals)
            {
                if (hover && !IncludesHoverSignal(signal))
                    continue;
                if (hardwareNotifications.Observed(signal) is int value)
                    lines.Add(HardwareNotifications.Describe(signal, value).Text);
            }
        }
    }

    private bool IncludesHoverSignal(HardwareSignal signal) => announcementPreferences.Includes(signal) &&
        signal is not (HardwareSignal.HeadsetPlaybackMute or HardwareSignal.HeadsetInputMute or HardwareSignal.QuadCastInputMute
            or HardwareSignal.HeadsetVoicePrompts or HardwareSignal.HeadsetAutoOff);

    private async Task ReadTrayStatusAsync(bool hover)
    {
        bool CanSpeakOnHover() => settings.SpeakTrayStatus && tray is { IsHovered: true } && trayMenu?.Visible != true && !busy;
        if (hover && !CanSpeakOnHover())
            return;

        string message = TrayStatus(hover);
        var cancellation = closing.Token;
        int? status = await SendToNvdaAsync(() => !hover || CanSpeakOnHover() ? message : "", cancellation);
        if (!hover && !cancellation.IsCancellationRequested)
        {
            result.Text = message;
            if (status != 0)
            {
                RevealWindow();
                result.Focus();
            }
        }
    }
}
