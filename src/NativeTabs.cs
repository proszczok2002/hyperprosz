namespace HyperProsz;

internal sealed class NativeTabs : TabControl
{
    private const int GetObject = 0x003D;
    private const int ClientObject = -4;
    private const int AutomationRoot = -25;

    protected override void WndProc(ref Message message)
    {
        // The native tab proxy reports focus on the selected header. The WinForms
        // provider can report focus on the list as well (dotnet/winforms#13004).
        if (message.Msg == GetObject && unchecked((int)message.LParam) is ClientObject or AutomationRoot)
        {
            DefWndProc(ref message);
            return;
        }

        base.WndProc(ref message);
    }
}
