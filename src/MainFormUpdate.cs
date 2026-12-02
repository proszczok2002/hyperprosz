using System.ComponentModel;
using System.Text.Json;

namespace HyperProsz;

internal sealed partial class MainForm
{
    private readonly UpdateService? updates;
    private readonly bool checkAtStartup;
    private readonly System.Windows.Forms.Timer updateTimer = new();
    private bool updateChecksStarted;
    private bool automaticCheckActive;
    private bool checkingForUpdates;
    private bool handingOffUpdate;
    private DateTimeOffset? lastUpdateAttempt;
    private static Version? lastOfferedUpdate;

    private IWin32Window? UpdateOwner => Visible && WindowState != FormWindowState.Minimized ? this : null;

    private void StartAutomaticUpdateChecks()
    {
        if (updates is null || updateChecksStarted)
            return;

        updateChecksStarted = true;
        // A successful replacement must finish its startup handshake before another check writes the INI.
        if (!checkAtStartup)
            lastUpdateAttempt = DateTimeOffset.UtcNow;

        updateTimer.Tick += async (_, _) => await CheckFromTimerAsync();
        ScheduleAutomaticUpdateCheck();
    }

    private void ScheduleAutomaticUpdateCheck()
    {
        if (monitoringDisposed || !updateChecksStarted)
            return;
        updateTimer.Stop();
        if (!settings.AutomaticUpdates || checkingForUpdates || automaticCheckActive || handingOffUpdate)
            return;

        var delay = settings.TimeUntilNextUpdateCheck(DateTimeOffset.UtcNow, lastUpdateAttempt);
        // Recheck the clock periodically so sleep, resume or a clock adjustment does not leave a stale delay.
        updateTimer.Interval = (int)Math.Clamp(Math.Ceiling(delay.TotalMilliseconds), 1, 5_000);
        updateTimer.Start();
    }

