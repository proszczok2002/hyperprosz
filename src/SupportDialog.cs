using System.ComponentModel;
using System.Diagnostics;

namespace HyperProsz;

internal sealed class SupportDialog : Form
{
    public SupportDialog(AppTheme theme)
    {
        Text = T("Wsparcie i kontakt", "Support and contact");
        AccessibleName = Text;
        Icon = ProductInfo.ApplicationIcon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(320, 0);
        Font = SystemFonts.MessageBoxFont;

        var fields = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
            Dock = DockStyle.Top, Padding = new Padding(10, 5, 10, 6)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var first = Destination(T("Wesprzyj przez &PayPal", "Support via &PayPal"), "https://paypal.me/proszczok");
        Destination(T("Wesprzyj przez &Revolut", "Support via &Revolut"), "https://revolut.me/r_rosiejka");
        Destination(T("Projekt na &GitHubie", "Project on &GitHub"), UpdateService.Repository);
        Destination(T("&Strona autora", "Author’s &website"), "https://proszczok.pl/");
        var close = AddButton(T("&Zamknij", "&Close"));
        close.DialogResult = DialogResult.Cancel;

        Controls.Add(fields);
        ActiveControl = first;
        CancelButton = close;
        AppAppearance.Apply(this, theme);

        Button AddButton(string label)
        {
            var button = new Button
            {
                Text = label, AccessibleName = label.Replace("&", "", StringComparison.Ordinal), AutoSize = true,
                Padding = new Padding(6, 3, 6, 3), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                TabIndex = fields.RowCount
            };
            fields.Controls.Add(button, 0, fields.RowCount++);
            return button;
        }

        Button Destination(string label, string address)
        {
            var button = AddButton(label);
            button.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); }
                catch (Win32Exception error)
                {
                    MessageBox.Show(this, T($"Nie można otworzyć przeglądarki. {error.Message}",
                        $"Could not open the browser. {error.Message}"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            return button;
        }
    }
}
