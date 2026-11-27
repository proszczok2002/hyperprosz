namespace HyperProsz;

internal sealed class DeviceCheckBox : CheckBox
{
    private bool displaying;

    public DeviceCheckBox(string text)
    {
        Text = text;
        AccessibleName = text.Replace("&", "", StringComparison.Ordinal);
        AutoSize = true;
    }

    internal event Func<bool, Task>? ChangeRequested;

    internal void Display(bool? value)
    {
        displaying = true;
        try
        {
            CheckState = value switch
            {
                true => CheckState.Checked,
                false => CheckState.Unchecked,
                null => CheckState.Indeterminate
            };
            Enabled = value.HasValue;
        }
        finally { displaying = false; }
    }

    protected override async void OnCheckStateChanged(EventArgs e)
    {
        base.OnCheckStateChanged(e);
        if (!displaying && Enabled && CheckState != CheckState.Indeterminate && ChangeRequested is { } change)
            await change(Checked);
    }
}