    private async Task CheckFromTimerAsync()
    {
        updateTimer.Stop();
        if (!settings.AutomaticUpdates || checkingForUpdates || automaticCheckActive ||
            settings.TimeUntilNextUpdateCheck(DateTimeOffset.UtcNow, lastUpdateAttempt) > TimeSpan.Zero)
        {
            ScheduleAutomaticUpdateCheck();
            return;
        }

        var cancellation = closing.Token;
        automaticCheckActive = true;
        try
        {
            var update = await CheckForUpdateAsync(owner: null, automatic: true);
            if (update is null || update.Version == lastOfferedUpdate)
                return;

            while (busy)
                await Task.Delay(250, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (settings.AutomaticUpdates && update.Version != lastOfferedUpdate)
            {
                await WorkAsync("", () =>
                {
                    if (OfferUpdate(UpdateOwner, update))
                        InstallUpdate(update);
                    return Task.CompletedTask;
                });
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            automaticCheckActive = false;
            ScheduleAutomaticUpdateCheck();
        }
    }

    private Task CheckFromMenuAsync() => WorkAsync("", async () =>
    {
        var update = await CheckForUpdateAsync(UpdateOwner, automatic: false);
        if (update is not null && OfferUpdate(UpdateOwner, update))
            InstallUpdate(update);
    });

    private async Task<ReleaseUpdate?> CheckFromSettingsAsync(SettingsDialog dialog)
    {
        var update = await CheckForUpdateAsync(dialog, automatic: false);
        return update is not null && !dialog.IsDisposed && dialog.Visible && OfferUpdate(dialog, update) ? update : null;
    }

    private async Task<ReleaseUpdate?> CheckForUpdateAsync(IWin32Window? owner, bool automatic)
    {
        if (updates is null)
            return null;
        if (checkingForUpdates)
        {
            if (!automatic)
                UpdateMessage(owner, T("Sprawdzanie aktualizacji już trwa.", "An update check is already in progress."));
            return null;
        }

        checkingForUpdates = true;
        lastUpdateAttempt = DateTimeOffset.UtcNow;
        var cancellation = closing.Token;
        var settingsDialog = owner as SettingsDialog;
        bool MayShowResult() => !automatic && !cancellation.IsCancellationRequested &&
            (settingsDialog is null || (!settingsDialog.IsDisposed && settingsDialog.Visible));
        try
        {
            var update = await updates.CheckAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            settings = settings with { LastUpdateCheck = DateTimeOffset.UtcNow };
            try
            {
                if (settingsPath is not null)
                    settings.Save(settingsPath);
            }
            catch (Exception error) when (SettingsError(error)) { }

            if (update is null && MayShowResult())
                UpdateMessage(owner, T($"Masz najnowszą wersję hyperprosz ({ProductInfo.VersionText}).",
                    $"You are using the latest version of hyperprosz ({ProductInfo.VersionText})."));
            return update;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException)
        {
            if (MayShowResult())
                UpdateMessage(owner, T("Nie udało się sprawdzić aktualizacji na GitHubie. Spróbuj ponownie później.",
                    "Could not check for updates on GitHub. Try again later."), MessageBoxIcon.Warning);
            return null;
        }
        finally
        {
            checkingForUpdates = false;
            ScheduleAutomaticUpdateCheck();
        }
    }

    private bool OfferUpdate(IWin32Window? owner, ReleaseUpdate update)
    {
        lastOfferedUpdate = update.Version;
        var page = CreateUpdateOffer(update, out var yes);
        return (owner is null ? TaskDialog.ShowDialog(page) : TaskDialog.ShowDialog(owner, page)) == yes;
    }

    internal static TaskDialogPage CreateUpdateOffer(ReleaseUpdate update, out TaskDialogButton yes)
    {
        string version = ProductInfo.FormatReleaseVersion(update.Version);
        string notes = update.NotesFor(IsEnglish);
        if (notes.Length == 0)
            notes = T("Wydawca nie dodał opisu zmian.", "The publisher did not include release notes.");
        yes = new TaskDialogButton(T("&Tak", "&Yes"));
        var no = new TaskDialogButton(T("&Nie", "&No"));
        return new TaskDialogPage
        {
            Caption = UpdateCaption,
            Heading = T($"Dostępny hyperprosz {version}", $"hyperprosz {version} is available"),
            Text = T("Pobrać i zainstalować aktualizację? Program uruchomi się ponownie w zasobniku.",
                "Download and install the update? The app will restart in the notification area.") + "\r\n\r\n" +
                T("Co nowego", "What's new") + "\r\n" + notes,
            Icon = TaskDialogIcon.Information,
            AllowCancel = true,
            Buttons = { yes, no },
            DefaultButton = no
        };
    }

    private bool InstallUpdate(ReleaseUpdate update)
    {
        if (updates is null)
            return false;

        string? staged = null;
        try
        {
            var owner = UpdateOwner;
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            cancellation.CancelAfter(TimeSpan.FromMinutes(8));
            using var dialog = new UpdateDownloadDialog(updates, update, settings.Theme, cancellation);
            DialogResult outcome = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            staged = dialog.StagedFile;
            if (dialog.Failed)
            {
                ShowUpdateFailure();
                return false;
            }
            if (outcome != DialogResult.OK || staged is null || cancellation.IsCancellationRequested)
                return false;

            UpdateInstaller.Start(updates.Executable, staged, update, UpdateFailureMessage);
            staged = null;
            handingOffUpdate = true;
            BeginInvoke(Close);
            return true;
        }
        catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowUpdateFailure();
            return false;
        }
        finally
        {
            if (staged is not null)
            {
                try { File.Delete(staged); }
                catch (Exception error) when (SettingsError(error)) { }
            }
        }
    }

    internal void CompleteUpdate(EventWaitHandle ready)
    {
        ready.Set();
        using var dialog = new UpdateCompletedDialog(settings.Theme, ProductInfo.InstalledReleaseNotes());
        var owner = UpdateOwner;
        var action = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        if (action == DialogResult.OK)
            RevealWindow();
    }

    internal void ShowUpdateFailure() => UpdateMessage(UpdateOwner, UpdateFailureMessage, MessageBoxIcon.Error);

    private static string UpdateCaption => T("Aktualizacja hyperprosz", "hyperprosz update");
    private static string UpdateFailureMessage => T(
        "Nie udało się zainstalować aktualizacji hyperprosz. Możesz ponowić próbę w ustawieniach.",
        "Could not install the hyperprosz update. You can retry from Settings.");

    private static void UpdateMessage(IWin32Window? owner, string message, MessageBoxIcon icon = MessageBoxIcon.Information) =>
        MessageBox.Show(owner, message, UpdateCaption, MessageBoxButtons.OK, icon);
}
