using HyperProsz;

internal static class ImmediateToggleAudit
{
    internal static void Run()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UiText.SetLanguage(UiLanguage.Polish);
        AppAppearance.ConfigureNative(AppTheme.Dark);
        using var form = new MainForm(settings: new AppSettings { Announcements = new(enabled: false) })
        {
            WindowState = FormWindowState.Minimized,
            ShowInTaskbar = false
        };
        Exception? failure = null;
        form.Shown += async (_, _) =>
        {
            try { await CheckAsync(form); }
            catch (Exception error) { failure = error; }
            finally { Application.Exit(); }
        };
        Application.Run(form);
        if (failure is not null)
            throw new InvalidOperationException("Próba zapisu w locie i ręcznie nie przeszła.", failure);
    }

    private static async Task CheckAsync(MainForm form)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var cancellation = timeout.Token;
        var tabs = Descendants(form).OfType<TabControl>().Single();
        await WaitUntil(() => tabs.TabPages.Count == 4, cancellation);
        var live = Find<CheckBox>(form, "Stosuj zmiany ustawień w locie");
        var output = Find<TextBox>(form, "Komunikat hyperprosz");
        var headsetPage = tabs.TabPages[0];
        var quadPage = tabs.TabPages[2];
        var quadSound = tabs.TabPages[3];
        var voice = Find<DeviceCheckBox>(headsetPage, "Włącz komunikaty głosowe");
        var timer = Find<ComboBox>(headsetPage, "Wyłącz po bezczynności");
        var pattern = Find<ComboBox>(quadPage, "Charakterystyka kierunkowa");
        var quadMute = Find<DeviceCheckBox>(quadPage, "Wycisz sprzętowo mikrofon");
        var quadWindowsMute = Find<DeviceCheckBox>(quadSound, "Wycisz mikrofon w Windows");
        var quadLevel = Find<NumericUpDown>(quadSound, "Poziom wejścia mikrofonu (%)");
        var filter = Find<DeviceCheckBox>(quadSound, "Filtr górnoprzepustowy mikrofonu");
        var lighting = Find<CheckBox>(quadPage, "Wyłącz podświetlenie QuadCast 2");
        var lightStatus = Find<TextBox>(quadPage, "Stan sterowania podświetleniem");
        var monitor = Find<CheckBox>(quadSound, "Włącz odsłuch przez domyślne wyjście Windows");
        var monitorLevel = Find<NumericUpDown>(quadSound, "Poziom odsłuchu (%)");

        await WaitUntil(() => voice.Enabled && timer.Enabled && pattern.Enabled && quadMute.Enabled && quadWindowsMute.Enabled, cancellation);
        Require(live.Checked, "Tryb w locie jest zaznaczony od uruchomienia.");

        var headset = await CloudHeadset.ReadAsync(cancellation);
        if (headset.VoicePrompts is not bool originalVoice || headset.AutoOff is not int originalTimeout)
            throw new IOException("Brak początkowego odczytu ustawień słuchawek.");
        int timerIndex = timer.SelectedIndex == 0 ? 1 : 0;
        int newTimeout = timerIndex == 0 ? 0 : 600;
        try
        {
            voice.Checked = !originalVoice;
            await Confirm(HardwareSignal.HeadsetVoicePrompts, originalVoice ? 0 : 1);
            timer.SelectedIndex = timerIndex;
            await Confirm(HardwareSignal.HeadsetAutoOff, newTimeout);
            var current = await CloudHeadset.ReadAsync(cancellation);
            Require(current.VoicePrompts == !originalVoice && current.AutoOff == newTimeout &&
                current.MicrophoneMuted == headset.MicrophoneMuted && current.Sidetone == headset.Sidetone,
                "Zapis w locie komunikatów głosowych i czasu bez naruszania wyciszenia i podsłuchu.");
        }
        finally
        {
            using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await CloudHeadset.SetAutoOffAsync(originalTimeout, recovery.Token);
            await CloudHeadset.SetSwitchAsync(CloudSwitch.VoicePrompts, originalVoice, recovery.Token);
            var restored = await CloudHeadset.ReadAsync(recovery.Token);
            Require(restored.AutoOff == originalTimeout && restored.VoicePrompts == originalVoice,
                "Przywrócono komunikaty i czas wyłączenia słuchawek.");
        }

        await CheckLevel(Find<NumericUpDown>(headsetPage, "Głośność odtwarzania (%)"),
            () => WindowsAudio.Read(WindowsAudio.CloudName).Playback, HardwareSignal.HeadsetVolume);
        await CheckLevel(Find<NumericUpDown>(headsetPage, "Poziom wejścia mikrofonu (%)"),
            () => WindowsAudio.Read(WindowsAudio.CloudName).Capture, HardwareSignal.HeadsetInput);

        tabs.SelectedIndex = 2;
        var quad = await QuadCastController.ReadAsync(cancellation);
        if (quad is not { Pattern: { } originalPattern, Muted: { } originalQuadMute, HighPass: { } originalFilter })
            throw new IOException("Brak początkowego odczytu QuadCast 2.");
        var windows = ReadQuadWindows();
        int livePattern = ((int)originalPattern + 2) % pattern.Items.Count;
        int liveLevel = Neighbor(windows.Percent);
        try
        {
            pattern.SelectedIndex = ((int)originalPattern + 1) % pattern.Items.Count;
            pattern.SelectedIndex = livePattern;
            await Confirm(HardwareSignal.QuadCastPattern, livePattern);
            var written = await QuadCastController.ReadAsync(cancellation);
            Require((int?)written.Pattern == livePattern && written.Muted == originalQuadMute,
                "Ostatnia z szybkich zmian charakterystyki zapisuje się w locie bez zmiany sprzętowego wyciszenia.");
            tabs.SelectedTab = quadSound;
            filter.Checked = !originalFilter;
            await Confirm(HardwareSignal.QuadCastHighPass, originalFilter ? 0 : 1);
            Require((await QuadCastController.ReadAsync(cancellation)).HighPass == !originalFilter,
                "Przełącznik filtra zapisuje ustawienie sprzętowe w locie.");
            quadLevel.Value = liveLevel;
            await Confirm(HardwareSignal.QuadCastInput, liveLevel);
            Require(ReadQuadWindows() is { } atLive && atLive.Percent == liveLevel && atLive.Muted == windows.Muted,
                "Poziom wejścia QuadCast 2 stosuje się w locie bez zmiany wyciszenia Windows.");

            live.Checked = false;
            pattern.SelectedIndex = (int)originalPattern;
            quadLevel.Value = windows.Percent;
            filter.Checked = originalFilter;
            if (!windows.Muted)
                quadWindowsMute.Checked = true;
            await Task.Delay(600, cancellation);
            var held = await QuadCastController.ReadAsync(cancellation);
            Require((int?)held.Pattern == livePattern && held.HighPass == !originalFilter && ReadQuadWindows().Percent == liveLevel &&
                ReadQuadWindows().Muted == windows.Muted, "Po odznaczeniu pola charakterystyka, poziom i wyciszenie czekają na Zastosuj.");

            tabs.SelectedTab = quadPage;
            Find<Button>(quadPage, "Zastosuj ustawienia QuadCast 2").PerformClick();
            await Confirm(HardwareSignal.QuadCastPattern, (int)originalPattern);
            Require(ReadQuadWindows().Percent == liveLevel, "Zastosuj ustawienia QuadCast 2 zapisuje sprzęt bez zatwierdzania sekcji Windows.");
            Require((await QuadCastController.ReadAsync(cancellation)).HighPass == !originalFilter,
                "Zapis charakterystyki nie zatwierdza szkicu filtra na drugiej karcie.");
            tabs.SelectedTab = quadSound;
            Find<Button>(quadSound, "Zastosuj filtr").PerformClick();
            await Confirm(HardwareSignal.QuadCastHighPass, originalFilter ? 1 : 0);
            Require((await QuadCastController.ReadAsync(cancellation)).HighPass == originalFilter,
                "Przycisk Zastosuj filtr potwierdza odczyt na karcie dźwięku.");
            Find<Button>(quadSound, "Zastosuj zmiany w Windows, QuadCast 2").PerformClick();
            await Confirm(HardwareSignal.QuadCastInput, windows.Percent);
            var manuallySaved = ReadQuadWindows();
            Require(manuallySaved.Percent == windows.Percent && manuallySaved.Muted,
                "Osobny przycisk Windows zatwierdza poziom i wybrane wyciszenie razem.");

            monitorLevel.Value = 0;
            monitor.AccessibilityObject.DoDefaultAction();
            await WaitUntil(() => monitor.Checked && output.Text == "Odsłuch mikrofonu włączony.", cancellation);
            monitor.AccessibilityObject.DoDefaultAction();
            await WaitUntil(() => !monitor.Checked && monitor.Enabled && output.Text == "Odsłuch mikrofonu wyłączony.", cancellation);
            Console.WriteLine("OK  Przełącznik uruchomił i zatrzymał rzeczywisty odsłuch przy poziomie ustawionym na zero.");

            tabs.SelectedTab = quadPage;
            live.Checked = true;
            quadMute.Checked = !originalQuadMute;
            await Confirm(HardwareSignal.QuadCastTouchMute, originalQuadMute ? 0 : 1);
            Require((await QuadCastController.ReadAsync(cancellation)).Muted == !originalQuadMute,
                "Sprzętowy przełącznik QuadCast 2 zmienia wyciszenie.");
            quadMute.Checked = originalQuadMute;
            await Confirm(HardwareSignal.QuadCastTouchMute, originalQuadMute ? 1 : 0);
            Require((await QuadCastController.ReadAsync(cancellation)).Muted == originalQuadMute,
                "Sprzętowy przełącznik QuadCast 2 przywraca wyciszenie.");

            lighting.AccessibilityObject.DoDefaultAction();
            await WaitUntil(() => lighting.Checked && lightStatus.Text == "Wysyłam wygaszenie do kontrolera.", cancellation);
            lighting.AccessibilityObject.DoDefaultAction();
            await WaitUntil(() => !lighting.Checked && lightStatus.Text == "Sterowanie podświetleniem przez mikrofon.", cancellation);
            Console.WriteLine("OK  Przełącznik podświetlenia na karcie charakterystyki uruchomił i zwolnił sterowanie LED.");
        }
        finally
        {
            live.Checked = false;
            try
            {
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(7));
                var current = await QuadCastController.ReadAsync(recovery.Token);
                var restored = await QuadCastController.ChangeAsync(current.Pattern == originalPattern ? null : originalPattern,
                    current.Muted == originalQuadMute ? null : originalQuadMute, recovery.Token,
                    highPass: current.HighPass == originalFilter ? null : originalFilter);
                Require(restored.Pattern == originalPattern && restored.Muted == originalQuadMute && restored.HighPass == originalFilter,
                    "Przywrócono pierwotną charakterystykę, wyciszenie sprzętowe i filtr QuadCast 2.");
            }
            finally { RestoreAudio(ReadQuadWindows, windows, HardwareSignal.QuadCastInput); }
        }

        async Task Confirm(HardwareSignal signal, int value)
        {
            string expected = HardwareNotifications.Describe(signal, value).Text;
            await WaitUntil(() => output.Text.Contains(expected, StringComparison.Ordinal), cancellation);
        }

        async Task CheckLevel(NumericUpDown number, Func<EndpointState?> read, HardwareSignal signal)
        {
            var initial = read() ?? throw new IOException("Brak urządzenia dźwiękowego.");
            int requested = Neighbor(initial.Percent);
            try
            {
                number.Value = requested;
                await Confirm(signal, requested);
                var current = read();
                Require(current?.Percent == requested && current.Muted == initial.Muted, $"Poziom {signal} działa w locie i zachowuje wyciszenie.");
            }
            finally { RestoreAudio(read, initial, signal); }
        }
    }

    private static int Neighbor(int value) => value >= 99 ? value - 2 : value + 2;

    private static EndpointState ReadQuadWindows() => WindowsAudio.Read(WindowsAudio.QuadCastName).Capture
        ?? throw new IOException("Brak wejścia QuadCast 2 w Windows.");

    private static void RestoreAudio(Func<EndpointState?> read, EndpointState initial, HardwareSignal signal)
    {
        var current = read() ?? throw new IOException("Brak urządzenia do przywrócenia stanu.");
        var restored = WindowsAudio.Change(current, initial.Scalar, initial.Muted);
        Require(restored.Scalar == initial.Scalar && restored.Muted == initial.Muted, $"Przywrócono poziom i wyciszenie {signal}.");
    }

    private static TControl Find<TControl>(Control root, string name) where TControl : Control =>
        Descendants(root).OfType<TControl>().Single(control => control.AccessibleName == name);

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static async Task WaitUntil(Func<bool> condition, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(9));
        while (!condition())
            await Task.Delay(90, deadline.Token);
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidOperationException(detail);
        Console.WriteLine($"OK  {detail}");
    }
}
