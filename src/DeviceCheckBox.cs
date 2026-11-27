namespace HyperProsz;

internal sealed class DeviceCheckBox : CheckBox
{
    private readonly DeviceEdit<bool> edit;

    public DeviceCheckBox(string text)
    {
        Text = text;
        AccessibleName = text.Replace("&", "", StringComparison.Ordinal);
        AutoSize = true;
        edit = new(ShowValue);
    }

    internal event Action? Edited;

    internal void Display(bool? value, bool completed = false, bool reset = false) => edit.Display(value, completed, reset);

    internal bool? BeginWrite() => edit.BeginWrite();

    private void ShowValue(bool? value)
    {
        CheckState = value switch
        {
            true => CheckState.Checked,
            false => CheckState.Unchecked,
            null => CheckState.Indeterminate
        };
        Enabled = value.HasValue;
    }

    protected override void OnCheckStateChanged(EventArgs e)
    {
        base.OnCheckStateChanged(e);
        if (Enabled && CheckState != CheckState.Indeterminate && edit.Edit(Checked))
            Edited?.Invoke();
    }
}
