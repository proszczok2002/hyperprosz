using System.Runtime.InteropServices;

namespace HyperProsz;

internal static partial class WindowsAudio
{
    private const uint ConvertPcm = 0x80000000;
    private const uint HighQualityResampling = 0x08000000;
    private const uint SilentBuffer = 0x02;
    private const int Channels = 2;
    private const int SampleRate = 48000;

    internal static long MonitorQuadCast(Func<float> volume, Action started, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();

        var endpoint = Find(QuadCastName, AudioFlow.Capture) ?? throw new IOException(
            T("Podłącz mikrofon QuadCast 2 przed włączeniem odsłuchu.", "Connect the QuadCast 2 before enabling monitoring."));
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(EnumeratorType)!;
        IMMDevice? microphone = null;
        IMMDevice? playback = null;
        IAudioClient? captureClient = null;
        IAudioClient? renderClient = null;
        object? captureService = null;
        object? renderService = null;
        bool capturing = false;
        bool rendering = false;

        try
        {
            Verify(enumerator.GetDevice(endpoint.Id, out microphone));
            Verify(enumerator.GetDefaultAudioEndpoint(AudioFlow.Playback, 1, out playback));
            captureClient = CreateMonitorClient(microphone);
            renderClient = CreateMonitorClient(playback);
            var captureId = typeof(IAudioCaptureClient).GUID;
            var renderId = typeof(IAudioRenderClient).GUID;
            Verify(captureClient.GetService(in captureId, out captureService));
            Verify(renderClient.GetService(in renderId, out renderService));
            var capture = (IAudioCaptureClient)captureService;
            var render = (IAudioRenderClient)renderService;
            Verify(renderClient.GetBufferSize(out uint capacity));

            uint initial = Math.Min(capacity, SampleRate / 50u);
            Verify(render.GetBuffer(initial, out _));
            Verify(render.ReleaseBuffer(initial, SilentBuffer));
            cancellation.ThrowIfCancellationRequested();
            Verify(renderClient.Start());
            rendering = true;
            Verify(captureClient.Start());
            capturing = true;
            started();

            var samples = new short[checked((int)capacity * Channels)];
            long captured = 0;
            while (!cancellation.IsCancellationRequested)
            {
                Verify(capture.GetNextPacketSize(out uint pending));
                while (pending != 0 && !cancellation.IsCancellationRequested)
                {
                    Verify(capture.GetBuffer(out nint input, out uint count, out uint flags, out _, out _));
                    try
                    {
                        captured += count;
                        Verify(renderClient.GetCurrentPadding(out uint padding));
                        uint frames = padding < capacity ? Math.Min(count, capacity - padding) : 0;
                        if (frames != 0)
                            PlayFrames(render, samples, input, frames, flags, volume());
                    }
                    finally { Verify(capture.ReleaseBuffer(count)); }
                    Verify(capture.GetNextPacketSize(out pending));
                }
                cancellation.WaitHandle.WaitOne(8);
            }
            return captured;
        }
        finally
        {
            if (capturing) _ = captureClient!.Stop();
            if (rendering) _ = renderClient!.Stop();
            Release(captureService);
            Release(renderService);
            Release(captureClient);
            Release(renderClient);
            Release(microphone);
            Release(playback);
            Release(enumerator);
        }
    }

    private static IAudioClient CreateMonitorClient(IMMDevice device)
    {
        var id = typeof(IAudioClient).GUID;
        Verify(device.Activate(in id, ClsCtxAll, IntPtr.Zero, out object instance));
        var client = (IAudioClient)instance;
        try
        {
            var format = new WaveFormat
            {
                FormatTag = 1, Channels = Channels, SamplesPerSecond = SampleRate,
                BitsPerSample = 16, BlockAlign = Channels * sizeof(short),
                AverageBytesPerSecond = SampleRate * Channels * sizeof(short)
            };
            Verify(client.Initialize(0, ConvertPcm | HighQualityResampling, 800_000, 0, in format, 0));
            return client;
        }
        catch
        {
            Release(instance);
            throw;
        }
    }

    private static void PlayFrames(IAudioRenderClient render, short[] samples, nint input, uint frames, uint flags, float level)
    {
        Verify(render.GetBuffer(frames, out nint output));
        bool written = false;
        try
        {
            if (input != 0 && (flags & SilentBuffer) == 0 && level > 0)
            {
                int count = checked((int)frames * Channels);
                Marshal.Copy(input, samples, 0, count);
                for (int index = 0; index < count; index++)
                    samples[index] = (short)(samples[index] * level);
                Marshal.Copy(samples, 0, output, count);
                written = true;
            }
        }
        finally { Verify(render.ReleaseBuffer(frames, written ? 0u : SilentBuffer)); }
    }

    private static void Release(object? instance)
    {
        if (instance is not null)
            Marshal.ReleaseComObject(instance);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        internal ushort FormatTag, Channels;
        internal uint SamplesPerSecond, AverageBytesPerSecond;
        internal ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [ComImport, Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long duration, long periodicity, in WaveFormat format, nint session);
        [PreserveSig] int GetBufferSize(out uint count);
        void _VtblGap1_1();
        [PreserveSig] int GetCurrentPadding(out uint count);
        void _VtblGap2_3();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        void _VtblGap3_2();
        [PreserveSig] int GetService(in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("c8adbd64-e71e-48a0-a4de-185c395cd317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong position, out ulong timestamp);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("f294acfc-3146-4483-a7bf-addca7c260e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint frames, out nint data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }
}
