namespace HyperProsz;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--test-nvda"])
        {
            using var speaker = new PrismSpeech();
            Environment.ExitCode = speaker.Speak(SpeechTest);
            return;
        }

        using var ready = UpdateInstaller.OpenReadySignal(args);
        bool updateFailed = args is [UpdateInstaller.FailedArgument];
        bool updateRestart = ready is not null || updateFailed || args is [UpdateInstaller.TrayArgument];
        bool windowsStartup = args is [WindowsStartup.Argument];
        bool startHidden = windowsStartup || updateRestart;
        string path = AppSettings.PortablePath;
        if (windowsStartup && !File.Exists(path))
            return;

        ApplicationConfiguration.Initialize();
        string installation = UpdateInstaller.InstallationId(Environment.ProcessPath!);
        using var instance = new Mutex(true, $@"Local\HyperProsz.Instance.{installation}", out bool first);
        if (!first)
        {
            if (!startHidden)
            {
                try { SetLanguage(AppSettings.Read(path).Language); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                MessageBox.Show(T("hyperprosz już działa. Otwórz go przez ikonę w zasobniku.",
                        "hyperprosz is already running. Open it from the notification area icon."),
                    "hyperprosz", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return;
        }

        AppSettings settings;
        Exception? configurationError = null;
        try { settings = AppSettings.LoadOrCreate(path, AnnouncementPreferences.LegacyPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            settings = new();
            configurationError = error;
        }
        if (windowsStartup && !settings.StartWithWindows)
            return;

        var updates = UpdateService.ForCurrentExecutable();
        bool checkAtStartup = !updateRestart;
        int selectedTab = 0;
        Rectangle? windowBounds = null;
        FormWindowState windowState = FormWindowState.Normal;
        do
        {
            SetLanguage(settings.Language);
            AppAppearance.ConfigureNative(settings.Theme);
            using var form = new MainForm(settings: settings, settingsPath: path,
                updates: updates, checkAtStartup: checkAtStartup);
            form.RestoreView(selectedTab, windowBounds, windowState);
            // WinForms shows ApplicationContext.MainForm as soon as its loop starts.
            // Manage this form explicitly so startup can stay in the notification area.
            using var context = new ApplicationContext();
            form.FormClosed += (_, _) => context.ExitThread();
            if (startHidden)
                form.StartInTray();
            else
                form.Show();

            if (checkAtStartup == false && startHidden)
            {
                if (ready is not null)
                    form.BeginInvoke(() => ready.Set());
                if (updateFailed)
                    form.BeginInvoke(form.ShowUpdateFailure);
            }

            if (!startHidden && configurationError is not null)
            {
                MessageBox.Show(form, T($"Nie można odczytać lub utworzyć pliku config.ini obok EXE. {configurationError.Message}",
                        $"Could not read or create config.ini next to the EXE. {configurationError.Message}"),
                    "hyperprosz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                configurationError = null;
            }

            if (!form.IsDisposed)
                Application.Run(context);
            if (!form.ReloadInterface)
                break;
            settings = form.Settings;
            (selectedTab, windowBounds, windowState) = form.ViewBeforeReload;
            startHidden = false;
            checkAtStartup = false;
        } while (true);
    }
}
