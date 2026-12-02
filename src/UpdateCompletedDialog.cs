using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;

namespace HyperProsz;

internal sealed class UpdateCompletedDialog : Form
{
    internal UpdateCompletedDialog(AppTheme theme, string releaseNotes, Action<string>? copyText = null)
    {
        Text = T($"Co zmieniono w hyperprosz {ProductInfo.VersionText}", $"What's changed in hyperprosz {ProductInfo.VersionText}");
        AccessibleName = Text;
        Icon = ProductInfo.ApplicationIcon;
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 360);
        MinimumSize = new Size(500, 300);
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        MaximizeBox = false;

        var notes = new TextBox
        {
            AccessibleName = T("Opis zmian", "Release notes"),
            Text = releaseNotes.Length > 0 ? releaseNotes
                : T("Brak opisu zmian dla tej wersji.", "No release notes are available for this version."),
            ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, TabIndex = 0
        };
        var feedback = new Label { AutoSize = true, Dock = DockStyle.Fill, TabStop = false };
        var copy = Button(T("Skopiuj do &schowka", "&Copy to clipboard"), 0);
        copy.Click += (_, _) =>
        {
            try
            {
                (copyText ?? Clipboard.SetText)(notes.Text);
                Announce(T("Skopiowano opis zmian.", "Release notes copied."), error: false);
            }
            catch (ExternalException)
            {
                Announce(T("Schowek jest zajęty. Spróbuj ponownie.", "The clipboard is busy. Please try again."), error: true);
            }
        };
        var open = Button(T("&Otwórz hyperprosz", "&Open hyperprosz"), 1);
        open.DialogResult = DialogResult.OK;
        var close = Button(T("&Zamknij", "C&lose"), 2);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, Anchor = AnchorStyles.Right, AutoSize = true,
            WrapContents = false, TabIndex = 1, TabStop = false
        };
        buttons.Controls.AddRange([copy, open, close]);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(10), RowCount = 3, ColumnCount = 1, TabStop = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(notes, 0, 0);
        layout.Controls.Add(feedback, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        ActiveControl = notes;
        Shown += (_, _) => notes.Select(0, 0);
        AppAppearance.Apply(this, theme);

        void Announce(string message, bool error)
        {
            feedback.Text = message;
            feedback.AccessibilityObject.RaiseAutomationNotification(
                error ? AutomationNotificationKind.ActionAborted : AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.ImportantMostRecent, message);
        }
    }

    private static Button Button(string text, int tab) => new()
    {
        Text = text, AccessibleName = text.Replace("&", "", StringComparison.Ordinal), AutoSize = true, TabIndex = tab
    };
}
