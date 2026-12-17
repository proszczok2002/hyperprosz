using System.ComponentModel;

namespace HyperProsz;

internal enum QuadPolarPattern : byte
{
    Cardioid,
    Omnidirectional,
    Stereo,
    Bidirectional
}

internal sealed record QuadSettings(QuadPolarPattern? Pattern = null, bool? Muted = null, int? Gain = null,
    bool? HighPass = null)
{
    public bool Present { get; init; }
}

internal static class QuadCastController
{
    private const byte Marker = 0x77;
    private const byte SetPattern = 0x05;
    private const byte SetMute = 0x06;
    private const byte SetHighPass = 0x07;
    private const byte GetPattern = 0x85;
    private const byte GetMute = 0x86;
    private const byte GetHighPass = 0x87;
    private const byte GetGain = 0x88;
    private const int PacketLength = 64;
    private static readonly SemaphoreSlim transaction = new(1);

    public static string Label(QuadPolarPattern pattern) => pattern switch
    {
        QuadPolarPattern.Cardioid => T("Kardioidalna", "Cardioid"),
        QuadPolarPattern.Omnidirectional => T("Dookólna", "Omnidirectional"),
        QuadPolarPattern.Stereo => "Stereo",
        QuadPolarPattern.Bidirectional => T("Dwukierunkowa", "Bidirectional"),
        _ => throw new ArgumentOutOfRangeException(nameof(pattern))
    };

    public static async Task<QuadSettings> ReadAsync(CancellationToken cancellation)
    {
        await transaction.WaitAsync(cancellation);
        try
        {
            var controller = Find();
            if (controller is null)
                return new();
            using var stream = controller.Open(FileAccess.ReadWrite);
            return await ReadAsync(stream, cancellation);
        }
        finally { transaction.Release(); }
    }

    public static Task<QuadSettings> ChangeAsync(QuadPolarPattern? pattern, bool? muted,
        CancellationToken cancellation, bool? highPass = null) => ChangeAsync(pattern, muted, highPass, null, cancellation);

    internal static Task<QuadSettings> ToggleMuteAsync(CancellationToken cancellation) =>
        ChangeAsync(null, null, null, HardwareSignal.QuadCastTouchMute, cancellation);

    internal static Task<QuadSettings> CyclePatternAsync(CancellationToken cancellation) =>
        ChangeAsync(null, null, null, HardwareSignal.QuadCastPattern, cancellation);

    internal static QuadPolarPattern NextPattern(QuadPolarPattern current) => current == QuadPolarPattern.Bidirectional
        ? QuadPolarPattern.Cardioid : current + 1;

    private static async Task<QuadSettings> ChangeAsync(QuadPolarPattern? pattern, bool? muted, bool? highPass,
        HardwareSignal? shortcut, CancellationToken cancellation)
    {
        if (pattern is not null and not (>= QuadPolarPattern.Cardioid and <= QuadPolarPattern.Bidirectional))
            throw new ArgumentOutOfRangeException(nameof(pattern));

        await transaction.WaitAsync(cancellation);
        try
        {
            var controller = Find() ?? throw new IOException(T("Podłącz kontroler USB QuadCast 2.", "Connect the QuadCast 2 USB microphone."));
            using var stream = controller.Open(FileAccess.ReadWrite);
            if (shortcut == HardwareSignal.QuadCastPattern)
            {
                byte? before = await QueryAsync(stream, GetPattern, cancellation);
                if (before is not <= (byte)QuadPolarPattern.Bidirectional)
                    throw new IOException(T("Nie można odczytać charakterystyki QuadCast 2.", "The QuadCast 2 polar pattern could not be read."));
                pattern = NextPattern((QuadPolarPattern)before.Value);
            }
            if (shortcut == HardwareSignal.QuadCastTouchMute)
            {
                bool before = CloudProtocol.Flag(await QueryAsync(stream, GetMute, cancellation)) ?? throw new IOException(
                    T("Nie można odczytać wyciszenia QuadCast 2.", "The QuadCast 2 mute state could not be read."));
                muted = !before;
            }
            if (highPass is not null && CloudProtocol.Flag(await QueryAsync(stream, GetHighPass, cancellation)) is null)
                throw new IOException(T("QuadCast 2 nie potwierdził odczytu filtra.", "The QuadCast 2 did not confirm the filter readout."));
            if (pattern is { } selected)
                await SendAsync(stream, SetPattern, (byte)selected, cancellation);
            if (muted is { } value)
                await SendAsync(stream, SetMute, value ? (byte)1 : (byte)0, cancellation);
            if (highPass is { } enabled)
                await SendAsync(stream, SetHighPass, enabled ? (byte)1 : (byte)0, cancellation);

            await Task.Delay(55, cancellation);
            var state = await ReadAsync(stream, cancellation);
            if ((pattern is not null && state.Pattern != pattern) || (muted is not null && state.Muted != muted) ||
                (highPass is not null && state.HighPass != highPass))
                throw new IOException(T("QuadCast 2 nie potwierdził ustawień. Odczytaj stan ponownie.", "QuadCast 2 did not confirm the settings. Refresh device status."));
            return state;
        }
        finally { transaction.Release(); }
    }

    public static async Task ListenAsync(Action<QuadSettings, bool> update, CancellationToken cancellation)
    {
        QuadSettings? last = null;
        while (!cancellation.IsCancellationRequested)
        {
            QuadSettings current;
            try { current = await ReadAsync(cancellation); }
            catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException)
            {
                current = new();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }

            if (current != last)
            {
                update(current, last is { Pattern: not null } or { Muted: not null });
                last = current;
            }
            try { await Task.Delay(800, cancellation); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
        }
    }

    private static HidCollection? Find() => QuadCast.FindMicrophone();

    private static async Task<QuadSettings> ReadAsync(FileStream stream, CancellationToken cancellation)
    {
        byte? pattern = await QueryAsync(stream, GetPattern, cancellation);
        byte? muted = await QueryAsync(stream, GetMute, cancellation);
        byte? gain = await QueryAsync(stream, GetGain, cancellation);
        byte? highPass = null;
        try { highPass = await QueryAsync(stream, GetHighPass, cancellation); }
        catch (IOException error) when (error.HResult == unchecked((int)0x8007001f)) { }
        return new(pattern is <= 3 ? (QuadPolarPattern?)pattern.Value : null, CloudProtocol.Flag(muted),
            gain is <= 100 ? gain : null, CloudProtocol.Flag(highPass)) { Present = true };
    }

    internal static byte? ReadValue(ReadOnlySpan<byte> report, byte command)
    {
        if (report.Length > 0 && report[0] == 0)
            report = report[1..];
        return report.Length >= 3 && report[0] == Marker && report[1] == command ? report[2] : null;
    }

    private static async Task<byte?> QueryAsync(FileStream stream, byte command, CancellationToken cancellation)
    {
        await SendAsync(stream, command, 0, cancellation);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(450);
        var buffer = new byte[PacketLength];
        try
        {
            while (true)
            {
                int count = await stream.ReadAsync(buffer, timeout.Token);
                if (count == 0)
                    break;
                if (ReadValue(buffer.AsSpan(0, count), command) is byte value)
                    return value;
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
        return null;
    }

    private static async Task SendAsync(FileStream stream, byte command, byte value, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(650);
        var report = new byte[PacketLength];
        report[0] = Marker;
        report[1] = command;
        report[2] = value;
        try { await stream.WriteAsync(report, timeout.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new IOException(T("QuadCast 2 nie przyjął polecenia w przewidzianym czasie.", "The QuadCast 2 command timed out."));
        }
    }
}
