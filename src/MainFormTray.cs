using System.Runtime.InteropServices;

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
        HardwareSignal.QuadCastInput, HardwareSignal.QuadCastInputMute, HardwareSignal.QuadCastHighPass
    ];

    private ContextMenuStrip? trayMenu;
    private TrayIcon? tray;
    private TrayFocusObserver? trayFocus;
    private readonly System.Windows.Forms.Timer trayFocusDelay = new() { Interval = 220 };
    private bool trayFocused;
    private int trayFocusRevision;
    private bool exiting;
    private Dictionary<ShortcutAction, int> shortcutErrors = [];
    private bool changingMicrophoneShortcut;

    private void CreateTray()
    {
        trayMenu = new ContextMenuStrip { AccessibleName = T("Menu hyperprosz w zasobniku", "hyperprosz tray menu") };
        trayMenu.Items.Add(CreateMenuItem(T("&Otwórz hyperprosz", "&Open hyperprosz"), Keys.None, () =>
        {
            RevealWindow();
            return Task.CompletedTask;
        }));
        trayMenu.Items.Add(CreateMenuItem(T("Odczy&taj stan sprzętu i NVDA", "&Read device and NVDA status"), Keys.None,
            ReadTrayStatusAsync));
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
        tray = new TrayIcon(Icon ?? SystemIcons.Application, trayMenu);
        tray.Activated += RevealWindow;
        tray.WindowShortcutPressed += ToggleWindowFromShortcut;
        tray.MicrophoneShortcutPressed += async () => await ChangeMicrophoneFromShortcutAsync(cyclePattern: false);
        tray.MicrophonePatternShortcutPressed += async () => await ChangeMicrophoneFromShortcutAsync(cyclePattern: true);
        UpdateShortcuts();
        var cancellation = closing.Token;
        trayFocusDelay.Tick += async (_, _) => await ReadTrayFocusAsync();
        trayFocus = new(focused => Post(() => SetTrayFocus(focused), cancellation));
    }

    private void UpdateShortcuts() => shortcutErrors = tray?.SetShortcuts(settings.EnabledShortcuts()) ?? [];

    private string? WindowShortcutProblem => ShortcutProblem(settings.WindowShortcutKeys, ShortcutAction.Window);
    private string? MicrophoneShortcutProblem => ShortcutProblem(settings.MicrophoneMuteShortcutKeys, ShortcutAction.MicrophoneMute);
    private string? PatternShortcutProblem => ShortcutProblem(settings.MicrophonePatternShortcutKeys, ShortcutAction.MicrophonePattern);

    private string? ShortcutProblem(KeyboardShortcut keys, ShortcutAction action) =>
        shortcutErrors.TryGetValue(action, out int error) ? DescribeShortcutProblem(keys, error) : null;

    private static string DescribeShortcutProblem(KeyboardShortcut keys, int error) => error switch
    {
        TrayIcon.HotkeyAlreadyRegistered => T(
            $"{keys} jest już zarejestrowany w Windows. Skrót hyperprosz jest nieaktywny.",
            $"{keys} is already registered in Windows. The hyperprosz shortcut is inactive."),
        _ => T($"Nie udało się zmienić rejestracji {keys}. Kod Windows: {error}.",
            $"Could not change the registration of {keys}. Windows error: {error}.")
    };

    private async Task ChangeMicrophoneFromShortcutAsync(bool cyclePattern)
    {
        if (!(cyclePattern ? settings.CycleMicrophonePatternShortcut : settings.ToggleMicrophoneShortcut) ||
            !startHardware || changingMicrophoneShortcut || monitoringDisposed || handingOffUpdate)
            return;

        changingMicrophoneShortcut = true;
        quadWrites++;
        var cancellation = closing.Token;
        try
        {
            string message;
            bool failed = false;
            try
            {
                var state = await Task.Run(() => cyclePattern
                    ? QuadCastController.CyclePatternAsync(cancellation) : QuadCastController.ToggleMuteAsync(cancellation), cancellation);
                if (cancellation.IsCancellationRequested)
                    return;
                DisplayQuadSettings(state);
                UpdateQuadAnnouncements(state, announce: false);
                message = cyclePattern
                    ? HardwareNotifications.Describe(HardwareSignal.QuadCastPattern, (int)state.Pattern!.Value).Text
                    : HardwareNotifications.Describe(HardwareSignal.QuadCastTouchMute, state.Muted == true ? 1 : 0).Text;
            }
            catch (Exception error) when (DeviceError(error))
            {
                failed = true;
                message = (cyclePattern
                    ? T("Nie udało się zmienić charakterystyki QuadCast 2.", "Could not change the QuadCast 2 polar pattern.")
                    : T("Nie udało się przełączyć wyciszenia QuadCast 2.", "Could not toggle QuadCast 2 mute.")) + $" {error.Message}";
            }
            if (cancellation.IsCancellationRequested)
                return;
            result.Text = message;
            if (!failed)
            {
                LastHardwareMessage = message;
                LastHardwareSpeechStatus = null;
            }

            int? status = await SendToNvdaAsync(() => message, cancellation);
            if (!failed && LastHardwareMessage == message)
                LastHardwareSpeechStatus = status;
            if (status != 0 && !cancellation.IsCancellationRequested)
                Announce(result, message, failed);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            quadWrites--;
            changingMicrophoneShortcut = false;
        }
    }

    private void ToggleWindowFromShortcut()
    {
        if (!settings.ToggleWindowShortcut || !IsHandleCreated || !IsWindowEnabled(Handle) ||
            handingOffUpdate || trayMenu?.Visible == true || Application.OpenForms.OfType<Form>().Any(form => form.Modal))
            return;

        if (Visible && WindowState != FormWindowState.Minimized)
            Hide();
        else
            RevealWindow();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(nint window);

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
        FocusDevicePage();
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

    internal string TrayFocusStatus()
    {
        string headset = cloud.Linked switch
        {
            true => T("Słuchawki połączone.", "Headset connected."),
            false => T("Słuchawki rozłączone.", "Headset disconnected."),
            null => T("Stan połączenia słuchawek niedostępny.", "Headset connection status unavailable.")
        };
        if (cloud.Linked == true && cloud.Battery is int battery)
            headset += " " + T($"Bateria {battery} procent.", $"Battery {battery} percent.");

        string microphone = quad.Pattern is { } pattern
            ? $"QuadCast 2. {QuadCastController.Label(pattern)}."
            : T("QuadCast 2. Brak odczytu charakterystyki.", "QuadCast 2. Polar pattern unavailable.");
        return $"{headset} {microphone}";
    }

    private void SetTrayFocus(bool focused)
    {
        if (focused == trayFocused)
            return;
        trayFocused = focused;
        trayFocusRevision++;
        if (focused)
            trayFocusDelay.Start();
        else
            trayFocusDelay.Stop();
    }

    private async Task ReadTrayFocusAsync()
    {
        trayFocusDelay.Stop();
        if (!trayFocused || tray?.IsRegistered != true || trayMenu?.Visible == true)
            return;

        int revision = trayFocusRevision;
        var cancellation = closing.Token;
        if (startHardware)
            await RefreshHeadsetStateAsync(announceLink: false);
        if (!cancellation.IsCancellationRequested)
            await SendToNvdaAsync(() => trayFocused && revision == trayFocusRevision && trayMenu?.Visible != true
                ? TrayFocusStatus() : "", cancellation);
    }

    internal string TrayStatus()
    {
        var lines = new List<string> { $"{ProductInfo.Caption}.", NvdaState, T("Słuchawki.", "Headset.") };
        lines.Add(cloud.Linked switch
        {
            true => T("Połączone.", "Connected."),
            false => T("Rozłączone.", "Disconnected."),
            null => T("Brak bieżącego odczytu połączenia.", "Connection status unavailable.")
        });
        if (cloud.Linked == true)
        {
            if (cloud.Battery is int battery)
                lines.Add(T($"Bateria {battery} procent.", $"Battery {battery} percent."));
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
                if (hardwareNotifications.Observed(signal) is int value)
                    lines.Add(HardwareNotifications.Describe(signal, value).Text);
            }
        }
    }

    private async Task ReadTrayStatusAsync()
    {
        var cancellation = closing.Token;
        if (startHardware)
            await RefreshHeadsetStateAsync(announceLink: false);
        if (cancellation.IsCancellationRequested)
            return;

        string message = TrayStatus();
        int? status = await SendToNvdaAsync(() => message, cancellation);
        if (!cancellation.IsCancellationRequested)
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
