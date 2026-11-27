namespace HyperProsz;

internal sealed record CloudState(
    ushort? Receiver = null,
    bool? Linked = null,
    int? Battery = null,
    int? Charging = null,
    bool? MicrophoneMuted = null,
    bool? Sidetone = null,
    bool? VoicePrompts = null,
    int? AutoOff = null);

internal sealed class CloudHeadset : IDisposable
{
    private readonly HidCollection collection;
    private readonly FileStream stream;

    private CloudHeadset(HidCollection collection)
    {
        this.collection = collection;
        stream = collection.Open(FileAccess.ReadWrite);
    }

    internal static HidCollection? FindReceiver()
    {
        var candidates = HidDevices.Find(0x06be, 0x02cc).Where(item =>
            item.UsagePage == 0x01c0 && item.Usage == 1 && item.InputLength >= CloudProtocol.ReportLength
            && item.OutputLength == CloudProtocol.ReportLength).ToArray();

        return candidates.Length switch
        {
            0 => null,
            1 => candidates[0],
            _ => throw new IOException(T("Podłącz jeden odbiornik Cloud III S Wireless i ponów próbę.", "Connect one Cloud III S Wireless receiver and try again."))
        };
    }

    public static Task ListenAsync(Action<HardwareUpdate> update, CancellationToken cancellation) =>
        HidDevices.ListenAsync(FindReceiver, report =>
        {
            if (CloudProtocol.ParseEvent(report.Span) is { } change)
                update(change);
        }, () =>
        {
            update(new(HardwareSignal.HeadsetMicrophone, null));
            update(new(HardwareSignal.HeadsetSidetone, null));
            update(new(HardwareSignal.HeadsetCharging, null));
            update(new(HardwareSignal.HeadsetLink, null));
        }, cancellation);

    public static async Task<CloudState> ReadAsync(CancellationToken cancellation)
    {
        var receiver = FindReceiver();
        if (receiver is null)
            return new();

        using var headset = new CloudHeadset(receiver);
        int? link = await headset.ReadByteAsync(CloudRead.Link, cancellation);
        if (link is not (null or 2))
            return new(Receiver: receiver.ProductId, Linked: false);

        int? battery = CloudProtocol.Battery(await headset.ReadByteAsync(CloudRead.Battery, cancellation));
        if (link is null && battery is null)
            return new(Receiver: receiver.ProductId);

        int? charging = await headset.ReadByteAsync(CloudRead.Charging, cancellation);
        bool? muted = CloudProtocol.Flag(await headset.ReadByteAsync(CloudRead.MicrophoneMute, cancellation));
        bool? sidetone = CloudProtocol.Flag(await headset.ReadByteAsync(CloudRead.Sidetone, cancellation));
        bool? prompts = CloudProtocol.Flag(await headset.ReadByteAsync(CloudRead.VoicePrompts, cancellation));
        int? timer = await headset.ReadTimerAsync(cancellation);
        return new(receiver.ProductId, true, battery, charging is >= 0 and <= 2 ? charging : null,
            muted, sidetone, prompts, timer);
    }

    public static async Task SetSwitchAsync(CloudSwitch setting, bool value, CancellationToken cancellation)
    {
        byte[] report = CloudProtocol.Set(setting, value);
        using var headset = await ConnectAsync(cancellation);
        await headset.SendAsync(report, cancellation);
        var readback = CloudProtocol.Readback(setting);
        await headset.VerifyAsync(async () =>
            CloudProtocol.Flag(await headset.ReadByteAsync(readback, cancellation)) == value, cancellation);
    }

    public static async Task SetAutoOffAsync(int seconds, CancellationToken cancellation)
    {
        byte[] report = CloudProtocol.AutoOff(seconds);
        using var headset = await ConnectAsync(cancellation);
        await headset.SendAsync(report, cancellation);
        await headset.VerifyAsync(async () => await headset.ReadTimerAsync(cancellation) == seconds, cancellation);
    }

