namespace HyperProsz;

internal sealed partial class MainForm
{
    private static string NoDevicesMessage => T("Nie wykryto obsługiwanych urządzeń HyperX. F5 odświeża stan.",
        "No supported HyperX devices detected. Press F5 to refresh.");

    private bool HeadsetAvailable => cloud.Linked == true || (cloud.Linked is null && cloudAudio.HasEndpoint);
    private bool QuadCastAvailable => quad.Present || quadAudio.HasEndpoint;

    private void UpdateDeviceTabs()
    {
        bool headset = HeadsetAvailable;
        bool microphone = QuadCastAvailable;
        var available = devicePages.Where((_, index) => index < 2 ? headset : microphone).ToArray();
        if (tabs.TabPages.Cast<TabPage>().SequenceEqual(available))
            return;

        var selected = tabs.SelectedTab;
        bool moveFocus = tabs.ContainsFocus && (selected is null || !available.Contains(selected));
        foreach (var page in devicePages)
            if (!available.Contains(page))
                tabs.TabPages.Remove(page);
        for (int index = 0; index < available.Length; index++)
            if (!tabs.TabPages.Contains(available[index]))
                tabs.TabPages.Insert(index, available[index]);

        if (tabToRestore is { } preferred && available.Contains(preferred))
        {
            tabs.SelectedTab = preferred;
            tabToRestore = null;
        }
        else if (selected is not null && available.Contains(selected))
        {
            tabs.SelectedTab = selected;
        }

        bool any = available.Length > 0;
        tabs.Visible = any;
        applyLive.Visible = any;
        if (!any)
            result.Text = NoDevicesMessage;
        else if (result.Text == NoDevicesMessage)
            result.Text = T("Wybierz kartę urządzenia.", "Choose a device tab.");
        if (moveFocus)
            FocusDevicePage();
    }

    private void FocusDevicePage()
    {
        if (tabs.Visible)
            tabs.Focus();
        else
            result.Focus();
    }
}
