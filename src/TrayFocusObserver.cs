using System.Runtime.InteropServices;

namespace HyperProsz;

internal sealed class TrayFocusObserver : IDisposable
{
    private const int ProcessIdProperty = 30002;
    private const int ControlTypeProperty = 30003;
    private const int NameProperty = 30005;
    private const int ButtonControl = 50000;
    private readonly TaskCompletionSource stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> registration = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task<bool> Registered => registration.Task;

    internal TrayFocusObserver(Action<bool> focusChanged, Func<int, bool>? isShell = null)
    {
        var handler = new FocusHandler(isShell ?? IsShellProcess, focusChanged);
        var worker = new Thread(() => Watch(handler)) { IsBackground = true, Name = "hyperprosz tray focus" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    private void Watch(FocusHandler handler)
    {
        IAutomation? automation = null;
        ICacheRequest? cache = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e"), throwOnError: true)!;
            automation = (IAutomation)Activator.CreateInstance(type)!;
            automation.CreateCacheRequest(out cache);
            cache.AddProperty(ProcessIdProperty);
            cache.AddProperty(ControlTypeProperty);
            cache.AddProperty(NameProperty);
            automation.AddFocusChangedEventHandler(cache, handler);
            registration.TrySetResult(true);
            stop.Task.GetAwaiter().GetResult();
            automation.RemoveFocusChangedEventHandler(handler);
        }
        catch (Exception error) when (error is COMException or InvalidCastException or UnauthorizedAccessException) { }
        finally
        {
            registration.TrySetResult(false);
            if (cache is not null)
                Marshal.ReleaseComObject(cache);
            if (automation is not null)
                Marshal.ReleaseComObject(automation);
        }
    }

    public void Dispose() => stop.TrySetResult();

    private static bool IsShellProcess(int candidate)
    {
        _ = GetWindowThreadProcessId(GetShellWindow(), out int shell);
        return shell != 0 && candidate == shell;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class FocusHandler(Func<int, bool> isShell, Action<bool> focusChanged) : IFocusHandler
    {
        public int HandleFocusChangedEvent(IElement? sender)
        {
            bool focused = false;
            try
            {
                if (sender is not null)
                {
                    sender.GetCachedPropertyValue(ProcessIdProperty, out var process);
                    if (process is int processId && isShell(processId))
                    {
                        sender.GetCachedPropertyValue(ControlTypeProperty, out var control);
                        sender.GetCachedPropertyValue(NameProperty, out var name);
                        focused = control is ButtonControl && name is string label && label == ProductInfo.Caption;
                    }
                }
            }
            catch (COMException) { }
            focusChanged(focused);
            return 0;
        }
    }

    // Method gaps follow the IUIAutomation declarations in the Windows SDK.
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomation
    {
        void _VtblGap1_17();
        void CreateCacheRequest(out ICacheRequest cache);
        void _VtblGap2_18();
        void AddFocusChangedEventHandler(ICacheRequest cache, IFocusHandler handler);
        void RemoveFocusChangedEventHandler(IFocusHandler handler);
    }

    [ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICacheRequest
    {
        void AddProperty(int id);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IElement
    {
        void _VtblGap1_9();
        void GetCachedPropertyValue(int id, [MarshalAs(UnmanagedType.Struct)] out object value);
    }

    [ComImport, Guid("c270f6b5-5c69-4290-9745-7a7f97169468"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFocusHandler
    {
        [PreserveSig]
        int HandleFocusChangedEvent(IElement? sender);
    }
}
