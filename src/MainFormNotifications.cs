namespace HyperProsz;

internal sealed partial class MainForm
{
    private readonly HardwareNotifications hardwareNotifications = new();
    private readonly System.Windows.Forms.Timer hardwareTimer = new() { Interval = 60 };
    private readonly System.Windows.Forms.Timer headsetReadTimer = new() { Interval = 180 };
    private bool announceHeadsetLink;
    private readonly PrismSpeech speaker = new();
    private readonly SemaphoreSlim speechTurn = new(1);
    private readonly ToolStripMenuItem automaticSpeech = new(T("Czytaj zmiany &sprzętu", "Read &device changes"))
        { CheckOnClick = true };

    private readonly DeviceCheckBox quadMute = Check(T("Wycisz &sprzętowo mikrofon", "Hardware &mute for microphone"));
    private readonly DeviceCheckBox quadHighPass = Check(T("Filtr &górnoprzepustowy mikrofonu", "Microphone high-pass filte&r"));
    private readonly ComboBox quadPattern = Choices();
    private readonly DeviceEdit<QuadPolarPattern> quadPatternEdit;
    private readonly Button applyQuad = Push(T("Zastosuj ustawienia &QuadCast 2", "Apply &QuadCast 2 settings"));
    private QuadSettings quad = new();
    private int quadWrites;
    private bool writingQuad => quadWrites != 0;
    private bool writingHeadset;
    internal string LastHardwareMessage { get; private set; } = T("Brak ostatnich zmian sprzętu.", "No recent device changes.");
    internal int? LastHardwareSpeechStatus { get; private set; }

    private ToolStripMenuItem CreateNvdaMenu()
    {
        var menu = new ToolStripMenuItem("N&VDA");
        automaticSpeech.Checked = announcementPreferences.Enabled;
        automaticSpeech.Click += (_, _) => SaveSpeechToggle();
        menu.DropDownItems.Add(automaticSpeech);
        menu.DropDownItems.Add(CreateMenuItem(T("&Ustawienia komunikatów…", "&Announcement settings…"), Keys.None,
            () => ShowSettingsAsync(notifications: true)));
        menu.DropDownItems.Add(CreateMenuItem(T("&Próba komunikatu w NVDA", "&Test NVDA speech"), Keys.None, TestSpeechAsync));
        menu.DropDownItems.Add(CreateMenuItem(T("&Ostatnia zmiana sprzętu", "&Last device change"), Keys.F7, () =>
        {
            Report(LastHardwareMessage);
            return Task.CompletedTask;
        }));
        return menu;
    }

    private void BuildQuadSettings(TableLayoutPanel page)
    {
        var grid = Group(page, T("Ustawienia sprzętowe QuadCast 2", "QuadCast 2 hardware settings"));
        foreach (var pattern in Enum.GetValues<QuadPolarPattern>())
            quadPattern.Items.Add(new PatternOption(pattern));
        AddField(grid, T("&Charakterystyka kierunkowa", "&Polar pattern"), quadPattern);
        WhenChoiceChanges(quadPattern, () =>
        {
            if (quadPattern.SelectedItem is PatternOption choice && quadPatternEdit.Edit(choice.Pattern))
                QueueLiveChange(HardwareSignal.QuadCastPattern, () => ApplyQuadAsync(HardwareSignal.QuadCastPattern));
        });
        Add(grid, quadMute);
        quadMute.Edited += () => QueueLiveChange(HardwareSignal.QuadCastTouchMute, () => ApplyQuadAsync(HardwareSignal.QuadCastTouchMute));
        Add(grid, applyQuad);
        applyQuad.Click += async (_, _) => await ApplyQuadAsync();
        applyQuad.Enabled = false;
        applyQuadFilter.Enabled = false;
        quadPattern.Enabled = false;
        quadMute.Display(null);
        quadHighPass.Display(null);
    }

    internal void DisplayQuadSettings(QuadSettings state, bool completed = false)
    {
        quad = state;
        quadPatternEdit.Display(state.Pattern, completed);
        quadMute.Display(state.Muted, completed);
        quadHighPass.Display(state.HighPass, completed);
        applyQuad.Enabled = state.Pattern is not null || state.Muted is not null;
        applyQuadFilter.Enabled = state.HighPass is not null;
        DisplayQuadCastMute(state.Muted);
        UpdateDeviceTabs();
    }

