namespace HyperProsz;

internal sealed class ShortcutDialog : Form
{
    private readonly Dictionary<ShortcutModifiers, CheckBox> modifiers = [];
    private readonly ComboBox key;

    internal ShortcutDialog(string action, KeyboardShortcut current, KeyboardShortcut defaults, AppTheme theme)
    {
        Text = T($"Zmień skrót — {action}", $"Change shortcut — {action}");
        AccessibleName = Text;
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ClientSize = new Size(440, 290);
        MinimumSize = new Size(400, 290);

        var fields = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill,
            AutoScroll = true, Padding = new Padding(10), TabStop = false
        };
        foreach (var modifier in KeyboardShortcut.ModifierKeys)
        {
            string label = modifier == ShortcutModifiers.Win ? "Windows" : modifier.ToString();
            var box = new CheckBox { Text = label, AccessibleName = label, AutoSize = true, TabIndex = fields.Controls.Count };
            modifiers.Add(modifier, box);
            fields.Controls.Add(box);
        }

        string keyLabel = T("Klawisz skrótu", "Shortcut key");
        fields.Controls.Add(new Label
        {
            Text = T("&Klawisz skrótu", "Shortcut &key"), AutoSize = true, TabIndex = fields.Controls.Count
        });
        key = new ComboBox
        {
            AccessibleName = keyLabel, DropDownStyle = ComboBoxStyle.DropDownList, Width = 160,
            AccessibleDescription = T("Wybierz klawisz strzałkami. Zaznacz co najmniej jeden modyfikator.",
                "Choose the key with the arrow keys. Select at least one modifier."),
            TabIndex = fields.Controls.Count
        };
        key.Items.AddRange(KeyboardShortcut.KeyChoices.Select(KeyboardShortcut.KeyLabel).ToArray());
        fields.Controls.Add(key);

        var restore = new Button
        {
            Text = T($"Przywróć &domyślną kombinację ({defaults})", $"Restore &default combination ({defaults})"),
            AccessibleName = T($"Przywróć domyślną kombinację ({defaults})", $"Restore default combination ({defaults})"),
            AutoSize = true,
            TabIndex = fields.Controls.Count
        };
        restore.Click += (_, _) =>
        {
            SetKeys(defaults);
            key.Focus();
        };
        fields.Controls.Add(restore);

        var save = new Button { Text = T("&OK", "&OK"), AutoSize = true, DialogResult = DialogResult.OK, TabIndex = 0 };
        var cancel = new Button { Text = T("&Anuluj", "&Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel, TabIndex = 1 };
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false, TabStop = false, TabIndex = 1
        };
        buttons.Controls.AddRange([save, cancel]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(7) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(fields, 0, 0);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);

        SetKeys(current);
        AcceptButton = save;
        CancelButton = cancel;
        Shown += (_, _) => modifiers[ShortcutModifiers.Ctrl].Focus();
        AppAppearance.Apply(this, theme);
    }

    internal KeyboardShortcut Selection => new(
        modifiers.Where(item => item.Value.Checked).Aggregate((ShortcutModifiers)0, (keys, item) => keys | item.Key),
        KeyboardShortcut.KeyChoices[key.SelectedIndex]);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && Selection.Modifiers == 0)
        {
            e.Cancel = true;
            DialogResult = DialogResult.None;
            MessageBox.Show(this, T("Zaznacz co najmniej jeden modyfikator.", "Select at least one modifier."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            modifiers[ShortcutModifiers.Ctrl].Focus();
        }
        base.OnFormClosing(e);
    }

    private void SetKeys(KeyboardShortcut shortcut)
    {
        foreach (var (modifier, box) in modifiers)
            box.Checked = (shortcut.Modifiers & modifier) != 0;
        key.SelectedIndex = Array.IndexOf(KeyboardShortcut.KeyChoices, shortcut.Key);
    }
}
