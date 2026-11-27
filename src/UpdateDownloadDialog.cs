using System.Windows.Forms.Automation;

namespace HyperProsz;

internal sealed class UpdateDownloadDialog : Form
{
    private readonly UpdateService service;
    private readonly ReleaseUpdate update;
    private readonly CancellationTokenSource cancellation;
    private readonly ProgressBar progressBar = new() { Dock = DockStyle.Fill };
    private readonly Button cancel;
    private bool finished;

    internal string? StagedFile { get; private set; }
    internal bool Failed { get; private set; }

    internal UpdateDownloadDialog(UpdateService service, ReleaseUpdate update, AppTheme theme, CancellationTokenSource cancellation)
    {
        this.service = service;
        this.update = update;
        this.cancellation = cancellation;
        string version = ProductInfo.FormatReleaseVersion(update.Version);
        Text = T($"Pobieranie hyperprosz {version}", $"Downloading hyperprosz {version}");
        AccessibleName = Text;
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(450, 120);
        progressBar.AccessibleName = T("Postęp pobierania aktualizacji", "Update download progress");
        cancel = new Button
        {
            Text = T("&Anuluj pobieranie", "&Cancel download"),
            AccessibleName = T("Anuluj pobieranie", "Cancel download"),
            AutoSize = true, Anchor = AnchorStyles.Right, TabIndex = 0
        };
        cancel.Click += (_, _) => cancellation.Cancel();
        CancelButton = cancel;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = T("Pobieram aktualizację z GitHuba.", "Downloading the update from GitHub."),
            AutoSize = true }, 0, 0);
        layout.Controls.Add(progressBar, 0, 1);
        layout.Controls.Add(cancel, 0, 2);
        Controls.Add(layout);
        AppAppearance.Apply(this, theme);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        cancel.Focus();
        var progress = new Progress<int>(percent =>
        {
            if (IsDisposed || finished)
                return;
            progressBar.Value = percent;
            if (percent is 25 or 50 or 75)
            {
                progressBar.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.Other,
                    AutomationNotificationProcessing.MostRecent,
                    T($"Pobrano {percent} procent.", $"Downloaded {percent} percent."));
            }
        });
        try { StagedFile = await service.DownloadAsync(update, progress, cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Failed = true;
        }
        finally
        {
            finished = true;
            if (!IsDisposed)
                DialogResult = StagedFile is null ? DialogResult.Cancel : DialogResult.OK;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!finished)
        {
            cancellation.Cancel();
            e.Cancel = e.CloseReason == CloseReason.UserClosing;
        }
        base.OnFormClosing(e);
    }
}