    public static async Task ApplyEqualizerAsync(decimal[] gains, CancellationToken cancellation)
    {
        byte[][] reports = CloudProtocol.Equalizer(gains);
        using var headset = await ConnectAsync(cancellation);
        int sent = 0;
        try
        {
            foreach (byte[] report in reports)
            {
                await headset.SendAsync(report, cancellation);
                sent++;
                await Task.Delay(15, cancellation);
            }
        }
        catch (Exception error) when (sent > 0 && error is IOException or OperationCanceledException)
        {
            throw new IOException(T($"Wysłano {sent} z {reports.Length} pasm. Zastosuj cały profil ponownie.", $"Sent {sent} of {reports.Length} bands. Apply the full profile again."), error);
        }
    }

    internal static string? WindowsInputUnmuteProblem(CloudState state) => state switch
    {
        { MicrophoneMuted: true } =>
            T("Mikrofon jest wyciszony sprzętowo. Odcisz go w sekcji Ustawienia w słuchawkach.", "The microphone is muted on the headset. Unmute it in Headset settings."),
        { Receiver: not null, MicrophoneMuted: null } =>
            T("Odczyt sprzętowego wyciszenia jest niedostępny. Połącz słuchawki i odśwież stan klawiszem F5.", "Hardware mute status is unavailable. Connect the headset and press F5 to refresh."),
        _ => null
    };

    private static async Task<CloudHeadset> ConnectAsync(CancellationToken cancellation)
    {
        var receiver = FindReceiver() ?? throw new IOException(T("Podłącz odbiornik USB Cloud III S Wireless.", "Connect the Cloud III S Wireless USB receiver."));
        var headset = new CloudHeadset(receiver);
        try
        {
            int? link = await headset.ReadByteAsync(CloudRead.Link, cancellation);
            if (link != 2 && (link is not null ||
                CloudProtocol.Battery(await headset.ReadByteAsync(CloudRead.Battery, cancellation)) is null))
                throw new IOException(T("Włącz słuchawki i ustaw przełącznik w tryb odbiornika USB (2,4 GHz).", "Turn on the headset and switch to USB receiver mode (2.4 GHz)."));
            return headset;
        }
        catch
        {
            headset.Dispose();
            throw;
        }
    }

    private async Task VerifyAsync(Func<Task<bool>> matches, CancellationToken cancellation)
    {
        await Task.Delay(70, cancellation);
        if (!await matches())
        {
            await Task.Delay(130, cancellation);
            if (!await matches())
                throw new IOException(T("Słuchawki nie potwierdziły ustawienia. Odśwież stan przed ponowną próbą.", "The headset did not confirm the setting. Refresh device status before trying again."));
        }
    }

    private async Task<int?> ReadByteAsync(CloudRead command, CancellationToken cancellation)
    {
        var response = await QueryAsync(command, cancellation);
        return response is not null && response[6] != 0xff ? response[6] : null;
    }

    private async Task<int?> ReadTimerAsync(CancellationToken cancellation)
    {
        var response = await QueryAsync(CloudRead.AutoOff, cancellation);
        return response is null ? null : CloudProtocol.Seconds(response);
    }

    private async Task<byte[]?> QueryAsync(CloudRead command, CancellationToken cancellation)
    {
        await SendAsync(CloudProtocol.Read(command), cancellation);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(500);
        var input = new byte[collection.InputLength];
        try
        {
            while (true)
            {
                int count = await stream.ReadAsync(input, timeout.Token);
                if (count == 0)
                    throw new IOException(T("Odbiornik USB przestał odpowiadać.", "The USB receiver stopped responding."));
                if (CloudProtocol.IsReply(input.AsSpan(0, count), command))
                    return input.AsSpan(0, count).ToArray();
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return null; }
    }

    private async Task SendAsync(byte[] report, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(700);
        try { await stream.WriteAsync(report, timeout.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new IOException(T("Upłynął czas oczekiwania na zapis do odbiornika USB.", "Writing to the USB receiver timed out."));
        }
    }

    public void Dispose() => stream.Dispose();
}
