using System.Buffers.Binary;

namespace HyperProsz;

internal enum CloudRead : byte
{
    Link = 0x02,
    MicrophoneMute = 0x04,
    Battery = 0x06,
    VoicePrompts = 0x14,
    Sidetone = 0x16,
    Charging = 0x48,
    AutoOff = 0x4b
}

internal enum CloudSwitch : byte
{
    MicrophoneMute = 0x01,
    VoicePrompts = 0x0b,
    Sidetone = 0x0d
}

internal static class CloudProtocol
{
    public const int ReportLength = 64;
    public const int BandCount = 10;
    public const decimal MaxGain = 8m;
    public static ReadOnlySpan<int> Frequencies => [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    public static byte[] Read(CloudRead command) => Report(1, (byte)command);

    public static byte[] Set(CloudSwitch setting, bool value)
    {
        _ = Readback(setting);
        var report = Report(0, (byte)setting);
        report[6] = value ? (byte)1 : (byte)0;
        return report;
    }

    public static CloudRead Readback(CloudSwitch setting) => setting switch
    {
        CloudSwitch.MicrophoneMute => CloudRead.MicrophoneMute,
        CloudSwitch.VoicePrompts => CloudRead.VoicePrompts,
        CloudSwitch.Sidetone => CloudRead.Sidetone,
        _ => throw new ArgumentOutOfRangeException(nameof(setting))
    };

    public static byte[] AutoOff(int seconds)
    {
        if (seconds is not (0 or 600 or 1200 or 1800))
            throw new ArgumentOutOfRangeException(nameof(seconds));
        var report = Report(0, 0x4a);
        BinaryPrimitives.WriteUInt16BigEndian(report.AsSpan(6), (ushort)seconds);
        return report;
    }

    public static byte[][] Equalizer(ReadOnlySpan<decimal> gains)
    {
        if (gains.Length != BandCount)
            throw new ArgumentException(T("Korektor wymaga dziesięciu pasm.", "The equalizer requires ten bands."), nameof(gains));
        var bands = new byte[BandCount][];
        for (int index = 0; index < BandCount; index++)
        {
            decimal gain = gains[index];
            if (gain < -MaxGain || gain > MaxGain)
                throw new ArgumentOutOfRangeException(nameof(gains), T("Wzmocnienie musi mieścić się między −8 a 8 dB.", "Gain must be between −8 and 8 dB."));

            var report = Report(0, 0x5f);
            report[6] = (byte)index;
            BinaryPrimitives.WriteInt16BigEndian(report.AsSpan(7), (short)decimal.Round(gain * 100));
            report[9] = index == BandCount - 1 ? (byte)1 : (byte)0;
            bands[index] = report;
        }
        return bands;
    }

    public static HardwareUpdate? ParseEvent(ReadOnlySpan<byte> report)
    {
        if (report.Length < 6 || report[0] != 0x0d || report[1] != 2 || report[2] != 3 || report[3] != 0)
            return null;

        byte value = report[5];
        return report[4] switch
        {
            3 when value <= 1 => new(HardwareSignal.HeadsetMicrophone, value),
            5 when value <= 1 => new(HardwareSignal.HeadsetSidetone, value),
            10 when value <= 2 => new(HardwareSignal.HeadsetCharging, value),
            12 when value <= 1 => new(HardwareSignal.HeadsetLink, value),
            _ => null
        };
    }

    public static bool IsReply(ReadOnlySpan<byte> report, CloudRead expected) =>
        report.Length >= 7 && report[0] == 0x0c && report[1] == 2 && report[2] == 3
        && report[3] == 1 && report[4] == 0 && report[5] == (byte)expected;

    public static int? Battery(int? value) => value is >= 0 and <= 100 ? value : null;

    public static bool? Flag(int? value) => value switch { 0 => false, 1 => true, _ => null };

    public static int? Seconds(ReadOnlySpan<byte> report) =>
        report.Length >= 8 && report[6] != 0xff
            ? BinaryPrimitives.ReadUInt16BigEndian(report[6..])
            : null;

    private static byte[] Report(byte mode, byte command)
    {
        var report = new byte[ReportLength];
        report[0] = 0x0c;
        report[1] = 2;
        report[2] = 3;
        report[3] = mode;
        report[5] = command;
        return report;
    }
}
