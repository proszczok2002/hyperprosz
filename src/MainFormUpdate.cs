using System.ComponentModel;
using System.Text.Json;

namespace HyperProsz;

internal sealed partial class MainForm
{
    private readonly UpdateService? updates;
    private bool checkAtStartup;
    private bool checkingForUpdates;
    private bool handingOffUpdate;

    private IWin32Window? UpdateOwner => Visible && WindowState != FormWindowState.Minimized ? this : null;

    private async Task CheckAtStartupAsync()
    {
        if (!checkAtStartup)
            return;
        checkAtStartup = false;
        if (updates is null || !settings.ShouldCheckForUpdates(DateTimeOffset.UtcNow))
            return;

        var cancellation = closing.Token;
        var update = await CheckForUpdateAsync(owner: null, automatic: true);
        if (update is null)
            return;

        try
        {
            while (busy)
                await Task.Delay(250, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (settings.AutomaticUpdates)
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
        finally { checkingForUpdates = false; }
    }

    private static bool OfferUpdate(IWin32Window? owner, ReleaseUpdate update)
    {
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

    internal void ShowUpdateFailure() => UpdateMessage(UpdateOwner, UpdateFailureMessage, MessageBoxIcon.Error);

    private static string UpdateCaption => T("Aktualizacja hyperprosz", "hyperprosz update");
    private static string UpdateFailureMessage => T(
        "Nie udało się zainstalować aktualizacji hyperprosz. Możesz ponowić próbę w ustawieniach.",
        "Could not install the hyperprosz update. You can retry from Settings.");

    private static void UpdateMessage(IWin32Window? owner, string message, MessageBoxIcon icon = MessageBoxIcon.Information) =>
        MessageBox.Show(owner, message, UpdateCaption, MessageBoxButtons.OK, icon);
}
