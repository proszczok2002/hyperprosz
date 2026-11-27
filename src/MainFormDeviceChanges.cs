namespace HyperProsz;

internal sealed partial class MainForm
{
    private readonly CheckBox applyLive = new()
    {
        Text = T("Stosuj zmiany ustawień w locie", "Apply device settings as you change them"),
        AccessibleDescription = T("Dotyczy ustawień słuchawek, korektora i mikrofonu. Po odznaczeniu użyj Zastosuj.",
            "Applies to the headset, equalizer and microphone. Clear to use the Apply buttons."),
        AutoSize = true, TabIndex = 1, Margin = new Padding(10, 4, 10, 4)
    };
    private readonly System.Windows.Forms.Timer applyTimer = new() { Interval = 180 };
    private readonly Dictionary<HardwareSignal, Func<Task>> liveChanges = [];
    private bool applyingLiveChanges;

    private void AddLiveMode(TableLayoutPanel root)
    {
        applyLive.AccessibleName = applyLive.Text;
        applyLive.Checked = settings.ApplyDeviceChangesImmediately;
        applyLive.CheckedChanged += (_, _) => SaveLiveMode();
        applyTimer.Tick += async (_, _) => await ApplyLiveChangesAsync();
        root.Controls.Add(applyLive, 0, 1);
    }

    private void SaveLiveMode()
    {
        if (applyLive.Checked == settings.ApplyDeviceChangesImmediately)
            return;

        try
        {
            var selection = settings with { ApplyDeviceChangesImmediately = applyLive.Checked };
            if (settingsPath is not null)
                selection.Save(settingsPath);
            settings = selection;
            if (!settings.ApplyDeviceChangesImmediately)
            {
                applyTimer.Stop();
                liveChanges.Clear();
            }
        }
        catch (Exception error) when (SettingsError(error))
        {
            applyLive.Checked = settings.ApplyDeviceChangesImmediately;
            Report(T($"Nie udało się zapisać trybu w config.ini. {error.Message}",
                $"Could not save the mode in config.ini. {error.Message}"), error: true);
        }
    }

    private static void WhenChoiceChanges(ComboBox control, Action change)
    {
        control.SelectedIndexChanged += (_, _) =>
        {
            if (!control.DroppedDown)
                change();
        };
        control.SelectionChangeCommitted += (_, _) => change();
    }

    private void QueueLiveChange(HardwareSignal signal, Func<Task> apply)
    {
        if (!settings.ApplyDeviceChangesImmediately || monitoringDisposed)
            return;

        liveChanges[signal] = apply;
        applyTimer.Stop();
        applyTimer.Start();
    }

    private async Task ApplyLiveChangesAsync()
    {
        if (busy || applyingLiveChanges)
            return;

        applyTimer.Stop();
        applyingLiveChanges = true;
        try
        {
            while (!monitoringDisposed && !applyTimer.Enabled && liveChanges.Count > 0)
            {
                var next = liveChanges.First();
                liveChanges.Remove(next.Key);
                await next.Value();
            }
        }
        finally { applyingLiveChanges = false; }
    }
}