    private Task ApplyQuadAsync(HardwareSignal? only = null) => WorkAsync("", async () =>
    {
        var pattern = only is null or HardwareSignal.QuadCastPattern ? quadPatternEdit.BeginWrite() : null;
        var mute = only is null or HardwareSignal.QuadCastTouchMute ? quadMute.BeginWrite() : null;
        var filter = only == HardwareSignal.QuadCastHighPass ? quadHighPass.BeginWrite() : null;
        if (pattern is null && mute is null && filter is null)
        {
            if (only is null or HardwareSignal.QuadCastHighPass)
                ReportDeviceChanges([]);
            return;
        }

        result.Text = T("Zapisuję ustawienia QuadCast 2.", "Saving QuadCast 2 settings.");
        quadWrites++;
        try
        {
            var state = await Task.Run(() => QuadCastController.ChangeAsync(pattern, mute, closing.Token, highPass: filter));
            DisplayQuadSettings(state, completed: true);
            UpdateQuadAnnouncements(state, announce: false);
            var changes = new List<HardwareMessage>();
            if (state.Pattern is { } current && pattern is not null)
                changes.Add(HardwareNotifications.Describe(HardwareSignal.QuadCastPattern, (int)current));
            if (state.Muted is { } muted && mute is not null)
                changes.Add(HardwareNotifications.Describe(HardwareSignal.QuadCastTouchMute, muted ? 1 : 0));
            if (state.HighPass is { } highPass && filter is not null)
                changes.Add(HardwareNotifications.Describe(HardwareSignal.QuadCastHighPass, highPass ? 1 : 0));
            ReportDeviceChanges(changes);
        }
        catch (Exception error) when (DeviceError(error))
        {
            var errors = new List<string> { error.Message };
            DisplayQuadSettings(await TryReadAsync(() => QuadCastController.ReadAsync(closing.Token), errors, new QuadSettings()),
                completed: true);
            Report(string.Join(" ", errors), error: true);
        }
        finally { quadWrites--; }
    });

    private void StartMonitoring(CancellationToken cancellation)
    {
        hardwareTimer.Tick += async (_, _) =>
        {
            var messages = hardwareNotifications.TakeReady(Environment.TickCount64);
            if (!hardwareNotifications.HasPending)
                hardwareTimer.Stop();
            if (messages.Length == 0)
                return;

            string message = string.Join(" ", messages.Select(item => item.Text));
            LastHardwareMessage = message;
            LastHardwareSpeechStatus = null;
            int? status = await SendToNvdaAsync(() => announcementPreferences.SelectText(messages), cancellation);
            if (LastHardwareMessage == message)
                LastHardwareSpeechStatus = status;
        };

        headsetReadTimer.Tick += async (_, _) =>
        {
            if (busy)
                return;
            headsetReadTimer.Stop();
            bool announce = announceHeadsetLink;
            announceHeadsetLink = false;
            await RefreshHeadsetStateAsync(announce);
        };
        UpdateQuadAnnouncements(quad, announce: false);
        UpdateQuadLighting();

        _ = Task.Run(() => CloudHeadset.ListenAsync(update => Post(() =>
        {
            if (update.Signal == HardwareSignal.HeadsetLink)
            {
                // Both the radio event and a reopened HID handle require a fresh read.
                announceHeadsetLink |= update.Announce;
                headsetReadTimer.Start();
                return;
            }
            bool announce = update.Announce && (!writingHeadset ||
                update.Signal is not (HardwareSignal.HeadsetMicrophone or HardwareSignal.HeadsetSidetone));
            Stage(update with { Announce = announce });
            ReflectHeadsetToggle(update);
        }, cancellation), cancellation), cancellation);

        _ = Task.Run(() => QuadCastController.ListenAsync((state, announce) => Post(() =>
        {
            DisplayQuadSettings(state);
            UpdateQuadAnnouncements(state, announce && !writingQuad);
        }, cancellation), cancellation), cancellation);

        _ = Task.Run(() => QuadCast.ListenAsync(update => Post(() =>
        {
            var current = update.Signal == HardwareSignal.QuadCastPattern
                ? quad with { Pattern = (QuadPolarPattern?)update.Value }
                : quad with { Muted = update.Value == 1 };
            DisplayQuadSettings(current with { Present = true });
            Stage(update with { Announce = !writingQuad });
        }, cancellation), cancellation), cancellation);

        WatchAudio(WindowsAudio.CloudName, AudioFlow.Playback, HardwareSignal.HeadsetVolume, HardwareSignal.HeadsetPlaybackMute);
        WatchAudio(WindowsAudio.CloudName, AudioFlow.Capture, HardwareSignal.HeadsetInput, HardwareSignal.HeadsetInputMute);
        WatchAudio(WindowsAudio.QuadCastName, AudioFlow.Capture, HardwareSignal.QuadCastInput, HardwareSignal.QuadCastInputMute);

        void WatchAudio(string model, AudioFlow flow, HardwareSignal level, HardwareSignal mute) =>
            _ = Task.Run(() => WindowsAudio.ListenAsync(model, flow, (state, announce) => Post(() =>
            {
                Stage(new(level, state?.Percent, announce));
                Stage(new(mute, Bit(state?.Muted), announce));
                (model == WindowsAudio.QuadCastName ? quadAudio : cloudAudio).UpdateLive(flow, state);
                UpdateDeviceTabs();
            }, cancellation), cancellation), cancellation);
    }

