using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HyperProsz;

internal static class QuadCastLighting
{
    private static readonly SemaphoreSlim writer = new(1);

    internal static HidCollection? FindController()
    {
        var matches = HidDevices.Find(0x09af).Where(device =>
            device.UsagePage == 0xff90 && device.Usage == 0xff00 && device.OutputLength == 65).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    // The Windows HID API expects the report ID before the 64-byte QuadCast 2 payload.
    internal static (byte[] Header, byte[] Dark) OffReports()
    {
        var header = new byte[65];
        header[1] = 0x04;
        header[2] = 0xf2;
        header[9] = 0x01;
        var dark = new byte[65];
        dark[1] = dark[5] = 0x81;
        return (header, dark);
    }

    internal static async Task KeepOffAsync(Action<bool> update, CancellationToken cancellation)
    {
        await writer.WaitAsync(cancellation);
        try
        {
            var (header, dark) = OffReports();
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    if (FindController() is { } controller)
                    {
                        using var stream = controller.Open(FileAccess.ReadWrite);
                        SendFrame(stream.SafeFileHandle, header, dark);
                        update(true);
                        while (true)
                        {
                            await Task.Delay(55, cancellation);
                            SendFrame(stream.SafeFileHandle, header, dark);
                        }
                    }
                }
                catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException) { }
                update(false);
                await Task.Delay(1500, cancellation);
            }
        }
        finally { writer.Release(); }
    }

    private static void SendFrame(SafeFileHandle device, byte[] header, byte[] dark)
    {
        if (!HidD_SetFeature(device, header, header.Length) || !HidD_SetFeature(device, dark, dark.Length))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle device, byte[] buffer, int length);
}
