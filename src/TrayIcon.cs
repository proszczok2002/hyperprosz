using System.Runtime.InteropServices;

namespace HyperProsz;

// The version 4 callback provides keyboard activation, keyboard menus and a single hover notification.
internal sealed class TrayIcon : NativeWindow, IDisposable
{
    private const int CallbackMessage = 0x8000 + 17;
    private const int Add = 0;
    private const int Modify = 1;
    private const int Delete = 2;
    private const int SetFocus = 3;
    private const int SetVersion = 4;
    private const uint IconId = 1;
    private const uint IconFlags = 0x01 | 0x02 | 0x04 | 0x80;
    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private readonly Icon icon;
    private readonly ContextMenuStrip menu;
    private readonly System.Windows.Forms.Timer registrationTimer = new() { Interval = 1500 };
    private readonly System.Windows.Forms.Timer hoverTimer = new() { Interval = 350 };
    private string tooltip;
    private bool modernCallbacks;

    internal TrayIcon(Icon icon, ContextMenuStrip menu, string tooltip)
    {
        this.icon = icon;
        this.menu = menu;
        this.tooltip = tooltip;
        menu.Closed += MenuClosed;
        hoverTimer.Tick += (_, _) => TrackHover();
        registrationTimer.Tick += (_, _) => RegisterIcon();
        CreateHandle(new CreateParams { Caption = "hyperprosz notification icon" });
        RegisterIcon();
    }

    internal event Action? Activated;
    internal event Action? Hover;
    internal bool IsRegistered { get; private set; }
    internal bool IsHovered { get; private set; }

    internal string Tooltip
    {
        get => tooltip;
        set
        {
            if (tooltip == value)
                return;
            tooltip = value;
            if (IsRegistered)
            {
                var data = Data();
                _ = Shell_NotifyIcon(Modify, ref data);
            }
        }
    }

    private void RegisterIcon()
    {
        var data = Data();
        IsRegistered = Shell_NotifyIcon(Add, ref data);
        registrationTimer.Enabled = !IsRegistered;
        data.Version = 4;
        modernCallbacks = IsRegistered && Shell_NotifyIcon(SetVersion, ref data);
        EndHover();
    }

    protected override void WndProc(ref Message message)
    {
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
            case 0x0200: // WM_MOUSEMOVE
                // The shell supplies mouse movement even when it shows its standard tooltip.
                hoverTimer.Start();
                return true;
            case 0x0406: // NIN_POPUPOPEN
                EnterHover();
                return true;
            case 0x0407: // NIN_POPUPCLOSE
                EndHover();
                return true;
            default:
                return false;
        }
    }

    private void TrackHover()
    {
        var identifier = new NotifyIconIdentifier
        {
            Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(),
            Window = Handle,
            Id = IconId
        };
        if (Shell_NotifyIconGetRect(ref identifier, out WinRect bounds) == 0 &&
            Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom).Contains(Control.MousePosition))
            EnterHover();
        else
            EndHover();
    }

    private void EnterHover()
    {
        if (IsHovered)
            return;
        IsHovered = true;
        Hover?.Invoke();
    }

    private void EndHover()
    {
        hoverTimer.Stop();
        IsHovered = false;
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
        menu.Closed -= MenuClosed;
        EndHover();
        hoverTimer.Dispose();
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
        Tip = tooltip,
        Info = "",
        Title = ""
    };

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterWindowMessage(string message);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out WinRect rectangle);

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect
    {
        public int Left, Top, Right, Bottom;
    }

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
