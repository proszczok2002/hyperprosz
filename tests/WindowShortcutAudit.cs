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
