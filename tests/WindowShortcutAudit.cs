using System.Reflection;
using System.Runtime.InteropServices;
using HyperProsz;

internal static class WindowShortcutAudit
{
    private const int CompetitorId = 3813;
    private const int HotkeyMessage = 0x0312;
    private const uint ShiftControl = 0x0004 | 0x0002;
    private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(string config)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UiText.SetLanguage(UiLanguage.English);
        var preferences = new AppSettings { AutomaticUpdates = false };
        preferences.Save(config);
        using (var form = new MainForm(startHardware: false, settings: preferences, settingsPath: config))
        {
            form.StartInTray();
            Application.DoEvents();
            var tray = (TrayIcon)typeof(MainForm).GetField("tray", InstancePrivate)!.GetValue(form)!;
            var save = typeof(MainForm).GetMethod("SaveSettings", InstancePrivate)!;
            int micActivations = 0;
            tray.MicrophoneShortcutPressed += () => micActivations++;
            _ = SendMessage(tray.Handle, HotkeyMessage, 2, (nint)(((uint)Keys.F10 << 16) | ShiftControl));
            Require(micActivations == 0, "The microphone shortcut must be off by default.");
            save.Invoke(form, [form.Settings with { ToggleMicrophoneShortcut = true }, null, false]);
            Require(AppSettings.Read(config).ToggleMicrophoneShortcut && !AppSettings.Read(config).ToggleWindowShortcut,
                "Enabling the mic shortcut must leave the window shortcut off.");
            var micProblem = (string?)typeof(MainForm).GetProperty("MicrophoneShortcutProblem", InstancePrivate)!.GetValue(form);
            if (micProblem is null)
            {
                _ = SendMessage(tray.Handle, HotkeyMessage, 2, (nint)(((uint)Keys.F10 << 16) | ShiftControl));
                Require(micActivations == 1 && !form.Visible, "The new chord must dispatch only the microphone action.");
            }
            else
            {
                Require(micProblem.Contains("already registered", StringComparison.Ordinal), "Unexpected microphone registration failure.");
                Console.WriteLine("OK  Zajęte Ctrl+Shift+F10 zgłasza kolizję.");
            }
            save.Invoke(form, [form.Settings with { ToggleMicrophoneShortcut = false }, null, false]);
            _ = SendMessage(tray.Handle, HotkeyMessage, 2, (nint)(((uint)Keys.F10 << 16) | ShiftControl));
            Require(micActivations == (micProblem is null ? 1 : 0) && !AppSettings.Read(config).ToggleMicrophoneShortcut,
                "Disabling Ctrl+Shift+F10 must stop dispatch and save the setting.");
            Console.WriteLine("OK  Skrót QuadCast 2 ma osobną rejestrację, akcję i preferencję.");

            int patternActivations = 0;
            tray.MicrophonePatternShortcutPressed += () => patternActivations++;
            var defaultPattern = KeyboardShortcut.Default(ShortcutAction.MicrophonePattern);
            PressPattern(defaultPattern);
            Require(patternActivations == 0, "The pattern shortcut must be off by default.");
            var patternSettings = form.Settings with { CycleMicrophonePatternShortcut = true };
            save.Invoke(form, [patternSettings, null, false]);
            PressPattern(defaultPattern);
            Require(patternActivations == 1 && !form.Visible, "Ctrl+Shift+F8 must dispatch only the pattern action.");
            const ShortcutModifiers customModifiers = ShortcutModifiers.Ctrl | ShortcutModifiers.Shift | ShortcutModifiers.Alt;
            var customKey = KeyboardShortcut.KeyChoices.FirstOrDefault(key =>
                key is >= Keys.F13 and <= Keys.F24 && RegisterHotKey(0, CompetitorId, (uint)customModifiers, (uint)key));
            Require(customKey != Keys.None && UnregisterHotKey(0, CompetitorId), "Could not reserve and release an alternative shortcut.");
            var alternative = new KeyboardShortcut(customModifiers, customKey);
            var custom = patternSettings with { MicrophonePatternShortcutKeys = alternative };
            save.Invoke(form, [custom, null, false]);
            PressPattern(defaultPattern);
            PressPattern(alternative);
            Require(patternActivations == 2 && AppSettings.Read(config).MicrophonePatternShortcutKeys == alternative,
                "Only the new combination must dispatch after saving.");
            Require(RegisterHotKey(0, CompetitorId, ShiftControl, (uint)Keys.F8), "The old Ctrl+Shift+F8 registration was not released.");
            try
            {
                save.Invoke(form, [patternSettings, null, false]);
                var problem = (string?)typeof(MainForm).GetProperty("PatternShortcutProblem", InstancePrivate)!.GetValue(form);
                PressPattern(defaultPattern);
                PressPattern(alternative);
                Require(problem?.Contains("Ctrl+Shift+F8 is already registered", StringComparison.Ordinal) == true &&
                    patternActivations == 2, "A reserved combination must report the affected shortcut and stay inactive.");
            }
            finally { Require(UnregisterHotKey(0, CompetitorId), "Could not release the reserved F8."); }
            save.Invoke(form, [form.Settings with { CycleMicrophonePatternShortcut = false }, null, false]);
            Console.WriteLine($"OK  F8 zarejestrowano. Zmiana na {alternative} zwolniła F8, a zajęte F8 zostało zgłoszone.");

            void PressPattern(KeyboardShortcut keys) =>
                _ = SendMessage(tray.Handle, HotkeyMessage, (nint)ShortcutAction.MicrophonePattern,
                    (nint)(((uint)keys.Key << 16) | (uint)keys.Modifiers));

            bool reserved = RegisterHotKey(0, CompetitorId, ShiftControl, (uint)Keys.F11);
            int reservationError = Marshal.GetLastPInvokeError();
            Require(reserved || reservationError == TrayIcon.HotkeyAlreadyRegistered,
                $"Could not probe Ctrl+Shift+F11, Win32 {reservationError}.");
            try
            {
                Press(tray);
                Require(!form.Visible, "The default setting must keep the window hidden.");
                SetShortcut(true);
                var problem = (string?)typeof(MainForm).GetProperty("WindowShortcutProblem", InstancePrivate)!.GetValue(form);
                Require(AppSettings.Read(config).ToggleWindowShortcut &&
                    problem?.Contains("already registered", StringComparison.Ordinal) == true,
                    "The app should report the real Windows registration conflict.");
                Press(tray);
                Require(!form.Visible, "A conflicting shortcut must not toggle the window.");
                Console.WriteLine("OK  Domyślny autostart bez skrótu i wykrycie zajętego Ctrl+Shift+F11.");
            }
            finally
            {
                if (reserved)
                    Require(UnregisterHotKey(0, CompetitorId), "Could not release the competing shortcut.");
            }

            if (!reserved)
            {
                SetShortcut(false);
                Require(!form.Visible && !AppSettings.Read(config).ToggleWindowShortcut,
                    "An existing registration must leave the shortcut opt-in and allow it to be disabled.");
                Console.WriteLine("OK  Inna aplikacja trzyma skrót w tej sesji. Sprawdzono informację o kolizji i wyłączenie opcji.");
                return;
            }

            SetShortcut(true);
            Require(!RegisterHotKey(0, CompetitorId, ShiftControl, (uint)Keys.F11) &&
                Marshal.GetLastPInvokeError() == TrayIcon.HotkeyAlreadyRegistered,
                "The saved shortcut must hold the real Windows hotkey.");
            Press(tray);
            Require(form.Visible, "The hotkey must open the hidden window.");
            using (var dialog = new SettingsDialog(form.Settings))
            {
                bool remainedVisible = false;
                dialog.Shown += (_, _) =>
                {
                    Press(tray);
                    remainedVisible = form.Visible && dialog.Visible;
                    dialog.Close();
                };
                dialog.ShowDialog(form);
                Require(remainedVisible, "The hotkey must leave the modal dialog and owner intact.");
            }
            Press(tray);
            Require(!form.Visible && !form.IsDisposed, "The hotkey must hide the window and keep the program running.");
            Press(tray);
            form.WindowState = FormWindowState.Minimized;
            Press(tray);
            Require(form.Visible && form.WindowState == FormWindowState.Normal, "The hotkey must restore the minimized window.");
            Console.WriteLine("OK  Skrót otwiera okno z tła, chowa je, przywraca po minimalizacji i pozostawia otwarty dialog.");

            SetShortcut(false);
            Press(tray);
            Require(form.Visible && !AppSettings.Read(config).ToggleWindowShortcut,
                "Disabling must persist the change and ignore a hotkey message.");
            CheckAvailable();
            Console.WriteLine("OK  Odznaczenie zapisuje ustawienie i natychmiast zwalnia skrót w Windows.");

            SetShortcut(true);
            void SetShortcut(bool enabled) =>
                save.Invoke(form, [form.Settings with { ToggleWindowShortcut = enabled }, null, false]);
        }
        CheckAvailable();
        using (var restarted = new MainForm(startHardware: false, settings: AppSettings.Read(config), settingsPath: config))
        {
            restarted.StartInTray();
            Application.DoEvents();
            var tray = (TrayIcon)typeof(MainForm).GetField("tray", InstancePrivate)!.GetValue(restarted)!;
            Require(!restarted.Visible, "The configured startup must start hidden.");
            Press(tray);
            Require(restarted.Visible, "Startup must register the saved shortcut.");
        }
        CheckAvailable();
        Console.WriteLine("OK  Ukryty start odczytuje zapisany skrót, a zakończenie zwalnia rejestrację.");
    }

    internal static void RunMicrophoneHardware(string config, bool cyclePattern = false)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UiText.SetLanguage(UiLanguage.Polish);
        var preferences = new AppSettings
        {
            AutomaticUpdates = false, ToggleMicrophoneShortcut = !cyclePattern, CycleMicrophonePatternShortcut = cyclePattern,
            ApplyDeviceChangesImmediately = false
        };
        preferences.Save(config);
        using var form = new MainForm(settings: preferences, settingsPath: config);
        using var context = new ApplicationContext();
        form.StartInTray();
        Exception? failure = null;
        form.BeginInvoke(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var token = timeout.Token;
                var before = await QuadCastController.ReadAsync(token);
                var windows = WindowsAudio.Read(WindowsAudio.QuadCastName).Capture
                    ?? throw new IOException("Windows did not report a QuadCast 2 capture endpoint.");
                var problem = (string?)typeof(MainForm).GetProperty(cyclePattern ? "PatternShortcutProblem" :
                    "MicrophoneShortcutProblem", InstancePrivate)!.GetValue(form);
                Require(problem is null, problem ?? "Microphone shortcut registration failed.");
                var tray = (TrayIcon)typeof(MainForm).GetField("tray", InstancePrivate)!.GetValue(form)!;
                if (cyclePattern)
                {
                    if (before.Muted != true)
                    {
                        Console.WriteLine("Pominięto zmianę charakterystyki na aktywnym mikrofonie.");
                        return;
                    }
                    var original = before.Pattern ?? throw new IOException("QuadCast 2 did not report the original pattern.");
                    var expected = QuadCastController.NextPattern(original);
                    try
                    {
                        _ = SendMessage(tray.Handle, HotkeyMessage, (nint)ShortcutAction.MicrophonePattern,
                            (nint)(((uint)Keys.F8 << 16) | ShiftControl));
                        await WaitForSpeechAsync(HardwareNotifications.Describe(HardwareSignal.QuadCastPattern, (int)expected).Text);
                        Require(await QuadCastController.ReadAsync(token) == (before with { Pattern = expected }) &&
                            WindowsAudio.Read(WindowsAudio.QuadCastName).Capture == windows && !form.Visible,
                            "The pattern shortcut must change only the hardware pattern while the main window stays hidden.");
                        Console.WriteLine($"OK  Z zasobnika i w trybie ręcznego zapisu. USB i NVDA potwierdziły {original} → {expected}.");
                    }
                    finally
                    {
                        using var restore = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        Require((await QuadCastController.ChangeAsync(original, null, restore.Token)).Pattern == original,
                            "Could not restore the original polar pattern.");
                        Console.WriteLine($"OK  Przywrócono {original}. Wyciszenie mikrofonu i wejście Windows bez zmian.");
                    }
                    return;
                }
                if (before.Muted != false)
                {
                    Require(before.Muted == true, "QuadCast 2 did not confirm the starting hardware state.");
                    var same = await QuadCastController.ChangeAsync(null, true, token);
                    Require(same.Muted == true && WindowsAudio.Read(WindowsAudio.QuadCastName).Capture == windows,
                        "Requesting an unchanged hardware mute must leave Windows capture settings intact.");
                    Console.WriteLine("OK  QuadCast 2 potwierdził wyciszenie przez USB. Odczyt wejścia Windows bez zmian.");
                    Console.WriteLine("Pominięto przełączanie skrótem. Próba nie odcisza mikrofonu wyciszonego na starcie.");
                    return;
                }
                try
                {
                    await PressAndReadAsync(true, "QuadCast 2 wyciszony sprzętowo.");
                    await PressAndReadAsync(false, "QuadCast 2 odciszony sprzętowo.");
                }
                finally
                {
                    using var restore = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    if ((await QuadCastController.ReadAsync(restore.Token)).Muted != before.Muted)
                        _ = await QuadCastController.ChangeAsync(null, before.Muted, restore.Token);
                }

                async Task PressAndReadAsync(bool muted, string expected)
                {
                    _ = SendMessage(tray.Handle, HotkeyMessage, 2, (nint)(((uint)Keys.F10 << 16) | ShiftControl));
                    await WaitForSpeechAsync(expected);
                    Require((await QuadCastController.ReadAsync(token)).Muted == muted && !form.Visible,
                        "The shortcut must toggle hardware mute in the tray.");
                    Require(WindowsAudio.Read(WindowsAudio.QuadCastName).Capture == windows,
                        "Windows input settings changed.");
                    Console.WriteLine($"OK  {expected} Potwierdzenie USB i NVDA, odczyt wejścia Windows bez zmian.");
                }

                async Task WaitForSpeechAsync(string expected)
                {
                    while (form.LastHardwareMessage != expected || form.LastHardwareSpeechStatus is null)
                        await Task.Delay(25, token);
                    Require(form.LastHardwareSpeechStatus == 0, "NVDA did not accept the microphone confirmation.");
                }
            }
            catch (Exception error) { failure = error; }
            finally { context.ExitThread(); }
        });
        Application.Run(context);
        if (failure is not null)
            throw new InvalidOperationException("The QuadCast 2 shortcut audit failed.", failure);
    }

    private static void Press(TrayIcon tray) =>
        _ = SendMessage(tray.Handle, HotkeyMessage, 1, (nint)(((uint)Keys.F11 << 16) | ShiftControl));

    private static void CheckAvailable()
    {
        Require(RegisterHotKey(0, CompetitorId, ShiftControl, (uint)Keys.F11), "Ctrl+Shift+F11 remained registered.");
        Require(UnregisterHotKey(0, CompetitorId), "Could not release the test registration.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