    private Task RefreshHeadsetStateAsync(bool announceLink) => WorkAsync("", async () =>
    {
        var state = await TryReadAsync(() => CloudHeadset.ReadAsync(closing.Token), [], new CloudState());
        DisplayCloud(state, announceLink: announceLink);
    });

    private void UpdateQuadAnnouncements(QuadSettings state, bool announce)
    {
        Stage(new(HardwareSignal.QuadCastPattern, state.Pattern is { } pattern ? (int)pattern : null, announce));
        Stage(new(HardwareSignal.QuadCastTouchMute, Bit(state.Muted), announce));
        Stage(new(HardwareSignal.QuadCastHighPass, Bit(state.HighPass), announce));
        if (state.Gain is int gain)
            Stage(new(HardwareSignal.QuadCastInput, gain, announce));
    }

    private void ReflectHeadsetToggle(HardwareUpdate change)
    {
        if (writingHeadset)
            return;

        bool? enabled = change.Value is int value ? value == 1 : null;
        if (change.Signal == HardwareSignal.HeadsetMicrophone)
        {
            cloud = cloud with { MicrophoneMuted = enabled };
            headsetMute.Display(enabled);
        }
        if (change.Signal == HardwareSignal.HeadsetSidetone)
        {
            cloud = cloud with { Sidetone = enabled };
            sidetone.Display(enabled);
        }
    }

    private void Stage(HardwareUpdate update)
    {
        hardwareNotifications.Accept(update, Environment.TickCount64);
        if (hardwareNotifications.HasPending && !hardwareTimer.Enabled)
            hardwareTimer.Start();
    }

    private void Post(Action action, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested)
            return;
        try
        {
            BeginInvoke(() =>
            {
                if (!cancellation.IsCancellationRequested)
                    action();
            });
        }
        catch (InvalidOperationException) when (cancellation.IsCancellationRequested || !IsHandleCreated) { }
    }

    private Task TestSpeechAsync() => WorkAsync("", async () =>
    {
        int? status = await SendToNvdaAsync(() => SpeechTest, closing.Token);
        if (status == 0)
            result.Text = T("Próba przekazana do NVDA.", "Test message sent to NVDA.");
        else
            Report(T($"Nie udało się przekazać próby do NVDA. Kod {status}.", $"Could not send the test message to NVDA. Code {status}."), error: true);
    });

    private async Task<int?> SendToNvdaAsync(Func<string> selectMessage, CancellationToken cancellation)
    {
        try
        {
            await speechTurn.WaitAsync(cancellation);
            try
            {
                string message = selectMessage();
                return message.Length == 0 ? null : await Task.Run(() => speaker.Speak(message), cancellation);
            }
            finally { speechTurn.Release(); }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 10; }
    }

    private async void ReportDeviceChanges(IReadOnlyList<HardwareMessage> changes, IReadOnlyList<string>? errors = null)
    {
        if (changes.Count == 0 && (errors is null || errors.Count == 0))
        {
            Report(T("Brak zmian do zapisania.", "No changes to save."));
            return;
        }

        result.Text = string.Join(" ", changes.Select(change => change.Text).Concat(errors ?? []));
        if (errors is { Count: > 0 })
            Announce(result, string.Join(" ", errors), true);

        var cancellation = closing.Token;
        string spoken = "";
        int? status = await SendToNvdaAsync(() => spoken = announcementPreferences.SelectText(changes), cancellation);
        if (status is > 0 && !cancellation.IsCancellationRequested)
            Announce(result, spoken, false);
    }

    private static int? Bit(bool? value) => value is bool bit ? bit ? 1 : 0 : null;

    private sealed record PatternOption(QuadPolarPattern Pattern)
    {
        public override string ToString() => QuadCastController.Label(Pattern);
    }
}
