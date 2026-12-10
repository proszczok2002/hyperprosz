using System.Runtime.InteropServices;

namespace HyperProsz;

// Version 4 callbacks provide keyboard activation and keyboard menus.
internal sealed class TrayIcon : NativeWindow, IDisposable
{
    private const int CallbackMessage = 0x8000 + 17;
    private const int HotkeyMessage = 0x0312;
    private const int WindowShortcutId = 1;
    private const int MicrophoneShortcutId = 2;
    private const uint ShiftControlNoRepeat = 0x0004 | 0x0002 | 0x4000;
    internal const int HotkeyAlreadyRegistered = 1409;
    private const int Add = 0;
    private const int Delete = 2;
    private const int SetFocus = 3;
    private const int SetVersion = 4;
    private const uint IconId = 1;
    private const uint IconFlags = 0x01 | 0x02 | 0x04 | 0x80;
    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private readonly Icon icon;
    private readonly ContextMenuStrip menu;
    private readonly System.Windows.Forms.Timer registrationTimer = new() { Interval = 1500 };
    private bool modernCallbacks;
    private bool windowShortcutRegistered;
    private bool microphoneShortcutRegistered;

    internal TrayIcon(Icon icon, ContextMenuStrip menu)
    {
        this.icon = icon;
        this.menu = menu;
        menu.Closed += MenuClosed;
        registrationTimer.Tick += (_, _) => RegisterIcon();
        CreateHandle(new CreateParams { Caption = ProductInfo.Caption });
        RegisterIcon();
    }

    internal event Action? Activated;
    internal event Action? WindowShortcutPressed;
    internal event Action? MicrophoneShortcutPressed;
    internal bool IsRegistered { get; private set; }

    internal string Tooltip => ProductInfo.Caption;

    internal int? SetWindowShortcut(bool enabled) =>
        SetShortcut(enabled, WindowShortcutId, Keys.F11, ref windowShortcutRegistered);

    internal int? SetMicrophoneShortcut(bool enabled) =>
        SetShortcut(enabled, MicrophoneShortcutId, Keys.F10, ref microphoneShortcutRegistered);

    private int? SetShortcut(bool enabled, int id, Keys key, ref bool registered)
    {
        if (registered == enabled)
            return null;

        bool changed = enabled
            ? RegisterHotKey(Handle, id, ShiftControlNoRepeat, (uint)key)
            : UnregisterHotKey(Handle, id);
        if (!changed)
            return Marshal.GetLastPInvokeError();

        registered = enabled;
        return null;
    }

    private void RegisterIcon()
    {
        var data = Data();
        IsRegistered = Shell_NotifyIcon(Add, ref data);
        registrationTimer.Enabled = !IsRegistered;
        data.Version = 4;
        modernCallbacks = IsRegistered && Shell_NotifyIcon(SetVersion, ref data);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam == WindowShortcutId && windowShortcutRegistered)
        {
            WindowShortcutPressed?.Invoke();
            return;
        }
        if (message.Msg == HotkeyMessage && message.WParam == MicrophoneShortcutId && microphoneShortcutRegistered)
        {
            MicrophoneShortcutPressed?.Invoke();
            return;
        }
        if (message.Msg == TaskbarCreated)
            RegisterIcon();
        else if (message.Msg == CallbackMessage &&
            ProcessNotification(unchecked((int)message.LParam) & 0xffff, unchecked((int)message.WParam)))
            return;
        base.WndProc(ref message);
    }

    internal bool ProcessNotification(int notification, int position)
    {
        switch (notification)
        {
            case 0x0400: // NIN_SELECT
            case 0x0401: // NIN_KEYSELECT
            case 0x0202: // WM_LBUTTONUP
                Activated?.Invoke();
                return true;
            case 0x007b: // WM_CONTEXTMENU
            case 0x0205 when !modernCallbacks: // WM_RBUTTONUP
                Point anchor = modernCallbacks ? new Point((short)position, (short)(position >> 16)) : Control.MousePosition;
                _ = SetForegroundWindow(Handle);
                menu.Show(anchor);
                return true;
            default:
                return false;
        }
    }



    private void MenuClosed(object? sender, ToolStripDropDownClosedEventArgs e)
    {
        if (IsRegistered && e.CloseReason == ToolStripDropDownCloseReason.Keyboard)
        {
            var data = Data();
            _ = Shell_NotifyIcon(SetFocus, ref data);
        }
    }

    public void Dispose()
    {
        if (Handle == 0)
            return;
        _ = SetWindowShortcut(false);
        _ = SetMicrophoneShortcut(false);
        menu.Closed -= MenuClosed;
        registrationTimer.Dispose();
        if (IsRegistered)
        {
            var data = Data();
            _ = Shell_NotifyIcon(Delete, ref data);
        }
        IsRegistered = false;
        DestroyHandle();
    }

    private NotifyIconData Data() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = Handle,
        Id = IconId,
        Flags = IconFlags,
        Callback = CallbackMessage,
        Icon = icon.Handle,
        Tip = Tooltip,
        Info = "",
        Title = ""
    };

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterWindowMessage(string message);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);



    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }
}
