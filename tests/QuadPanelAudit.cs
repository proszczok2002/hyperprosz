using HyperProsz;

internal static class QuadPanelAudit
{
    internal static async Task CheckHardwareAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var before = await QuadCastController.ReadAsync(timeout.Token);
        bool filter = before.HighPass ?? throw new IOException("QuadCast 2 did not return a high-pass filter value.");
        Console.WriteLine($"Odczyt przed próbą: {before}.");
        try
        {
            var changed = await QuadCastController.ChangeAsync(null, null, timeout.Token, highPass: !filter);
            Require(changed.HighPass == !filter && changed.Muted == before.Muted && changed.Pattern == before.Pattern,
                "The changed filter must be read back without changing mute or polar pattern.");
            Console.WriteLine($"OK  Filtr górnoprzepustowy przyjął wartość {!filter} i potwierdził ją przez USB.");
        }
        finally
        {
            using var restore = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Require((await QuadCastController.ChangeAsync(null, null, restore.Token, highPass: filter)).HighPass == filter,
                "Could not restore the original filter.");
        }
        Console.WriteLine($"OK  Przywrócono filtr {filter}.");

        if (before.Muted == false)
        {
            var windowsState = WindowsAudio.Read(WindowsAudio.QuadCastName).Capture;
            try
            {
                var muted = await QuadCastController.ToggleMuteAsync(timeout.Token);
                Require(muted == (before with { Muted = true }), "The shortcut must toggle hardware mute alone.");
                Require(WindowsAudio.Read(WindowsAudio.QuadCastName).Capture == windowsState, "Windows input settings changed.");
                var unmuted = await QuadCastController.ToggleMuteAsync(timeout.Token);
                Require(unmuted == before, "The second press must restore the hardware mute state.");
                Require(WindowsAudio.Read(WindowsAudio.QuadCastName).Capture == windowsState, "Windows input settings changed.");
                Console.WriteLine("OK  Dwa przełączenia skrótu zmieniły wyłącznie stan sprzętowy. Poziom i wyciszenie wejścia w Windows zachowane.");
            }
            finally
            {
                using var restore = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var current = await QuadCastController.ReadAsync(restore.Token);
                if (current.Muted != before.Muted)
                    _ = await QuadCastController.ChangeAsync(null, before.Muted, restore.Token);
            }
        }
        else
        {
            Console.WriteLine("Pominięto zmianę wyciszenia. Mikrofon był już wyciszony lub nie zwrócił stanu.");
        }

        var controller = QuadCastLighting.FindController() ?? throw new IOException("No QuadCast 2 lighting controller.");
        using var light = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var keepOff = QuadCastLighting.KeepOffAsync(ok => ready.TrySetResult(ok), light.Token);
        try
        {
            Require(await ready.Task.WaitAsync(TimeSpan.FromSeconds(3), timeout.Token), "The controller rejected the LED packets.");
            await Task.Delay(450, timeout.Token);
            var current = await QuadCastController.ReadAsync(timeout.Token);
            Require(current == before, "The LED commands changed the microphone controls.");
            Console.WriteLine($"OK  Kontroler LED {controller.ProductId:X4} przyjął raporty wygaszenia. Stan audio pozostawał taki sam.");
        }
        finally
        {
            light.Cancel();
            try { await keepOff; }
            catch (OperationCanceledException) when (light.IsCancellationRequested) { }
        }
        Console.WriteLine("OK  Zakończono wysyłanie raportów LED. Nie zapisano ustawień na stałe.");

        using var monitor = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        monitor.CancelAfter(TimeSpan.FromSeconds(4));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var capture = Task.Run(() => WindowsAudio.MonitorQuadCast(() => 0, () => started.TrySetResult(), monitor.Token));
        try
        {
            await Task.WhenAny(started.Task, capture).WaitAsync(timeout.Token);
            if (capture.IsFaulted)
                await capture;
            await started.Task.WaitAsync(timeout.Token);
            await Task.Delay(400, timeout.Token);
        }
        finally { monitor.Cancel(); }
        long frames = await capture;
        Require(frames > 0 && await QuadCastController.ReadAsync(timeout.Token) == before,
            "The monitoring stream must receive microphone frames and preserve device settings.");
        Console.WriteLine($"OK  Odsłuch WASAPI wystartował, przeszedł przez {frames} ramek i zakończył się. Wyjście próby było ciche.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
