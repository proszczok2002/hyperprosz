using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HyperProsz;

internal sealed record HidCollection(
    string Path, ushort ProductId, ushort Revision, ushort UsagePage,
    ushort Usage, ushort InputLength, ushort OutputLength)
{
    public FileStream Open(FileAccess access) => HidDevices.Open(Path, access);
}

internal static class HidDevices
{
    private const ushort HyperXVendor = 0x03f0;
    private const uint PresentInterfaces = 0x12;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint Overlapped = 0x40000000;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;

    public static IReadOnlyList<HidCollection> Find(params ushort[] productIds)
    {
        HidD_GetHidGuid(out var guid);
        IntPtr devices = SetupDiGetClassDevsW(in guid, IntPtr.Zero, IntPtr.Zero, PresentInterfaces);
        if (devices == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        var collections = new List<HidCollection>();
        try
        {
            for (uint index = 0; ; index++)
            {
                var item = new DeviceInterface { Size = Marshal.SizeOf<DeviceInterface>() };
                if (!SetupDiEnumDeviceInterfaces(devices, IntPtr.Zero, in guid, index, ref item))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259)
                        return collections;
                    throw new Win32Exception(error);
                }

                string? path = GetPath(devices, ref item);
                if (path is null || !productIds.Any(id =>
                        path.StartsWith($@"\\?\hid#vid_{HyperXVendor:x4}&pid_{id:x4}&",
                            StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith($@"\\?\hid#vid_{HyperXVendor:x4}&pid_{id:x4}#",
                            StringComparison.OrdinalIgnoreCase)))
                    continue;

                using var handle = CreateFileW(path, 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (handle.IsInvalid)
                    continue;
                var attributes = new Attributes { Size = Marshal.SizeOf<Attributes>() };
                if (!HidD_GetAttributes(handle, ref attributes) || attributes.Vendor != HyperXVendor
                    || !productIds.Contains(attributes.Product) || !HidD_GetPreparsedData(handle, out var data))
                    continue;

                try
                {
                    if (HidP_GetCaps(data, out var caps) == 0x00110000)
                        collections.Add(new(path, attributes.Product, attributes.Revision,
                            caps.UsagePage, caps.Usage, caps.InputLength, caps.OutputLength));
                }
                finally
                {
                    HidD_FreePreparsedData(data);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devices);
        }
    }

    public static FileStream Open(string path, FileAccess access)
    {
        uint flags = access == FileAccess.Read ? GenericRead : GenericRead | GenericWrite;
        var handle = CreateFileW(path, flags, ShareReadWrite, IntPtr.Zero, OpenExisting, Overlapped, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }

        try { return new FileStream(handle, access, bufferSize: 1, isAsync: true); }
        catch { handle.Dispose(); throw; }
    }

    internal static async Task ListenAsync(Func<HidCollection?> find, Action<ReadOnlyMemory<byte>> receive,
        Action detached, CancellationToken cancellation, Action? attached = null)
    {
        while (!cancellation.IsCancellationRequested)
        {
            bool opened = false;
            try
            {
                var device = find();
                if (device is not null)
                {
                    using var stream = device.Open(FileAccess.Read);
                    opened = true;
                    attached?.Invoke();
                    var buffer = new byte[device.InputLength];
                    while (!cancellation.IsCancellationRequested)
                    {
                        int count = await stream.ReadAsync(buffer, cancellation);
                        if (count == 0)
                            break;
                        receive(buffer.AsMemory(0, count));
                    }
                }
            }
            catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException) { }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
            finally
            {
                if (opened && !cancellation.IsCancellationRequested)
                    detached();
            }
            try { await Task.Delay(1800, cancellation); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
        }
    }

    private static string? GetPath(IntPtr devices, ref DeviceInterface item)
    {
        SetupDiGetDeviceInterfaceDetailW(devices, ref item, IntPtr.Zero, 0, out int bytes, IntPtr.Zero);
        if (bytes <= 4)
            return null;
        IntPtr buffer = Marshal.AllocHGlobal(bytes);
        try
        {
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            return SetupDiGetDeviceInterfaceDetailW(devices, ref item, buffer, bytes, out _, IntPtr.Zero)
                ? Marshal.PtrToStringUni(IntPtr.Add(buffer, 4))
                : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterface
    {
        internal int Size;
        internal Guid InterfaceClass;
        internal int Flags;
        internal IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes
    {
        internal int Size;
        internal ushort Vendor, Product, Revision;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct HidCaps
    {
        internal ushort Usage, UsagePage, InputLength, OutputLength;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid guid);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref Attributes attributes);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(in Guid guid, IntPtr enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr devices, IntPtr device, in Guid guid,
        uint index, ref DeviceInterface item);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr devices, ref DeviceInterface item,
        IntPtr detail, int bufferSize, out int requiredSize, IntPtr device);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devices);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);
}
