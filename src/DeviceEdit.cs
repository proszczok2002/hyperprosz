namespace HyperProsz;

internal sealed class DeviceEdit<T>(Action<T?> show) where T : struct
{
    private T? actual;
    private T? draft;
    private T? writing;
    private bool displaying;

    public bool Edit(T value)
    {
        if (displaying)
            return false;

        draft = writing is null && Nullable.Equals<T>(value, actual) ? null : value;
        return true;
    }

    public T? BeginWrite() => writing = Nullable.Equals(draft, actual) ? null : draft;

    public void Display(T? value, bool completed = false, bool reset = false)
    {
        actual = value;
        if (completed)
        {
            if (writing is not null && Nullable.Equals(draft, writing))
                draft = null;
            writing = null;
        }

        if (reset || value is null || (writing is null && Nullable.Equals(draft, value)))
            draft = null;

        displaying = true;
        try { show(draft ?? value); }
        finally { displaying = false; }
    }
}
