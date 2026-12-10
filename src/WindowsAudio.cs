using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HyperProsz;

internal sealed record EndpointState(string Id, float Scalar, bool Muted)
{
    public int Percent => (int)Math.Round(Scalar * 100);
}
internal sealed record AudioPair(EndpointState? Playback, EndpointState? Capture);
internal enum AudioFlow { Playback, Capture }

internal static partial class WindowsAudio
{
    public const string CloudName = "HyperX Cloud III S Wireless";
    public const string QuadCastName = "HyperX QuadCast 2";
    private const uint Active = 1;
    private const uint ClsCtxAll = 23;
    private static readonly Guid OwnEventContext = Guid.NewGuid();
    private static readonly Guid EndpointVolumeId = typeof(IAudioEndpointVolume).GUID;
    private static readonly PropertyKey FriendlyName = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    private static readonly Type EnumeratorType =
        Type.GetTypeFromCLSID(new("bcde0395-e52f-467c-8e3d-c4579291692e"), throwOnError: true)!;

    public static AudioPair Read(string model) =>
        new(Find(model, AudioFlow.Playback), Find(model, AudioFlow.Capture));

    internal static bool Matches(string? name, string model) =>
        name is not null && (name.Equals(model, StringComparison.OrdinalIgnoreCase)
            || name.EndsWith($"({model})", StringComparison.OrdinalIgnoreCase));

    public static EndpointState Change(EndpointState before, float scalar, bool muted, Guid? eventContext = null)
    {
        if (!float.IsFinite(scalar) || scalar is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(scalar));

        Guid origin = eventContext ?? OwnEventContext;
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(EnumeratorType)!;
        try
        {
            Verify(enumerator.GetDevice(before.Id, out var device));
            try
            {
                Verify(device.GetState(out uint state));
                if (state != Active)
                    throw new IOException(T("Urządzenie dźwiękowe zostało odłączone.", "The audio device was disconnected."));
                return WithVolume(device, volume =>
                {
                    // Apply only the fields the user changed. External changes to other fields survive.
                    if (muted && !before.Muted)
                        Verify(volume.SetMute(1, in origin));
                    if (scalar != before.Scalar)
                        Verify(volume.SetMasterVolumeLevelScalar(scalar, in origin));
                    if (!muted && before.Muted)
                        Verify(volume.SetMute(0, in origin));
                    return ReadState(volume, before.Id);
                });
            }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    public static async Task ListenAsync(string model, AudioFlow flow, Action<EndpointState?, bool> update,
        CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                if (Find(model, flow) is { } endpoint)
                    await ObserveAsync(endpoint.Id, update, cancellation);
            }
            catch (Exception error) when (error is COMException or IOException or Win32Exception) { }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }

            update(null, false);
            try { await Task.Delay(1500, cancellation); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
        }
    }

    private static async Task ObserveAsync(string id, Action<EndpointState?, bool> update, CancellationToken cancellation)
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(EnumeratorType)!;
        IMMDevice? device = null;
        object? instance = null;
        try
        {
            Verify(enumerator.GetDevice(id, out device));
            Verify(device.Activate(in EndpointVolumeId, ClsCtxAll, IntPtr.Zero, out instance));
            var volume = (IAudioEndpointVolume)instance;
            var callback = new VolumeObserver(id, update);
            Verify(volume.RegisterControlChangeNotify(callback));
            try
            {
                update(ReadState(volume, id), false);
                while (true)
                {
                    await Task.Delay(1500, cancellation);
                    Verify(device.GetState(out uint state));
                    if (state != Active)
                        break;
                }
            }
            finally { _ = volume.UnregisterControlChangeNotify(callback); }
        }
        finally
        {
            if (instance is not null)
                Marshal.ReleaseComObject(instance);
            if (device is not null)
                Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VolumeNotification
    {
        internal Guid EventContext;
        internal int Muted;
        internal float Scalar;
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class VolumeObserver(string id, Action<EndpointState?, bool> update) : IEndpointVolumeObserver
    {
        public int OnNotify(IntPtr data)
        {
            if (data == IntPtr.Zero)
                return unchecked((int)0x80070057);
            try
            {
                var change = Marshal.PtrToStructure<VolumeNotification>(data);
                if (float.IsFinite(change.Scalar) && change.Scalar is >= 0 and <= 1)
                    update(new(id, change.Scalar, change.Muted != 0), change.EventContext != OwnEventContext);
                return 0;
            }
            catch (Exception error) { return Marshal.GetHRForException(error); }
        }
    }

    private static EndpointState? Find(string model, AudioFlow flow)
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(EnumeratorType)!;
        try
        {
            Verify(enumerator.EnumAudioEndpoints(flow, Active, out var devices));
            try
            {
                Verify(devices.GetCount(out uint count));
                EndpointState? selected = null;
                for (uint index = 0; index < count; index++)
                {
                    Verify(devices.Item(index, out var device));
                    try
                    {
                        if (!Matches(NameOf(device), model))
                            continue;
                        if (selected is not null)
                            throw new IOException(T($"Znaleziono kilka aktywnych urządzeń „{model}” tego samego typu.", $"Multiple active {model} devices of the same type were found."));
                        Verify(device.GetId(out string id));
                        selected = WithVolume(device, volume => ReadState(volume, id));
                    }
                    finally { Marshal.ReleaseComObject(device); }
                }
                return selected;
            }
            finally { Marshal.ReleaseComObject(devices); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    private static string? NameOf(IMMDevice device)
    {
        Verify(device.OpenPropertyStore(0, out var store));
        try
        {
            Verify(store.GetValue(in FriendlyName, out var value));
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null; }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    private static T WithVolume<T>(IMMDevice device, Func<IAudioEndpointVolume, T> action)
    {
        Verify(device.Activate(in EndpointVolumeId, ClsCtxAll, IntPtr.Zero, out var volume));
        try { return action((IAudioEndpointVolume)volume); }
        finally { Marshal.ReleaseComObject(volume); }
    }

    private static EndpointState ReadState(IAudioEndpointVolume volume, string id)
    {
        Verify(volume.GetMasterVolumeLevelScalar(out float scalar));
        Verify(volume.GetMute(out int muted));
        return new(id, scalar, muted != 0);
    }

    private static void Verify(int result) => Marshal.ThrowExceptionForHR(result);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Format, uint Property);

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal IntPtr Pointer;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("a95664d2-9614-4f35-a746-de8db63617e6")]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(AudioFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(AudioFlow dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0bd7a1be-7a1a-44db-8397-cc5392387b5e")]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("d666063f-1587-4e43-81f1-b948e807363f")]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid id, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey property);
        [PreserveSig] int GetValue(in PropertyKey property, out PropVariant value);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5cdf2c82-841e-4546-9722-0cf74078229a")]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IEndpointVolumeObserver callback);
        [PreserveSig] int UnregisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IEndpointVolumeObserver callback);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, IntPtr eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float scalar, in Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float scalar);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, IntPtr eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float scalar, IntPtr eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float scalar);
        [PreserveSig] int SetMute(int muted, in Guid eventContext);
        [PreserveSig] int GetMute(out int muted);
    }
}

[ComVisible(true), Guid("657804fa-d6ad-4496-8a60-352752af4f89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEndpointVolumeObserver
{
    [PreserveSig]
    int OnNotify(IntPtr data);
}
