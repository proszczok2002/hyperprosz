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
            throw new InvalidOperationException("Próba bezpośrednich przełączników nie przeszła.", failure);
    }

    private static async Task CheckAsync(MainForm form)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(52));
        var cancellation = timeout.Token;
        var controls = Descendants(form).ToArray();
        var tabs = controls.OfType<TabControl>().Single();
        var output = controls.OfType<TextBox>().Single(control => control.AccessibleName == "Komunikat hyperprosz");
        var headsetCheck = Find<DeviceCheckBox>(tabs.TabPages[0], "Włącz komunikaty głosowe");
        var headsetTimer = Find<ComboBox>(tabs.TabPages[0], "Wyłącz po bezczynności");
        var playbackCheck = Find<DeviceCheckBox>(tabs.TabPages[0], "Wycisz odtwarzanie w Windows");
        var playbackLevel = Find<NumericUpDown>(tabs.TabPages[0], "Głośność odtwarzania (%)");
        var quadHardwareCheck = Find<DeviceCheckBox>(tabs.TabPages[2], "Wycisz sprzętowo mikrofon");
        var quadPattern = Find<ComboBox>(tabs.TabPages[2], "Charakterystyka kierunkowa");
        var quadWindowsCheck = Find<DeviceCheckBox>(tabs.TabPages[2], "Wycisz mikrofon w Windows");
        var quadWindowsLevel = Find<NumericUpDown>(tabs.TabPages[2], "Poziom wejścia mikrofonu (%)");
        await WaitUntil(() => headsetCheck.Enabled && playbackCheck.Enabled && quadHardwareCheck.Enabled && quadWindowsCheck.Enabled,
            cancellation);
        await Task.Delay(350, cancellation);

        var headsetBefore = await Task.Run(() => CloudHeadset.ReadAsync(cancellation));
        if (headsetBefore.VoicePrompts is not { } voice || headsetBefore.AutoOff is not { } seconds)
            throw new IOException("Nie odczytano ustawień słuchawek.");
        int timerDraft = headsetTimer.SelectedIndex == 0 ? 1 : 0;
        headsetTimer.SelectedIndex = timerDraft;
        try
        {
            await Toggle(headsetCheck, !voice, HardwareSignal.HeadsetVoicePrompts);
            var actual = await Task.Run(() => CloudHeadset.ReadAsync(cancellation));
            Require(actual.VoicePrompts == !voice && actual.AutoOff == seconds && headsetTimer.SelectedIndex == timerDraft,
                "Przełącznik głosu zapisuje się od razu. Czas urządzenia i wybór w polu są zachowane.");
        }
        finally
        {
            using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(7));
            await Task.Run(() => CloudHeadset.SetSwitchAsync(CloudSwitch.VoicePrompts, voice, recovery.Token));
            var restored = await Task.Run(() => CloudHeadset.ReadAsync(recovery.Token));
            if (restored.AutoOff != seconds)
                await Task.Run(() => CloudHeadset.SetAutoOffAsync(seconds, recovery.Token));
        }

        await CheckWindowsMute(playbackCheck, playbackLevel, () => WindowsAudio.Read(WindowsAudio.CloudName).Playback,
            HardwareSignal.HeadsetPlaybackMute);

        tabs.SelectedIndex = 2;
        var quadBefore = await Task.Run(() => QuadCastController.ReadAsync(cancellation));
        if (quadBefore is { Pattern: { } pattern, Muted: false })
        {
            int draft = ((int)pattern + 1) % 4;
            quadPattern.SelectedIndex = draft;
            try
            {
                await Toggle(quadHardwareCheck, true, HardwareSignal.QuadCastTouchMute);
                var actual = await Task.Run(() => QuadCastController.ReadAsync(cancellation));
                Require(actual.Muted == true && actual.Pattern == pattern && quadPattern.SelectedIndex == draft,
                    "Wyciszenie sprzętowe QuadCast 2 stosuje się od razu, a wybrana charakterystyka czeka na Zastosuj.");
            }
            finally
            {
                using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(7));
                var restored = await Task.Run(() => QuadCastController.ReadAsync(recovery.Token));
                await Task.Run(() => QuadCastController.ChangeAsync(restored.Pattern == pattern ? null : pattern, false, recovery.Token));
            }
        }
        else
        {
            Console.WriteLine("QuadCast 2 jest wyciszony sprzętowo lub nie ma aktualnego odczytu. Pominięto przełączanie sprzętowego wyciszenia.");
        }

        await CheckWindowsMute(quadWindowsCheck, quadWindowsLevel, () => WindowsAudio.Read(WindowsAudio.QuadCastName).Capture,
            HardwareSignal.QuadCastInputMute);

        async Task Toggle(DeviceCheckBox box, bool value, HardwareSignal signal)
        {
            Require(box.Enabled && box.Checked != value, $"Przełącznik {box.AccessibleName} gotowy do próby.");
            string expected = HardwareNotifications.Describe(signal, value ? 1 : 0).Text;
            box.Checked = value;
            await WaitUntil(() => output.Text == expected, cancellation);
            Require(box.Checked == value, "Pole odpowiada odczytanemu stanowi po zapisie.");
        }

        async Task CheckWindowsMute(DeviceCheckBox box, NumericUpDown level, Func<EndpointState?> read, HardwareSignal signal)
        {
            var before = read() ?? throw new IOException("Brak urządzenia audio w Windows.");
            if (before.Muted)
            {
                Console.WriteLine($"Pominięto {signal}. Windows już wycisza to urządzenie.");
                return;
            }

            decimal draft = before.Percent == 100 ? 99 : before.Percent + 1;
            level.Value = draft;
            try
            {
                await Toggle(box, true, signal);
                var actual = read() ?? throw new IOException("Brak odczytu po wyciszeniu.");
                Require(actual.Muted && actual.Scalar == before.Scalar && level.Value == draft,
                    $"Pole {box.AccessibleName} działa od razu, a poziom urządzenia i wartość robocza są zachowane.");
            }
            finally
            {
                var current = read() ?? throw new IOException("Brak urządzenia do przywrócenia stanu.");
                var restored = WindowsAudio.Change(current, before.Scalar, before.Muted);
                Require(restored.Scalar == before.Scalar && restored.Muted == before.Muted,
                    $"Przywrócono poziom i wyciszenie w próbie {signal}.");
            }
        }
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
