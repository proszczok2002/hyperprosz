namespace HyperProsz;

internal static class QuadCast
{
    internal static HidCollection? FindMicrophone()
    {
        var matches = HidDevices.Find(0x07b4).Where(item =>
            item.UsagePage == 0xffc0 && item.Usage == 1 && item.InputLength == 64 && item.OutputLength == 64).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    internal static bool? ParseMute(ReadOnlySpan<byte> report) =>
        report.Length >= 3 && report[0] == 0x77 && report[1] == 0x06
            ? CloudProtocol.Flag(report[2])
            : null;

    internal static HardwareUpdate? ParseEvent(ReadOnlySpan<byte> report)
    {
        if (ParseMute(report) is bool muted)
            return new(HardwareSignal.QuadCastTouchMute, muted ? 1 : 0);

        byte? pattern = QuadCastController.ReadValue(report, 0x05);
        return pattern is <= 3 ? new(HardwareSignal.QuadCastPattern, pattern.Value) : null;
    }

    public static Task ListenAsync(Action<HardwareUpdate> update, CancellationToken cancellation) =>
        HidDevices.ListenAsync(FindMicrophone, report =>
        {
            if (ParseEvent(report.Span) is { } change)
                update(change);
        }, () => { }, cancellation);
}
