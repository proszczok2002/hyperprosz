using System.ComponentModel;
using System.Diagnostics;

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
        string executable = Environment.ProcessPath!;
        // Keep the shared name from 0.4 and the installation-scoped name used by 1.0 and 1.01.
        using var sessionInstance = new Mutex(true, @"Local\hyperprosz-a9cdf489-913d-4b65-85c0-8035016010c5", out bool firstInSession);
        using var installInstance = new Mutex(true, InstallationMutexName(executable), out bool firstInFolder);
        if (!firstInSession || !firstInFolder || (!updateRestart && OtherInstallationIsRunning(executable)))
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
        int selectedTab = -1;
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
                    form.BeginInvoke(() => form.CompleteUpdate(ready));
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

    private static string InstallationMutexName(string executable) =>
        $@"Local\HyperProsz.Instance.{UpdateInstaller.InstallationId(executable)}";

    private static bool OtherInstallationIsRunning(string currentPath)
    {
        using var current = Process.GetCurrentProcess();
        bool found = false;
        foreach (var copy in Process.GetProcessesByName(ProductInfo.Name))
        {
            using (copy)
            {
                if (found || copy.Id == current.Id)
                    continue;
                try
                {
                    if (copy.SessionId == current.SessionId && copy.MainModule?.FileName is { } otherPath &&
                        !string.Equals(otherPath, currentPath, StringComparison.OrdinalIgnoreCase) &&
                        Mutex.TryOpenExisting(InstallationMutexName(otherPath), out var existing))
                    {
                        existing.Dispose();
                        found = true;
                    }
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    // The process may have just exited or belong to another Windows account.
                }
            }
        }
        return found;
    }
}
