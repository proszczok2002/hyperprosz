namespace HyperProsz;

internal sealed partial class MainForm
{
    private readonly CheckBox quadLights = new()
    {
        Text = T("Wyłącz po&dświetlenie QuadCast 2", "Turn off QuadCast 2 &lighting"),
        AccessibleName = T("Wyłącz podświetlenie QuadCast 2", "Turn off QuadCast 2 lighting"),
        AccessibleDescription = T("Opcja obowiązuje, gdy hyperprosz działa, także w zasobniku.",
            "Applies while hyperprosz is running, including in the notification area."),
        AutoSize = true
    };
    private readonly TextBox quadLightStatus = Readout(T("Stan sterowania podświetleniem", "Lighting control status"), 54);
    private readonly CheckBox quadMonitor = new()
    {
        Text = T("Włącz o&dsłuch przez domyślne wyjście Windows", "Enable &monitoring through the default Windows output"),
        AccessibleName = T("Włącz odsłuch przez domyślne wyjście Windows", "Enable monitoring through the default Windows output"),
        AccessibleDescription = T("Odsłuch działa w tej sesji hyperprosz i ma własny poziom głośności.",
            "Monitoring stays active for this hyperprosz session and has its own volume."),
        AutoSize = true
    };
    private readonly Button applyQuadFilter = Push(T("Zastosuj &filtr", "Apply f&ilter"));
    private readonly NumericUpDown quadMonitorLevel = new() { Minimum = 0, Maximum = 100, Value = 25, Increment = 5 };
    private float monitoringLevel = 0.25f;
    private CancellationTokenSource? lightingRequest;
    private CancellationTokenSource? monitorRequest;

    private void BuildQuadPanel(TableLayoutPanel page, TableLayoutPanel soundPage)
    {
        var lights = Group(page, T("Podświetlenie", "Lighting"));
        quadLights.Checked = settings.QuadCastLightsOff;
        SetLightStatus(null);
        Add(lights, quadLights);
        Add(lights, quadLightStatus);
        quadLights.Click += (_, _) =>
        {
            try
            {
                SaveSettings(settings with { QuadCastLightsOff = quadLights.Checked });
                UpdateQuadLighting();
            }
            catch (Exception error) when (SettingsError(error))
            {
                quadLights.Checked = settings.QuadCastLightsOff;
                Report(T($"Nie udało się zapisać ustawienia podświetlenia. {error.Message}",
                    $"Could not save the lighting setting. {error.Message}"), error: true);
            }
        };

        var filter = Group(soundPage, T("Brzmienie mikrofonu", "Microphone tone"));
        quadHighPass.AccessibleDescription = T("Odcina najniższe częstotliwości w samym mikrofonie.",
            "Reduces the lowest frequencies on the microphone itself.");
        Add(filter, quadHighPass);
        quadHighPass.Edited += () => QueueLiveChange(HardwareSignal.QuadCastHighPass, () => ApplyQuadAsync(HardwareSignal.QuadCastHighPass));
        Add(filter, applyQuadFilter);
        applyQuadFilter.Click += async (_, _) => await ApplyQuadAsync(HardwareSignal.QuadCastHighPass);

        var monitor = Group(soundPage, T("Odsłuch mikrofonu", "Microphone monitoring"));
        quadMonitor.Enabled = startHardware;
        Add(monitor, quadMonitor);
        quadMonitor.Click += async (_, _) => await ChangeQuadMonitoringAsync();
        AddField(monitor, T("Poziom odsłu&chu (%)", "Monitorin&g level (%)"), quadMonitorLevel);
        quadMonitorLevel.ValueChanged += (_, _) => Volatile.Write(ref monitoringLevel, (float)quadMonitorLevel.Value / 100f);
    }

    private void UpdateQuadLighting()
    {
        var previous = lightingRequest;
        lightingRequest = null;
        previous?.Cancel();
        SetLightStatus(null);
        if (!startHardware || !settings.QuadCastLightsOff)
            return;

        var request = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        lightingRequest = request;
        _ = HoldQuadLightsOffAsync(request);
    }

    private async Task HoldQuadLightsOffAsync(CancellationTokenSource request)
    {
        var cancellation = request.Token;
        try
        {
            await Task.Run(() => QuadCastLighting.KeepOffAsync(active => Post(() =>
            {
                if (lightingRequest == request)
                    SetLightStatus(active);
            }, cancellation), cancellation));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally { request.Dispose(); }
    }

    private void SetLightStatus(bool? active)
    {
        quadLightStatus.Text = !settings.QuadCastLightsOff
            ? T("Sterowanie podświetleniem przez mikrofon.", "The microphone controls its own lighting.")
            : active == true
                ? T("Wysyłam wygaszenie do kontrolera.", "The lighting controller is receiving the off command.")
                : T("Oczekuję na kontroler podświetlenia.", "Waiting for the lighting controller.");
    }

    private async Task ChangeQuadMonitoringAsync()
    {
        if (monitorRequest is { } running)
        {
            quadMonitor.Enabled = false;
            running.Cancel();
            return;
        }

        using var request = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        monitorRequest = request;
        var cancellation = request.Token;
        try
        {
            await Task.Run(() => WindowsAudio.MonitorQuadCast(() => Volatile.Read(ref monitoringLevel), () => Post(() =>
                Report(T("Odsłuch mikrofonu włączony.", "Microphone monitoring on.")), cancellation), cancellation));
            if (!monitoringDisposed)
                Report(T("Odsłuch mikrofonu wyłączony.", "Microphone monitoring off."));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (DeviceError(error))
        {
            if (!monitoringDisposed)
                Report(T($"Odsłuch jest niedostępny. {error.Message}", $"Monitoring is unavailable. {error.Message}"), error: true);
        }
        finally
        {
            monitorRequest = null;
            if (!monitoringDisposed)
            {
                quadMonitor.Checked = false;
                quadMonitor.Enabled = true;
            }
        }
    }
}
