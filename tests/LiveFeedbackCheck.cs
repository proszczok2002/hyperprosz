using HyperProsz;

internal static class LiveFeedbackCheck
{
    public static void Run(bool headsetOnly = false, bool filterOnly = false, bool defaultVolume = false)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UiText.SetLanguage(defaultVolume ? UiLanguage.English : UiLanguage.Polish);
        AppAppearance.ConfigureNative(AppTheme.Dark);
        var settings = new AppSettings
        {
            Language = defaultVolume ? UiLanguage.English : UiLanguage.Polish,
            Announcements = defaultVolume ? new() : new(excluded: filterOnly
                ? [HardwareSignal.HeadsetInput, HardwareSignal.QuadCastInput] : [])
        };
        using var form = new MainForm(settings: settings, settingsPath: defaultVolume ? AppSettings.PortablePath : null)
            { ShowInTaskbar = defaultVolume, WindowState = FormWindowState.Minimized };
        Exception? failure = null;
        form.Shown += async (_, _) =>
        {
            try
            {
                if (defaultVolume)
                {
                    form.Close();
                    if (form.Visible || form.IsDisposed)
                        throw new InvalidOperationException("Zamknięcie nie pozostawiło aplikacji w zasobniku.");
                    Console.WriteLine("OK  Zamknięcie schowało okno bez przerywania nasłuchu.");
                    CheckTrayCallbacks();
                }
                if (filterOnly || defaultVolume)
                    await CheckFilterAsync(form, defaultVolume);
                else
                    await (headsetOnly ? CheckHeadsetAsync(form) : CheckAsync(form));
            }
            catch (Exception error) { failure = error; }
            finally { Application.Exit(); }
        };
        Application.Run(form);
        if (failure is not null)
            throw new InvalidOperationException("Próba komunikatów sprzętowych przez NVDA nie przeszła.", failure);
    }

    private static async Task CheckHeadsetAsync(MainForm form)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(22));
        var cancellation = deadline.Token;
        var original = await Task.Run(() => CloudHeadset.ReadAsync(cancellation), cancellation);
        if (original is not { Linked: true, Sidetone: bool sidetone, MicrophoneMuted: bool hardwareMute })
            throw new IOException("Próba wymaga połączonych słuchawek i odczytu stanu mikrofonu.");
        Console.WriteLine($"Cloud III S, bateria {original.Battery}%, wyciszenie sprzętowe {hardwareMute}, podsłuch {sidetone}.");

        await Task.Delay(1800, cancellation);
        var endpoint = WindowsAudio.Read(WindowsAudio.CloudName).Capture
            ?? throw new IOException("Brak wejścia mikrofonu słuchawek w Windows.");
        if (endpoint.Percent < 2)
            throw new IOException("Próba wymaga poziomu wejścia co najmniej 2%.");

        float lower = (endpoint.Percent - 2) / 100f;
        try
        {
            var adjusted = WindowsAudio.Change(endpoint, lower, endpoint.Muted, Guid.NewGuid());
            await WaitForAsync(form, $"Poziom mikrofonu {adjusted.Percent} procent.", cancellation);
        }
        finally
        {
            var restored = WindowsAudio.Change(endpoint with { Scalar = lower }, endpoint.Scalar, endpoint.Muted);
            if (Math.Abs(restored.Scalar - endpoint.Scalar) >= 0.0001)
                throw new IOException("Nie potwierdzono przywrócenia poziomu mikrofonu słuchawek.");
        }

        await ConfirmHeadsetMuteAsync(hardwareMute);
        if (!endpoint.Muted && !hardwareMute)
        {
            try
            {
                _ = WindowsAudio.Change(endpoint, endpoint.Scalar, true, Guid.NewGuid());
                await WaitForAsync(form, "Mikrofon wyciszony w Windows.", cancellation);
            }
            finally
            {
                var restored = WindowsAudio.Change(endpoint with { Muted = true }, endpoint.Scalar, endpoint.Muted);
                if (restored.Muted != endpoint.Muted)
                    throw new IOException("Nie potwierdzono przywrócenia wyciszenia w Windows.");
            }
        }

        if (!hardwareMute || sidetone)
        {
            try
            {
                await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.Sidetone, !sidetone, cancellation), cancellation);
                await WaitForAsync(form, sidetone ? "Podsłuch wyłączony."
                    : "Podsłuch włączony.", cancellation);
                await ConfirmHeadsetMuteAsync(hardwareMute);
            }
            finally
            {
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.Sidetone, sidetone, recovery.Token));
            }

            await WaitForAsync(form, sidetone ? "Podsłuch włączony."
                : "Podsłuch wyłączony.", cancellation);
        }
        else
            Console.WriteLine("Mikrofon jest sprzętowo wyciszony. Odczyt podsłuchu potwierdzony jako wyłączony.");
        if (!hardwareMute)
        {
            try
            {
                await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.MicrophoneMute, true, cancellation), cancellation);
                await WaitForAsync(form, "Mikrofon wyciszony sprzętowo.", cancellation);
            }
            finally
            {
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.MicrophoneMute, hardwareMute, recovery.Token));
            }
        }

        var final = await Task.Run(() => CloudHeadset.ReadAsync(cancellation), cancellation);
        if (final.Sidetone != sidetone || final.MicrophoneMuted != hardwareMute)
            throw new IOException("Nie potwierdzono przywrócenia ustawień sprzętowych słuchawek.");
        var windows = WindowsAudio.Read(WindowsAudio.CloudName).Capture;
        if (windows is null || windows.Muted != endpoint.Muted || Math.Abs(windows.Scalar - endpoint.Scalar) >= 0.0001)
            throw new IOException("Odczyt po próbie różni się od stanu wejścia Windows sprzed próby.");
        Console.WriteLine($"Potwierdzono stan po próbie. Wyciszenie sprzętowe {final.MicrophoneMuted}, podsłuch {final.Sidetone}, poziom wejścia {windows.Percent}%.");

        async Task ConfirmHeadsetMuteAsync(bool expected)
        {
            var snapshot = await Task.Run(() => CloudHeadset.ReadAsync(cancellation), cancellation);
            if (snapshot.MicrophoneMuted == expected)
                return;
            if (expected)
            {
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.MicrophoneMute, true, recovery.Token));
            }
            throw new IOException($"Zmienił się stan sprzętowego wyciszenia. Odczyt {snapshot.MicrophoneMuted}.");
        }
    }

    private static async Task CheckAsync(MainForm form)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        var cancellation = deadline.Token;
        var original = await Task.Run(() => QuadCastController.ReadAsync(cancellation), cancellation);
        var endpoint = WindowsAudio.Read(WindowsAudio.QuadCastName).Capture
            ?? throw new IOException("Brak wejścia QuadCast 2.");
        if (original.Pattern is not { } pattern || original.Muted is null || endpoint.Percent < 2)
            throw new IOException("Próba wymaga odczytu charakterystyki, stanu wyciszenia i niezerowego poziomu.");

        await Task.Delay(1800, cancellation);
        var headphones = WindowsAudio.Read(WindowsAudio.CloudName).Playback
            ?? throw new IOException("Brak wyjścia słuchawek.");
        float testVolume = Math.Max(0, (headphones.Percent - 2) / 100f);
        if (testVolume == headphones.Scalar)
            throw new IOException("Próba słuchawek wymaga poziomu odtwarzania powyżej zera.");
        try
        {
            var adjusted = WindowsAudio.Change(headphones, testVolume, headphones.Muted, Guid.NewGuid());
            await WaitForAsync(form, $"Głośność {adjusted.Percent} procent.", cancellation);
        }
        finally
        {
            var restored = WindowsAudio.Change(headphones with { Scalar = testVolume }, headphones.Scalar, headphones.Muted);
            if (Math.Abs(restored.Scalar - headphones.Scalar) >= 0.0001)
                throw new IOException("Nie potwierdzono przywrócenia głośności słuchawek.");
        }

        var targetPattern = pattern == QuadPolarPattern.Cardioid ? QuadPolarPattern.Stereo : QuadPolarPattern.Cardioid;
        float lower = (endpoint.Percent - 2) / 100f;
        bool levelChanged = false;
        bool patternChanged = false;
        bool muteChanged = false;
        try
        {
            levelChanged = true;
            var volume = WindowsAudio.Change(endpoint, lower, endpoint.Muted, Guid.NewGuid());
            await WaitForAsync(form, $"Poziom mikrofonu {volume.Percent} procent.", cancellation);

            patternChanged = true;
            _ = await Task.Run(() => QuadCastController.ChangeAsync(targetPattern, null, cancellation), cancellation);
            await WaitForAsync(form, $"Charakterystyka. {QuadCastController.Label(targetPattern)}.", cancellation);

            if (original.Muted == false)
            {
                muteChanged = true;
                _ = await Task.Run(() => QuadCastController.ChangeAsync(null, true, cancellation), cancellation);
                await WaitForAsync(form, "QuadCast 2 wyciszony sprzętowo.", cancellation);
            }
            else
            {
                var muted = await Task.Run(() => QuadCastController.ReadAsync(cancellation), cancellation);
                if (muted.Muted != true)
                    throw new IOException("W trakcie próby zmienił się odczyt wyciszenia QuadCast 2.");
                Console.WriteLine("OK  Aktywne sprzętowe wyciszenie QuadCast 2 podczas próby.");
            }
        }
        finally
        {
            try
            {
                if (levelChanged)
                {
                    var restored = WindowsAudio.Change(endpoint with { Scalar = lower }, endpoint.Scalar, endpoint.Muted);
                    if (Math.Abs(restored.Scalar - endpoint.Scalar) >= 0.0001)
                        throw new IOException("Nie potwierdzono przywrócenia poziomu QuadCast 2.");
                }
            }
            finally
            {
                if (patternChanged || muteChanged)
                {
                    using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                    _ = await Task.Run(() => QuadCastController.ChangeAsync(
                        patternChanged ? original.Pattern : null, muteChanged ? original.Muted : null, recovery.Token));
                }
            }
        }
        Console.WriteLine(muteChanged
            ? "Przywrócono odczytany poziom, charakterystykę i wyciszenie. Wynik NVDA 4/4."
            : "Przywrócono odczytany poziom i charakterystykę. Mikrofon był wyciszony. Wynik NVDA 3/3.");
    }

    private static void CheckTrayCallbacks()
    {
        using var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Read status"));
        using var icon = new TrayIcon(SystemIcons.Application, menu);
        int activated = 0;
        icon.Activated += () => activated++;

        if (!icon.IsRegistered || icon.Tooltip != ProductInfo.Caption)
            throw new InvalidOperationException("Ikona ma nieprawidłową nazwę albo Windows jej nie zarejestrował.");
        icon.ProcessNotification(0x0401, 0);
        var anchor = Screen.PrimaryScreen!.WorkingArea.Location;
        icon.ProcessNotification(0x007b, (anchor.Y << 16) | (anchor.X & 0xffff));
        if (!menu.Visible || activated != 1)
            throw new InvalidOperationException("Nie działa obsługa klawiaturowego wywołania zasobnika.");
        menu.Close();
        if (icon.ProcessNotification(0x0200, 0) || icon.ProcessNotification(0x0406, 0))
            throw new InvalidOperationException("Ikona obsłużyła ruch wskaźnika lub dymek jako własną akcję.");
        Console.WriteLine("OK  Rejestracja stałej nazwy i wersji oraz otwarcie menu przez wywołanie klawiaturowe Windows.");
    }

    private static async Task CheckFilterAsync(MainForm form, bool defaultVolume)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellation = deadline.Token;
        await Task.Delay(1800, cancellation);
        var cloud = WindowsAudio.Read(WindowsAudio.CloudName);
        var quad = WindowsAudio.Read(WindowsAudio.QuadCastName);
        await ChangeLevelAsync(cloud.Capture, HardwareSignal.HeadsetInput, speak: false);
        await ChangeLevelAsync(quad.Capture, HardwareSignal.QuadCastInput, speak: defaultVolume);
        await ChangeLevelAsync(cloud.Playback, HardwareSignal.HeadsetVolume, speak: !defaultVolume);
        if (defaultVolume)
        {
            string brief = form.TrayFocusStatus();
            string manual = form.TrayStatus();
            if (!brief.StartsWith("Headset connected. Battery ", StringComparison.Ordinal) ||
                !brief.Contains("QuadCast 2. ", StringComparison.Ordinal) ||
                brief.Contains("Volume ", StringComparison.Ordinal) || brief.Contains("NVDA", StringComparison.Ordinal) ||
                !manual.Contains("Headset. Connected.", StringComparison.Ordinal) ||
                !manual.Contains("Volume ", StringComparison.Ordinal))
                throw new InvalidOperationException("Niepoprawny krótki lub pełny odczyt stanu zasobnika.");
            using var speaker = new PrismSpeech();
            if (speaker.Speak(brief) != 0)
                throw new InvalidOperationException("NVDA nie przyjęła krótkiego odczytu stanu sprzętu.");
            Console.WriteLine($"OK  NVDA przyjęła krótki odczyt z podłączonego sprzętu: {brief}");
        }
        Console.WriteLine(defaultVolume
            ? "W zasobniku poziom QuadCast 2 dotarł do NVDA po angielsku. Dwa zdarzenia słuchawek domyślnie były ciche. Przywrócono poziomy."
            : "Potwierdzono dwa wyłączenia i jeden włączony komunikat. Przywrócono trzy wcześniejsze poziomy.");

        async Task ChangeLevelAsync(EndpointState? original, HardwareSignal signal, bool speak)
        {
            if (original is null || original.Percent < 2)
                throw new IOException($"Brak wejścia lub poziomu do odwracalnej próby {signal}.");
            float lower = (original.Percent - 2) / 100f;
            try
            {
                var current = WindowsAudio.Change(original, lower, original.Muted, Guid.NewGuid());
                string expected = HardwareNotifications.Describe(signal, current.Percent).Text;
                await WaitForAsync(form, expected, cancellation, speak);
            }
            finally
            {
                var restored = WindowsAudio.Change(original with { Scalar = lower }, original.Scalar, original.Muted);
                if (Math.Abs(restored.Scalar - original.Scalar) >= 0.0001)
                    throw new IOException($"Nie przywrócono poziomu dla {signal}.");
            }
        }
    }

    private static async Task WaitForAsync(MainForm form, string expected, CancellationToken cancellation, bool speak = true)
    {
        using var eventDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        eventDeadline.CancelAfter(4500);
        while (!form.LastHardwareMessage.Contains(expected, StringComparison.Ordinal) ||
            (speak && form.LastHardwareSpeechStatus != 0))
        {
            if (eventDeadline.IsCancellationRequested)
                throw new IOException($"Brak potwierdzenia „{expected}”. Ostatni komunikat „{form.LastHardwareMessage}”. Kod {form.LastHardwareSpeechStatus}.");
            await Task.Delay(50);
        }
        if (speak)
        {
            Console.WriteLine($"OK  NVDA przyjął komunikat „{expected}”");
            return;
        }

        await Task.Delay(420, cancellation);
        if (form.LastHardwareSpeechStatus is not null)
            throw new IOException($"Wyłączony komunikat „{expected}” został przekazany do mowy.");
        Console.WriteLine($"OK  Wyłączony komunikat został odnotowany bez mowy „{expected}”");
    }
}
