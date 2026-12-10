using System.Security;

namespace HyperProsz;

internal sealed partial class MainForm
{
    private AppSettings settings;
    private readonly string? settingsPath;

    private AnnouncementPreferences announcementPreferences => settings.Announcements;

    internal AppSettings Settings => settings;
    internal bool ReloadInterface { get; private set; }
    internal (int Tab, Rectangle Bounds, FormWindowState State) ViewBeforeReload { get; private set; }

    internal void RestoreView(int tab, Rectangle? bounds, FormWindowState state)
    {
        tabToRestore = tab >= 0 && tab < devicePages.Length ? devicePages[tab] : null;
        if (bounds is Rectangle previous)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = previous;
            WindowState = state;
        }
    }

    private Task ShowSettingsAsync(bool notifications = false) => WorkAsync("", () =>
    {
        try
        {
            string executable = Environment.ProcessPath!;
            var current = settings with { StartWithWindows = WindowsStartup.IsEnabled(executable) };
            using var dialog = new SettingsDialog(current, notifications, updates is null ? null : CheckFromSettingsAsync,
                WindowShortcutProblem, MicrophoneShortcutProblem, HeadsetAvailable, QuadCastAvailable);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var accepted = dialog.AcceptedUpdate;
                bool reload = SaveSettings(dialog.Selection with { LastUpdateCheck = settings.LastUpdateCheck },
                    executable, deferReload: accepted is not null);
                if (accepted is not null && !InstallUpdate(accepted) && reload)
                    QueueInterfaceReload();
            }
        }
        catch (Exception error) when (SettingsError(error))
        {
            Report(T($"Nie udało się zapisać ustawień w config.ini lub autostartu. {error.Message}",
                $"Could not save config.ini or update Windows startup. {error.Message}"), error: true);
        }
        return Task.CompletedTask;
    });

    private void SaveSpeechToggle()
    {
        try
        {
            SaveSettings(settings with { Announcements = announcementPreferences.WithEnabled(automaticSpeech.Checked) });
        }
        catch (Exception error) when (SettingsError(error))
        {
            Report(T($"Nie udało się zapisać komunikatów w config.ini. {error.Message}",
                $"Could not save announcement settings in config.ini. {error.Message}"), error: true);
        }
        finally { automaticSpeech.Checked = announcementPreferences.Enabled; }
    }

    private bool SaveSettings(AppSettings selection, string? executable = null, bool deferReload = false)
    {
        void Persist()
        {
            if (settingsPath is not null)
                selection.Save(settingsPath);
        }

        if (settingsPath is not null && executable is not null)
            WindowsStartup.Save(executable, selection.StartWithWindows, Persist);
        else
            Persist();

        bool reload = settings.Language != selection.Language || settings.Theme != selection.Theme;
        settings = selection;
        UpdateShortcuts();
        automaticSpeech.Checked = announcementPreferences.Enabled;
        ScheduleAutomaticUpdateCheck();
        if (reload && !deferReload)
            QueueInterfaceReload();
        else if (executable is not null && (WindowShortcutProblem is not null || MicrophoneShortcutProblem is not null))
            Report(string.Join(" ", new[] { WindowShortcutProblem, MicrophoneShortcutProblem }.OfType<string>()), error: true);
        else
            Report(T("Zapisano ustawienia.", "Settings saved."));
        return reload;
    }

    private void QueueInterfaceReload()
    {
        ViewBeforeReload = (Array.IndexOf(devicePages, tabs.SelectedTab), WindowState == FormWindowState.Normal ? Bounds : RestoreBounds, WindowState);
        BeginInvoke(() =>
        {
            ReloadInterface = true;
            ExitApplication();
        });
    }

    private static bool SettingsError(Exception error) => error is IOException or UnauthorizedAccessException or SecurityException;
}
