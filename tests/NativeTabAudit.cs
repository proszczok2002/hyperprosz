using System.Runtime.InteropServices;
using Accessibility;

internal static class NativeTabAudit
{
    private const uint ClientObject = unchecked((uint)-4);

    public static bool HasNativeHeaders(TabControl tabs, string[] expected)
    {
        nint handle = tabs.Handle;
        Guid iid = typeof(IAccessible).GUID;
        Marshal.ThrowExceptionForHR(AccessibleObjectFromWindow(handle, ClientObject, in iid, out var accessible));
        int original = tabs.SelectedIndex;
        try
        {
            if (Equals(accessible.get_accRole(0), (int)AccessibleRole.PageTabList) &&
                accessible.accChildCount == expected.Length && !UiaHasServerSideProvider(handle))
            {
                for (int index = 0; index < expected.Length; index++)
                {
                    tabs.SelectedIndex = index;
                    int id = index + 1;
                    if (accessible.get_accName(id) != expected[index] ||
                        !Equals(accessible.get_accRole(id), (int)AccessibleRole.PageTab) ||
                        accessible.get_accState(id) is not int state ||
                        (state & (int)AccessibleStates.Selected) == 0)
                        return false;
                }
                return true;
            }
            return false;
        }
        finally
        {
            tabs.SelectedIndex = original;
            Marshal.ReleaseComObject(accessible);
        }
    }

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(nint window, uint objectId, in Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);

    [DllImport("UIAutomationCore.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UiaHasServerSideProvider(nint window);
}
