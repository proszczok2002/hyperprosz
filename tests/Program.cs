using System.Buffers.Binary;
using System.Text;
using HyperProsz;
using Microsoft.Win32;
using static HyperProsz.UiText;

internal static class Program
{
    private static int passed;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            if (args is ["--immediate-toggles"])
            {
                ImmediateToggleAudit.Run();
                return 0;
            }
            if (args is ["--post-update", string language, string evidence])
            {
                PostUpdateAudit.Run(language == "en" ? UiLanguage.English : UiLanguage.Polish, evidence);
                return 0;
            }
            if (args is ["--window-shortcut", string fixture])
            {
                WindowShortcutAudit.Run(fixture);
                return 0;
            }
            if (args is ["--microphone-shortcut", string microphoneFixture])
            {
                WindowShortcutAudit.RunMicrophoneHardware(microphoneFixture);
                return 0;
            }
            if (args is ["--pattern-shortcut", string patternFixture])
            {
                WindowShortcutAudit.RunMicrophoneHardware(patternFixture, cyclePattern: true);
                return 0;
            }
            if (args is ["--update-timer"])
            {
                UpdateAudit.RunBackgroundTimer();
                return 0;
            }
            if (args is ["--update-audit" or "--published-update" or "--update-download" or "--published-download",
                string previous, string candidate, string folder])
            {
                UpdateAudit.RunAsync(previous, candidate, folder,
                    published: args[0] is "--published-update" or "--published-download",
                    downloadOnly: args[0] is "--update-download" or "--published-download").GetAwaiter().GetResult();
                return 0;
            }
            if (args.Contains("--quad-listen"))
            {
                ListenForTouch().GetAwaiter().GetResult();
                return 0;
            }
            if (args.Contains("--nvda-feedback") || args.Contains("--headset-nvda") ||
                args.Contains("--nvda-filter") || args.Contains("--nvda-default-volume"))
            {
                LiveFeedbackCheck.Run(headsetOnly: args.Contains("--headset-nvda"), filterOnly: args.Contains("--nvda-filter"),
                    defaultVolume: args.Contains("--nvda-default-volume"));
                return 0;
            }
            if (args.Contains("--quad-verify"))
            {
                VerifyQuadAsync().GetAwaiter().GetResult();
                return 0;
            }
            if (args is ["--quad-panel-hardware"])
            {
                QuadPanelAudit.CheckHardwareAsync().GetAwaiter().GetResult();
                return 0;
            }
            if (args.Contains("--quad-settings"))
            {
                Console.WriteLine(QuadCastController.ReadAsync(CancellationToken.None).GetAwaiter().GetResult());
                return 0;
            }
            ProtocolChecks();
            NotificationChecks();
            PreferenceChecks();
            StartupChecks();
            UpdateChecks();
            ProfileChecks();
            AccessibilityChecks();
            if (args.Contains("--hardware"))
                Task.Run(() => HardwareChecks(args.Contains("--verify-writes"))).GetAwaiter().GetResult();
            Console.WriteLine($"Sprawdzenia zakończone. Wynik {passed}/{passed}.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void ProtocolChecks()
    {
        byte[] poll = CloudProtocol.Read(CloudRead.Battery);
        Check(poll.Length == 64 && poll.AsSpan(0, 6).SequenceEqual(new byte[] { 12, 2, 3, 1, 0, 6 }),
            "Format odczytu baterii");
        Check(poll.Skip(6).All(value => value == 0), "Wypełnienie raportu zerami");
        Check(CloudProtocol.IsReply(poll, CloudRead.Battery), "Nagłówek odpowiedzi baterii");
        Check(!CloudProtocol.IsReply(poll, CloudRead.Charging) &&
              !CloudProtocol.IsReply(poll.AsSpan(0, 5), CloudRead.Battery), "Filtrowanie obcych i uciętych raportów");
        Check(CloudProtocol.Battery(0) == 0 && CloudProtocol.Battery(100) == 100 &&
              CloudProtocol.Battery(101) is null && CloudProtocol.Battery(255) is null, "Granice baterii");
        Check(CloudProtocol.Flag(0) == false && CloudProtocol.Flag(1) == true && CloudProtocol.Flag(255) is null,
            "Trójstan odczytu przełącznika");
        Check(CloudProtocol.Set(CloudSwitch.VoicePrompts, false)[5] == 0x0b &&
              CloudProtocol.Set(CloudSwitch.Sidetone, true)[6] == 1 &&
              CloudProtocol.Readback(CloudSwitch.MicrophoneMute) == CloudRead.MicrophoneMute, "Przełączniki słuchawek");
        byte[] timer = CloudProtocol.AutoOff(1800);
        Check(timer[5] == 0x4a && timer[6] == 7 && timer[7] == 8 &&
              CloudProtocol.Seconds(timer) == 1800 && CloudProtocol.Seconds(CloudProtocol.AutoOff(0)) == 0,
              "Czas 30 minut i tryb Nigdy");
        Expect<ArgumentOutOfRangeException>(() => CloudProtocol.AutoOff(31_424), "Odrzucenie niestandardowego zapisu czasu");
        Expect<ArgumentOutOfRangeException>(() => CloudProtocol.Set((CloudSwitch)0x99, true), "Odrzucenie obcego polecenia");
        decimal[] gains = [-8, -2.5m, -1, 0, 0, 0.25m, 1, 2, 3, 8];
        byte[][] bands = CloudProtocol.Equalizer(gains);
        Check(bands.Length == 10 && bands.Select((report, index) =>
            report.Length == 64 && report[5] == 0x5f && report[6] == index &&
            BinaryPrimitives.ReadInt16BigEndian(report.AsSpan(7)) == gains[index] * 100 &&
            report[9] == (index == 9 ? 1 : 0)).All(value => value), "Kolejność, znak i zatwierdzenie 10 pasm EQ");
        Expect<ArgumentException>(() => CloudProtocol.Equalizer([1, 2]), "Odrzucenie niepełnego profilu");
        gains[0] = -8.01m;
        Expect<ArgumentOutOfRangeException>(() => CloudProtocol.Equalizer(gains), "Odrzucenie pasma poza zakresem");
        Check(QuadCast.ParseMute([0x77, 6, 1]) == true && QuadCast.ParseMute([0x77, 6, 0]) == false &&
              QuadCast.ParseMute([0x77, 6, 2]) is null && QuadCast.ParseMute([0x77, 5, 1]) is null &&
              QuadCast.ParseMute([0x77, 6]) is null, "Odczyt zdarzenia dotyku QuadCast 2");
        Check(WindowsAudio.Matches("Mikrofon (HyperX QuadCast 2)", WindowsAudio.QuadCastName) &&
             !WindowsAudio.Matches("Mikrofon (HyperX QuadCast 2 S)", WindowsAudio.QuadCastName) &&
             !WindowsAudio.Matches("Głośniki (HyperX Cloud III Wireless)", WindowsAudio.CloudName),
             "Dokładne dopasowanie urządzeń audio");
    }

    private static void NotificationChecks()
    {
        Check(CloudProtocol.ParseEvent([0x0d, 2, 3, 0, 3, 1]) == new HardwareUpdate(HardwareSignal.HeadsetMicrophone, 1) &&
            CloudProtocol.ParseEvent([0x0d, 2, 3, 0, 5, 0]) == new HardwareUpdate(HardwareSignal.HeadsetSidetone, 0) &&
            CloudProtocol.ParseEvent([0x0d, 2, 3, 0, 1, 85]) is null, "Znane zdarzenia słuchawek i cisza przy zwykłym odczycie baterii");
        Check(QuadCast.ParseEvent([0x77, 0x05, 2]) == new HardwareUpdate(HardwareSignal.QuadCastPattern, 2) &&
            QuadCast.ParseEvent([0x77, 0x06, 1]) == new HardwareUpdate(HardwareSignal.QuadCastTouchMute, 1) &&
            QuadCast.ParseEvent([0x77, 0x05, 4]) is null, "Raporty charakterystyki i wyciszenia QuadCast 2");
        var (lightHeader, lightData) = QuadCastLighting.OffReports();
        Check(lightHeader is [0, 0x04, 0xf2, 0, 0, 0, 0, 0, 0, 1, ..] && lightHeader.Length == 65 &&
            lightData is [0, 0x81, 0, 0, 0, 0x81, ..] && lightData.Length == 65 && lightData.Skip(6).All(value => value == 0),
            "Dwa raporty wygaszenia LED tylko dla kontrolera QuadCast 2");
        Check(QuadCastController.ReadValue([0x77, 0x85, 2], 0x85) == 2 &&
            QuadCastController.ReadValue([0, 0x77, 0x88, 85], 0x85) is null, "Filtrowanie odpowiedzi QuadCast 2 według polecenia");

        var notes = new HardwareNotifications();
        notes.Accept(new(HardwareSignal.QuadCastInput, 85, false), 0);
        Check(!notes.HasPending, "Stan początkowy bez komunikatu");
        notes.Accept(new(HardwareSignal.QuadCastInput, 84), 100);
        notes.Accept(new(HardwareSignal.QuadCastInput, 83), 200);
        notes.Accept(new(HardwareSignal.QuadCastInput, 83), 230);
        notes.Accept(new(HardwareSignal.QuadCastTouchMute, 1), 240);
        Check(notes.TakeReady(240).Select(message => message.Text).SequenceEqual(["QuadCast 2 wyciszony sprzętowo."]),
            "Natychmiastowe wyciszenie nie czeka na poziom");
        Check(notes.TakeReady(519).Length == 0 && notes.TakeReady(520).Select(message => message.Text)
            .SequenceEqual(["Poziom mikrofonu 83 procent."]), "Jedna końcowa wartość po szybkiej zmianie");
        notes.Accept(new(HardwareSignal.QuadCastPattern, 2), 600);
        notes.Accept(new(HardwareSignal.QuadCastPattern, 2), 610);
        Check(notes.TakeReady(610).Select(message => message.Text).SequenceEqual(["Charakterystyka. Stereo."]),
            "Jedna nazwana charakterystyka po jednakowych raportach");
        notes.Accept(new(HardwareSignal.QuadCastInput, 81), 800);
        notes.Accept(new(HardwareSignal.QuadCastInput, 81, false), 830);
        Check(!notes.HasPending, "Własny zapis Windows nie dubluje komunikatu");
        Check(HardwareNotifications.Describe(HardwareSignal.HeadsetMicrophone, 1).Text == "Mikrofon wyciszony sprzętowo." &&
            HardwareNotifications.Describe(HardwareSignal.QuadCastTouchMute, 0).Text == "QuadCast 2 odciszony sprzętowo." &&
            HardwareNotifications.Describe(HardwareSignal.HeadsetInputMute, 1).Text == "Mikrofon wyciszony w Windows.",
            "Polska mowa rozróżnia QuadCast 2, słuchawki i wyciszenie Windows");
        SetLanguage(UiLanguage.English);
        try
        {
            Check(HardwareNotifications.Describe(HardwareSignal.QuadCastTouchMute, 1).Text == "QuadCast 2 muted on the device." &&
                HardwareNotifications.Describe(HardwareSignal.HeadsetInput, 90).Text == "Microphone level 90 percent." &&
                HardwareNotifications.Describe(HardwareSignal.HeadsetVolume, 34).Text == "Volume 34 percent.",
                "Krótka angielska mowa o wyciszeniu i poziomach");
        }
        finally { SetLanguage(UiLanguage.Polish); }
    }

    private static void PreferenceChecks()
    {
        HardwareMessage[] batch =
        [
            HardwareNotifications.Describe(HardwareSignal.HeadsetVolume, 34),
            HardwareNotifications.Describe(HardwareSignal.HeadsetSidetone, 1),
            HardwareNotifications.Describe(HardwareSignal.QuadCastPattern, 2),
            HardwareNotifications.Describe(HardwareSignal.QuadCastInput, 85)
        ];
        var preferences = new AnnouncementPreferences(excluded: [HardwareSignal.HeadsetSidetone, HardwareSignal.QuadCastInput]);
        const string expected = "Głośność 34 procent. Charakterystyka. Stereo.";
        Check(preferences.SelectText(batch) == expected, "Osobne filtrowanie podsłuchu i poziomu QuadCast 2");
        Check(preferences.WithEnabled(false).SelectText(batch) == "", "Wyłączenie globalne zatrzymuje automatyczną mowę");

        var defaultAnnouncements = new AnnouncementPreferences();
        Check(Enum.GetValues<HardwareSignal>().Count(defaultAnnouncements.Includes) == 5 &&
              defaultAnnouncements.Includes(HardwareSignal.QuadCastInput) && defaultAnnouncements.Includes(HardwareSignal.QuadCastPattern) &&
              defaultAnnouncements.Includes(HardwareSignal.QuadCastTouchMute) && defaultAnnouncements.Includes(HardwareSignal.QuadCastInputMute) &&
              defaultAnnouncements.Includes(HardwareSignal.QuadCastHighPass),
              "Domyślnie wyłączone wszystkie komunikaty słuchawek, włączone pięć QuadCast 2");

        string directory = Path.Combine(AppContext.BaseDirectory, $"portable-check-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "config.ini");
        string legacy = Path.Combine(directory, "komunikaty.json");
        try
        {
            var defaults = AppSettings.LoadOrCreate(path);
            Check(File.Exists(path) && defaults.Language == UiLanguage.Polish && defaults.Theme == AppTheme.Dark &&
                  !defaults.StartWithWindows && defaults.ApplyDeviceChangesImmediately, "Pierwsze uruchomienie tworzy przenośny config.ini");
            Check(!defaults.QuadCastLightsOff, "QuadCast 2 pozostawia fabryczne podświetlenie przy pierwszym uruchomieniu");
            Check(!defaults.ToggleWindowShortcut && File.ReadAllText(path).Contains("ToggleWindowShortcut=false", StringComparison.Ordinal),
                "Nowy przenośny INI domyślnie wyłącza Ctrl+Shift+F11");
            Check(!defaults.ToggleMicrophoneShortcut && File.ReadAllText(path).Contains("ToggleMicrophoneShortcut=false", StringComparison.Ordinal),
                "Nowy skrót QuadCast 2 jest domyślnie wyłączony");
            Check(defaults.EnabledShortcuts().Count == 0 &&
                  defaults.MicrophonePatternShortcutKeys.ToString() == "Ctrl+Shift+F8",
                "Domyślna kombinacja charakterystyki jest zapisana i wymaga włączenia");
            Check(File.ReadAllText(path).Contains("HeadsetVolume=false", StringComparison.Ordinal) &&
                  !Directory.EnumerateFiles(directory, "*.tmp").Any(), "Jawne ustawienie i zapis atomowy w katalogu EXE");
            var lastUpdate = DateTimeOffset.UtcNow.AddDays(-2);
            var selected = new AppSettings
            {
                Language = UiLanguage.English, Theme = AppTheme.Light, StartWithWindows = true,
                AutomaticUpdates = false, UpdateIntervalMinutes = 30, LastUpdateCheck = lastUpdate,
                ApplyDeviceChangesImmediately = false, ToggleWindowShortcut = true, ToggleMicrophoneShortcut = true, QuadCastLightsOff = true,
                CycleMicrophonePatternShortcut = true,
                WindowShortcutKeys = new(ShortcutModifiers.Alt | ShortcutModifiers.Ctrl, Keys.A),
                MicrophoneMuteShortcutKeys = new(ShortcutModifiers.Ctrl | ShortcutModifiers.Shift, Keys.F9),
                MicrophonePatternShortcutKeys = new(ShortcutModifiers.Win | ShortcutModifiers.Shift, Keys.D3),
                Announcements = preferences.WithEnabled(false)
            };
            selected.Save(path);
            var saved = AppSettings.LoadOrCreate(path);
            Check(saved.Language == UiLanguage.English && saved.Theme == AppTheme.Light &&
                  saved.StartWithWindows, "Ponowny odczyt języka, motywu i autostartu");
            Check(!saved.AutomaticUpdates && saved.UpdateIntervalMinutes == 30 && saved.LastUpdateCheck == lastUpdate,
                "Ponowny odczyt ustawień i czasu sprawdzenia aktualizacji");
            Check(!saved.ApplyDeviceChangesImmediately, "Ręczny tryb stosowania zmian zachowany w przenośnym INI");
            Check(saved.EnabledShortcuts().SequenceEqual(selected.EnabledShortcuts()),
                "Trzy niezależne kombinacje przetrwały zapis w przenośnym INI");
            Check(saved.QuadCastLightsOff, "Wygaszanie zachowane w przenośnym INI");
            Check(!saved.Announcements.Enabled && saved.Announcements.WithEnabled(true).SelectText(batch) == expected,
                "Przełącznik globalny i ręcznie włączona głośność przetrwały ponowny odczyt");
            File.Delete(path);
            File.WriteAllText(legacy, """{"Enabled":false,"Excluded":["HeadsetSidetone","QuadCastInput","Unknown"]}""");
            var migrated = AppSettings.LoadOrCreate(path, legacy).Announcements;
            Check(!migrated.Enabled && !migrated.Includes(HardwareSignal.HeadsetVolume) &&
                  !migrated.Includes(HardwareSignal.HeadsetSidetone) && !migrated.Includes(HardwareSignal.QuadCastInput) &&
                  migrated.Includes(HardwareSignal.QuadCastPattern) && File.Exists(legacy),
                  "Migracja dawnych wyborów, wyłączenie głośności i zachowany plik źródłowy");
            File.WriteAllLines(path, ["[INTERFACE]", "LANGUAGE=Auto", "THEME=System", "[nvda]", "HeadsetVolume=true", "QuadCastInput=invalid"]);
            var partial = AppSettings.LoadOrCreate(path, legacy);
            Check(partial.EnabledShortcuts().Count == 0 && partial.WindowShortcutKeys.ToString() == "Ctrl+Shift+F11" &&
                  partial.MicrophoneMuteShortcutKeys.ToString() == "Ctrl+Shift+F10",
                "Starszy INI zachowuje poprzednie kombinacje i domyślne stany włączenia");
            File.AppendAllLines(path, ["[Shortcuts]", "MicrophonePattern=Shift+Ctrl+F9", "Window=F12"]);
            var custom = AppSettings.Read(path);
            Check(custom.MicrophonePatternShortcutKeys.ToString() == "Ctrl+Shift+F9" &&
                  custom.WindowShortcutKeys == partial.WindowShortcutKeys && KeyboardShortcut.Parse("Ctrl+F12") is null,
                "Kolejność modyfikatorów jest obojętna, a błędny wpis przywraca domyślną kombinację");
            var patterns = Enum.GetValues<QuadPolarPattern>();
            Check(patterns.Select(QuadCastController.NextPattern).SequenceEqual(patterns.Skip(1).Append(patterns[0])),
                "Skrót charakterystyki przechodzi przez cztery pozycje i wraca do pierwszej");
            Check(!partial.QuadCastLightsOff, "Starszy INI pozostawia fabryczne podświetlenie");
            Check(partial.Language == UiLanguage.System && partial.Theme == AppTheme.System && partial.Announcements.Enabled && partial.ApplyDeviceChangesImmediately &&
                  partial.Announcements.Includes(HardwareSignal.HeadsetVolume) && partial.Announcements.Includes(HardwareSignal.QuadCastInput) &&
                  !partial.Announcements.Includes(HardwareSignal.HeadsetMicrophone) && !partial.Announcements.Includes(HardwareSignal.HeadsetInput),
                  "Wielkość liter, brakujące pola i pierwszeństwo istniejącego config.ini");

            Check(new AppSettings().UpdateIntervalMinutes == 5, "Domyślny odstęp pięciu minut");
            foreach (var (days, minutes) in new[] { (0, 5), (1, 1440), (7, 10080), (30, 43200) })
            {
                File.WriteAllLines(path, ["[Updates]", $"IntervalDays={days}", "Automatic=false"]);
                var existing = AppSettings.Read(path);
                Check(existing.UpdateIntervalMinutes == minutes && !existing.AutomaticUpdates,
                    $"Zgodność z INI 1.0. {days} dni daje {minutes} minut");
            }
            File.WriteAllLines(path, ["[Updates]", "IntervalDays=7", "IntervalMinutes=15"]);
            Check(AppSettings.Read(path).UpdateIntervalMinutes == 15, "Minuty mają pierwszeństwo przed starym ustawieniem");
            File.WriteAllLines(path, ["[Updates]", "IntervalMinutes=0"]);
            Check(AppSettings.Read(path).UpdateIntervalMinutes == 5, "Nieprawidłowy odstęp przywraca pięć minut");
        }
        finally
        {
            File.Delete(path);
            File.Delete(legacy);
            Directory.Delete(directory);
        }

        Check(CloudHeadset.WindowsInputUnmuteProblem(new(0x06be, true, MicrophoneMuted: true)) is not null &&
            CloudHeadset.WindowsInputUnmuteProblem(new(0x06be, true, MicrophoneMuted: null)) is not null &&
            CloudHeadset.WindowsInputUnmuteProblem(new(0x06be, true, MicrophoneMuted: false)) is null,
            "Odciszenie Windows sprawdza niezależny stan sprzętowy słuchawek");
    }

    private static void StartupChecks()
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "portable app", "hyperprosz.exe");
        string other = Path.Combine(AppContext.BaseDirectory, "other app", "hyperprosz.exe");
        string command = WindowsStartup.Command(executable);
        Check(command == $"\"{executable}\" --startup", "Autostart cytuje pełną ścieżkę ze spacjami");
        string path = $@"Software\HyperProsz.Checks-{Guid.NewGuid():N}";
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            WindowsStartup.Save(key, executable, enabled: true, () =>
                Check((string?)key.GetValue(WindowsStartup.EntryName) == command, "Włączenie opcjonalnego startu w zasobniku"));
            Expect<IOException>(() => WindowsStartup.Save(key, other, true, () => throw new IOException("Test")), "Błąd zapisu INI");
            Check((string?)key.GetValue(WindowsStartup.EntryName) == command, "Błąd zapisu ustawień przywraca wcześniejszy autostart");
            WindowsStartup.Save(key, other, enabled: false, () => { });
            Check((string?)key.GetValue(WindowsStartup.EntryName) == command, "Wyłączenie w innej kopii nie usuwa wpisu tej kopii");
            WindowsStartup.Save(key, executable, enabled: false, () => { });
            Check(key.GetValue(WindowsStartup.EntryName) is null, "Wyłączenie autostartu usuwa własny wpis");
        }
        finally { Registry.CurrentUser.DeleteSubKey(path, throwOnMissingSubKey: false); }
    }

    private static void UpdateChecks()
    {
        const string hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var before = new Version(0, 9, 0, 0);
        var current = new Version(1, 0, 0, 0);
        byte[] metadata = UpdateAudit.Metadata("v1.0", 1234, hash);
        var release = UpdateService.ParseRelease(metadata, before)!;
        Check(release.Version == current && release.Sha256 == hash, "Stabilny tag v1.0 i suma SHA-256 z GitHuba");
        Check(UpdateService.ParseRelease(metadata, current) is null &&
            UpdateService.ParseRelease(UpdateAudit.Metadata("v1.0.0", 1234, hash), current) is null &&
            UpdateService.ParseRelease(metadata, new Version(1, 1, 0, 0)) is null, "Brak powtórnej propozycji i cofania wersji");
        Check(UpdateService.ParseRelease(UpdateAudit.Metadata("v1.0.1", 1234, hash), current)?.Version ==
            new Version(1, 0, 1, 0), "Następne wydanie poprawkowe ma pierwszeństwo");
        Expect<InvalidDataException>(() => UpdateService.ParseRelease(UpdateAudit.Metadata("v1.0", 1234, hash, prerelease: true), before),
            "Odrzucenie wersji beta");
        Expect<InvalidDataException>(() => UpdateService.ParseRelease(UpdateAudit.Metadata("v1.0", 1234, new string('?', 64)), before),
            "Odrzucenie błędnej sumy w opisie");
        Expect<InvalidDataException>(() => UpdateService.ParseRelease(UpdateAudit.Metadata("v1.0", 1234, hash, "https://example.org/hyperprosz.exe"), before),
            "Odrzucenie adresu spoza repozytorium");
        var now = DateTimeOffset.UtcNow;
        var weekly = new AppSettings { UpdateIntervalMinutes = 10080, LastUpdateCheck = now.AddDays(-2) };
        Check(new AppSettings().TimeUntilNextUpdateCheck(now) == TimeSpan.Zero &&
            weekly.TimeUntilNextUpdateCheck(now) == TimeSpan.FromDays(5) &&
            weekly.TimeUntilNextUpdateCheck(now.AddDays(5)) == TimeSpan.Zero,
            "Pierwsza kontrola i odstęp zapisany w minutach");
        var frequent = new AppSettings { LastUpdateCheck = now.AddMinutes(-8) };
        Check(frequent.TimeUntilNextUpdateCheck(now, now.AddMinutes(-1)) == TimeSpan.FromMinutes(4) &&
            (frequent with { LastUpdateCheck = now.AddDays(1) }).TimeUntilNextUpdateCheck(now, now) == TimeSpan.FromMinutes(5),
            "Ponowna próba offline po odstępie także po cofnięciu zegara");
        Check(ProductInfo.FormatReleaseVersion(new Version(1, 0, 1, 0)) == "1.01",
            "Tag v1.0.1 wyświetla nazwę wersji 1.01");
        Check(release.NotesFor(false) == "• Nowy zasobnik" && release.NotesFor(true) == "• New notification area",
            "Polski i angielski opis zmian z tego samego wydania");
    }

    private static void ProfileChecks()
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"profile-test-{Guid.NewGuid():N}.json");
        try
        {
            decimal[] expected = [0, 2.5m, -0.75m, 1, 2, 3, 4, -5, 6, -8];
            EqualizerProfile.Save(path, expected);
            Check(EqualizerProfile.Read(path).Gains.SequenceEqual(expected), "Zapis i odczyt profilu EQ");
            EqualizerProfile.Save(path, new decimal[10]);
            Check(EqualizerProfile.Read(path).Gains.All(value => value == 0), "Zastąpienie wcześniejszego profilu");
            File.WriteAllText(path, """{"Version":2,"Gains":[0,0,0,0,0,0,0,0,0,0]}""");
            Expect<InvalidDataException>(() => EqualizerProfile.Read(path), "Odrzucenie obcego formatu profilu");
        }
        finally { File.Delete(path); }
    }

    private static void AccessibilityChecks()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        CheckInterface(UiLanguage.Polish);
        CheckInterface(UiLanguage.English);
        foreach (UiLanguage language in new[] { UiLanguage.Polish, UiLanguage.English })
        {
            SetLanguage(language);
            foreach (AppTheme theme in Enum.GetValues<AppTheme>())
            {
                AppAppearance.ConfigureNative(theme);
                using var settings = new SettingsDialog(new AppSettings { Theme = theme });
                using var notes = new UpdateCompletedDialog(theme, ProductInfo.InstalledReleaseNotes());
                var notesField = Descendants(notes).OfType<TextBox>().Single();
                Check(notesField.ReadOnly && notesField.TabStop && !string.IsNullOrWhiteSpace(notesField.AccessibilityObject.Name) &&
                    settings.AcceptButton is Button { TabStop: true } && settings.CancelButton is Button { TabStop: true } &&
                    notes.CancelButton is Button { TabStop: true } &&
                    (theme != AppTheme.Light || notesField.BackColor == SystemColors.Window),
                    $"Odczyt i przyciski w obu oknach, język {language}, motyw {theme}");
            }
        }
        SetLanguage(UiLanguage.Polish);
        AppAppearance.ConfigureNative(AppTheme.Light);
        using var hardwareToggle = new DeviceCheckBox("Próba sprzętu");
        var requests = new List<bool>();
        hardwareToggle.Edited += () => requests.Add(hardwareToggle.Checked);
        hardwareToggle.Display(true);
        hardwareToggle.Display(false);
        hardwareToggle.Checked = true;
        hardwareToggle.Display(null);
        Check(requests.SequenceEqual([true]) && !hardwareToggle.Enabled &&
            hardwareToggle.CheckState == CheckState.Indeterminate,
            "Tylko działanie użytkownika wywołuje zapis, a odczyt urządzenia i brak odczytu są bezpieczne");
        int? shown = null;
        var field = new DeviceEdit<int>(value => shown = value);
        field.Display(20);
        field.Edit(30);
        Check(field.BeginWrite() == 30, "Zapis bierze wartość zmienioną przez użytkownika");
        field.Edit(20);
        field.Display(20);
        field.Display(30, completed: true);
        Check(shown == 20 && field.BeginWrite() == 20, "Odczyt starszego zapisu zachowuje najnowszą zmianę");
        field.Display(20, completed: true);
        field.Edit(40);
        field.Display(null);
        field.Display(20);
        Check(shown == 20 && field.BeginWrite() is null, "Odłączenie urządzenia czyści oczekującą zmianę");
        using var light = new SettingsDialog(new AppSettings { Theme = AppTheme.Light });
        Check(light.BackColor == SystemColors.Control && light.ForeColor == SystemColors.ControlText,
            "Jasny motyw korzysta z kolorów Windows");
    }

    private static void CheckInterface(UiLanguage language)
    {
        SetLanguage(language);
        AppAppearance.ConfigureNative(AppTheme.Dark);
        string lang = language == UiLanguage.Polish ? "PL" : "EN";
        using var form = new MainForm(startHardware: false);
        form.CreateControl();
        Check(form.Text == ProductInfo.Caption && form.AccessibilityObject.Name == ProductInfo.Caption &&
            form.TrayStatus().StartsWith(ProductInfo.Caption, StringComparison.Ordinal) &&
            form.Icon?.Handle == ProductInfo.ApplicationIcon.Handle,
            $"Wersja w nazwie okna i mowie zasobnika oraz wspólna ikona, {lang}");
        var tabs = Descendants(form).OfType<TabControl>().Single();
        Check(tabs.TabPages.Count == 0, $"Brak kart przy braku urządzeń, {lang}");
        var linkedHeadset = new CloudState(0x06be, true, 83, 1, true, false, true, 1800);
        var connectedMic = new QuadSettings(QuadPolarPattern.Stereo, true, 85) { Present = true };
        form.DisplayCloud(linkedHeadset);
        Check(tabs.TabPages.Count == 2 && tabs.TabPages[1].Text == T("Korektor słuchawek", "Headset equalizer"),
            $"Dwie karty słuchawek, {lang}");
        tabs.SelectedIndex = 1;
        var equalizer = tabs.SelectedTab;
        form.DisplayQuadSettings(connectedMic);
        Check(tabs.TabPages.Count == 4 && tabs.SelectedTab == equalizer,
            $"Dołączenie mikrofonu zachowuje kartę i kolejność, {lang}");
        form.DisplayCloud(new(0x06be, false));
        Check(tabs.TabPages.Count == 2 && tabs.TabPages[0].Text == T("Ustawienia mikrofonu", "Microphone settings"),
            $"Po rozłączeniu słuchawek zostają tylko karty mikrofonu, {lang}");
        var soundPage = tabs.SelectedTab = tabs.TabPages[1];
        form.DisplayCloud(linkedHeadset);
        Check(tabs.TabPages.Count == 4 && tabs.SelectedTab == soundPage,
            $"Ponownie wykryte słuchawki wracają bez zmiany strony mikrofonu, {lang}");
        form.DisplayQuadSettings(new());
        Check(tabs.TabPages.Count == 2, $"Po odłączeniu QuadCast zostają tylko słuchawki, {lang}");
        form.DisplayCloud(new());
        Check(tabs.TabPages.Count == 0, $"Usunięcie ostatniego urządzenia chowa wszystkie karty, {lang}");
        form.DisplayCloud(linkedHeadset);
        form.DisplayQuadSettings(connectedMic);
        var complete = Descendants(form).ToArray();
        Check(NativeTabAudit.HasNativeHeaders(tabs, [T("Ustawienia słuchawek", "Headset settings"),
            T("Korektor słuchawek", "Headset equalizer"), T("Ustawienia mikrofonu", "Microphone settings"),
            T("Ustawienia dźwięku mikrofonu", "Microphone sound settings")]),
            $"Natywne nazwy, role i wybór czterech zakładek dostępne dla czytnika, {lang}");
        Check(form.BackColor == (SystemInformation.HighContrast ? SystemColors.Control : AppAppearance.DarkSurface) &&
            form.ForeColor == (SystemInformation.HighContrast ? SystemColors.ControlText : AppAppearance.DarkText),
            $"Paleta XMLatora i poszanowanie wysokiego kontrastu, {lang}");
        var namedInputs = complete.Where(control => control is Button or CheckBox or ComboBox or NumericUpDown or TextBox).ToArray();
        foreach (var control in namedInputs)
        {
            if (string.IsNullOrWhiteSpace(control.AccessibilityObject.Name) || !control.TabStop)
                throw new InvalidOperationException($"Brak dostępnej nazwy lub miejsca w obiegu Tab. Typ {control.GetType().Name}, tekst {control.Text}.");
        }
        Check(namedInputs.Length >= 30, $"Nazwy dostępności i TabStop dla {namedInputs.Length} pól, {lang}");
        var live = complete.OfType<CheckBox>().Single(check => check.AccessibleName == T("Stosuj zmiany ustawień w locie",
            "Apply device settings as you change them"));
        Check(complete.OfType<DeviceCheckBox>().Count() == 8 && live.Checked && live.Parent == tabs.Parent &&
            live.TabIndex + 1 == tabs.TabIndex && live.AccessibilityObject.Name == T("Stosuj zmiany ustawień w locie",
                "Apply device settings as you change them"),
            $"Nazwane i domyślne stosowanie w locie w obiegu Tab przed zakładkami, {lang}");
        live.Checked = false;
        Check(!form.Settings.ApplyDeviceChangesImmediately, $"Przełącznik w głównym oknie ustawia tryb ręczny, {lang}");
        Check(complete.OfType<TextBox>().All(box => box.ReadOnly), "Odczyty statusu mają pole tekstowe tylko do odczytu");

        var common = form.MainMenuStrip!.Items.Cast<ToolStripItem>().Select(item => item.Text)
            .Concat(complete.OfType<Button>().Where(button => !IsInTab(button)).Select(button => button.Text));
        foreach (TabPage page in tabs.TabPages)
        {
            var pageControls = Descendants(page).ToArray();
            var mnemonics = common.Concat(pageControls.Where(control => control is Label or Button or CheckBox)
                    .Select(control => control.Text)).Select(Mnemonic).Where(value => value != '\0').ToArray();
            Check(mnemonics.Distinct().Count() == mnemonics.Length, $"Brak kolizji klawiszy Alt w karcie {page.Text}");
            Check(pageControls.GroupBy(control => control.Parent)
                .All(group => group.Where(IsTabInput).Select(control => control.TabIndex).Distinct().Count()
                    == group.Count(IsTabInput)), $"Kolejność Tab w karcie {page.Text}");
        }
        var shortcuts = form.MainMenuStrip.Items.OfType<ToolStripMenuItem>()
            .SelectMany(item => item.DropDownItems.OfType<ToolStripMenuItem>()).Select(item => item.ShortcutKeys).ToArray();
        Check(shortcuts.Contains(Keys.F5) && shortcuts.Contains(Keys.F1) && shortcuts.Contains(Keys.F7) &&
              shortcuts.Contains(Keys.Control | Keys.O), "Skróty F5, F7, F1 i Ctrl+O w menu");

        var apply = complete.OfType<Button>().Single(button => button.AccessibleName == T("Zastosuj ustawienia słuchawek", "Apply headset settings"));
        var battery = complete.OfType<TextBox>().Single(box => box.AccessibleName == T("Stan słuchawek", "Headset status"));
        var time = complete.OfType<ComboBox>().Single(box => box.AccessibleName == T("Wyłącz po bezczynności", "Power off when idle"));
        form.DisplayCloud(new());
        Check(!apply.Enabled && battery.Text.Contains(T("Podłącz odbiornik", "Connect the Cloud")), "Tryb bez odbiornika");
        Check(form.TrayStatus().Contains(T("Brak bieżącego odczytu połączenia.", "Connection status unavailable.")) &&
            !form.TrayStatus().Contains(T("Rozłączone.", "Disconnected.")),
            $"Brak odczytu nie jest rozłączeniem w menu zasobnika, {lang}");
        form.DisplayCloud(new(0x06be, false));
        Check(!apply.Enabled && battery.Text.Contains(T("Włącz słuchawki", "Turn on the headset")), "Odbiornik bez aktywnego połączenia");
        Check(form.TrayStatus().Contains(T("Rozłączone.", "Disconnected.")),
            $"Potwierdzone rozłączenie otrzymuje własny stan, {lang}");
        form.DisplayCloud(new(0x06be, true, 83, 1, true, false, true, 1800));
        form.DisplayQuadSettings(connectedMic);
        Check(form.TrayStatus().Contains(T("Połączone. Bateria 83 procent.", "Connected. Battery 83 percent.")) &&
              form.TrayFocusStatus() == T("Słuchawki połączone. Bateria 83 procent. QuadCast 2. Stereo.",
                "Headset connected. Battery 83 percent. QuadCast 2. Stereo."),
            $"Na fokusie tylko połączenie, bateria i charakterystyka, {lang}");
        Check(apply.Enabled && battery.Text.Contains("83%") && battery.Text.Contains(T("Ładowanie", "Charging")) &&
            time.Text == T("30 minut", "30 minutes"), "Stan połączonych słuchawek i dostępność zapisu");
        var pending = (Dictionary<HardwareSignal, Func<Task>>)typeof(MainForm)
            .GetField("liveChanges", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(form)!;
        live.Checked = true;
        var eq = Descendants(tabs.TabPages[1]).ToArray();
        var preset = eq.OfType<ComboBox>().Single();
        var bands = eq.OfType<NumericUpDown>().ToArray();
        Check(pending.Count == 0, $"Odczyt i włączenie trybu bez samoczynnego zapisu, {lang}");
        preset.SelectedIndex = 1;
        bands[0].Value = 4m;
        Check(bands.Take(4).Select(band => band.Value).SequenceEqual([4m, 4m, 3m, 1m]) &&
            pending.Keys.SequenceEqual([HardwareSignal.HeadsetEqualizer]),
            $"Profil i kolejne zmiany pasm czekają na jedno wysłanie razem, {lang}");
        live.Checked = false;
        preset.SelectedIndex = 2;
        Check(bands[0].Value == -3m && pending.Count == 0,
            $"Tryb ręczny pozostawia profil w edytorze i wstrzymuje oczekujące wysłanie, {lang}");
        Check(complete.OfType<NumericUpDown>().Count(box => box.AccessibleName?.StartsWith(T("Pasmo ", "Band ")) == true &&
            box.Minimum == -8 && box.Maximum == 8 && box.DecimalPlaces == 2) == 10, "Dziesięć nazwanych pól korektora");
        var touch = complete.OfType<TextBox>().Single(box => box.AccessibleName == T("Wyciszenie sprzętowe QuadCast 2", "QuadCast 2 hardware mute"));
        form.DisplayQuadCastMute(true);
        Check(touch.Text.Contains(T("włączone", "muted on the device")), "Czytelny stan fizycznego wyciszenia");
        form.DisplayQuadCastMute(null);
        Check(touch.Text.Contains(T("Czekam na sygnał", "Waiting for a signal")), "Czytelny brak odczytu fizycznego wyciszenia");
        var patterns = complete.OfType<ComboBox>().Single(box => box.AccessibleName == T("Charakterystyka kierunkowa", "Polar pattern"));
        Check(patterns.Items.Cast<object>().Select(item => item.ToString()).SequenceEqual(
            [T("Kardioidalna", "Cardioid"), T("Dookólna", "Omnidirectional"), "Stereo", T("Dwukierunkowa", "Bidirectional")]),
            $"Cztery nazwane opcje kierunkowości, {lang}");
        Check(form.MainMenuStrip.Items.OfType<ToolStripMenuItem>().Any(item => item.Text == "N&VDA"),
            "Dostępne klawiaturą menu NVDA");

        Check(complete.OfType<Button>().Any(button => button.AccessibleName == T("Ustawienia…", "Settings…")),
            $"Przycisk Ustawienia w obiegu Tab, {lang}");
        Check(ButtonsInReadingOrder(complete.OfType<Button>().Where(button => !IsInTab(button)).ToArray(),
                [T("Odśwież (F5)", "Refresh (F5)"), T("Ustawienia…", "Settings…"),
                 T("Wsparcie i kontakt…", "Support and contact…"), T("Schowaj do zasobnika", "Hide to tray")]),
            $"Zgodna kolejność przycisków stopki, pozycji i Tab, {lang}");
        var supportButton = complete.OfType<Button>()
            .Single(button => button.AccessibleName == T("Wsparcie i kontakt…", "Support and contact…"));
        using var support = new SupportDialog(AppTheme.Dark);
        var links = Descendants(support).OfType<Button>().ToArray();
        Check(supportButton.TabStop && supportButton.TabIndex == 2 &&
            links.Select(button => button.AccessibilityObject.Name).SequenceEqual([
                T("Wesprzyj przez PayPal", "Support via PayPal"), T("Wesprzyj przez Revolut", "Support via Revolut"),
                T("Projekt na GitHubie", "Project on GitHub"), T("Strona autora", "Author’s website"), T("Zamknij", "Close")]) &&
            links.All(HasAccessibleName) && links.Select(button => button.TabIndex).SequenceEqual(Enumerable.Range(0, 5)) &&
            support.ActiveControl == links[0] && support.CancelButton == links[^1],
            $"Wsparcie i kontakt jak w XMLatorze. Nazwy, Tab, fokus i Escape, {lang}");
        using var settings = new SettingsDialog(new AppSettings
        {
            ApplyDeviceChangesImmediately = false,
            Announcements = new(excluded: Enum.GetValues<HardwareSignal>()
                .Where(signal => !AnnouncementPreferences.EnabledByDefault(signal) || signal == HardwareSignal.QuadCastPattern))
        }, checkUpdate: _ => Task.FromResult<ReleaseUpdate?>(null));
        settings.CreateControl();
        var settingsTabs = Descendants(settings).OfType<TabControl>().Single();
        var pages = settingsTabs.TabPages.Cast<TabPage>().ToArray();
        Check(NativeTabAudit.HasNativeHeaders(settingsTabs, [T("Ogólne", "General"), T("Słuchawki Cloud III S", "Cloud III S headset"),
            T("Mikrofon QuadCast 2", "QuadCast 2 microphone")]), $"Natywne karty w oknie Ustawienia, {lang}");
        Check(!settings.Selection.ApplyDeviceChangesImmediately &&
            Descendants(settings).OfType<CheckBox>().All(box => box.AccessibleName != live.AccessibleName),
            $"Zapis ustawień aplikacji zachowuje tryb ustawiony w głównym oknie, {lang}");
        var generalFields = pages[0].Controls.OfType<FlowLayoutPanel>().Single();
        var general = generalFields.Controls.Cast<Control>()
            .SelectMany(control => control is FlowLayoutPanel row ? row.Controls.Cast<Control>() : [control])
            .Where(control => control is ComboBox or CheckBox or Button).ToArray();
        var updates = Descendants(pages[0]).OfType<GroupBox>().Single();
        var updateControls = Descendants(updates).Where(control => control is CheckBox or ComboBox or Button).ToArray();
        Check(updates.AccessibilityObject.Name == T("Aktualizacje", "Updates") &&
            updateControls.Length == 3 && updateControls.All(HasAccessibleName) &&
            updateControls.Select(control => control.TabIndex).SequenceEqual([0, 2, 3]),
            $"Nazwy dostępności i Tab dla ustawień aktualizacji, {lang}");
        var interval = updateControls.OfType<ComboBox>().Single();
        Check(interval.AccessibilityObject.Name == T("Częstotliwość sprawdzania w tle", "Background check interval") &&
            interval.Items.Cast<string>().SequenceEqual(["5 min", "15 min", "30 min", "60 min", "120 min", "360 min",
                "1440 min", "10080 min", "43200 min"]) && interval.Enabled && interval.SelectedIndex == 0,
            $"Odstępy PowerOw w minutach i domyślne sprawdzanie, {lang}");
        interval.SelectedIndex = 2;
        updateControls.OfType<CheckBox>().Single().Checked = false;
        Check(!interval.Enabled && !settings.Selection.AutomaticUpdates && settings.Selection.UpdateIntervalMinutes == 30,
            $"Przełącznik automatyczny zachowuje wybraną częstotliwość, {lang}");
        var offer = MainForm.CreateUpdateOffer(new ReleaseUpdate(new(1, 1, 0, 0),
            new(UpdateService.Repository), 1, "", UpdateAudit.Notes), out var yes);
        Check(offer.Heading!.Contains("hyperprosz 1.1", StringComparison.Ordinal) &&
            offer.Text!.Contains(T("Nowy zasobnik", "New notification area"), StringComparison.Ordinal) &&
            offer.Buttons.Count == 2 && offer.Buttons[0] == yes && yes.Text == T("&Tak", "&Yes") &&
            offer.Buttons[1] == offer.DefaultButton && offer.DefaultButton?.Text == T("&Nie", "&No") && offer.AllowCancel,
            $"Dialog z wersją, opisem zmian i dostępnym wyborem Tak/Nie, {lang}");
        Check(general.Length == 10 && general.All(HasAccessibleName) &&
            general.Select(control => control.TabIndex).SequenceEqual([1, 3, 4, 0, 1, 0, 1, 0, 1, 11]) &&
            generalFields.Controls.OfType<FlowLayoutPanel>().Select(row => row.TabIndex).SequenceEqual([5, 7, 9]),
            $"Nazwy i kolejność Tab języka, motywu, autostartu, skrótu i mowy, {lang}");
        var choices = general.OfType<ComboBox>().ToArray();
        Check(choices[0].Items.Cast<string>().SequenceEqual(["Polski", "English", T("Język Windows", "Windows language")]) &&
            choices[1].Items.Cast<string>().SequenceEqual([T("Ciemny", "Dark"), T("Jasny", "Light"), T("Systemowy", "System")]),
            $"Dostępne warianty języka i motywu, {lang}");
        choices[0].SelectedIndex = (int)UiLanguage.English;
        choices[1].SelectedIndex = (int)AppTheme.System;
        var generalChecks = general.OfType<CheckBox>().ToArray();
        generalChecks[0].Checked = true;
        var shortcut = generalChecks[1];
        Check(!shortcut.Checked && shortcut.TabStop && shortcut.AccessibilityObject.Role == AccessibleRole.CheckButton &&
            shortcut.AccessibilityObject.Name == T("Ctrl+Shift+F11 pokazuje i chowa okno", "Ctrl+Shift+F11 shows and hides the window") &&
            shortcut.AccessibilityObject.Description?.Contains("JAWS", StringComparison.Ordinal) == true,
            $"Pole skrótu ma nazwę, rolę, fokus i opis kolizji z JAWS, {lang}");
        shortcut.Checked = true;
        Check(settings.Selection.ToggleWindowShortcut && !settings.Selection.ToggleMicrophoneShortcut,
            $"Skrót okna nie włącza drugiego skrótu, {lang}");
        var micShortcut = generalChecks[2];
        Check(micShortcut.AccessibilityObject.Name == T("Ctrl+Shift+F10 przełącza wyciszenie QuadCast 2",
            "Ctrl+Shift+F10 toggles QuadCast 2 mute") && micShortcut.AccessibilityObject.Role == AccessibleRole.CheckButton,
            $"Dostępna opcja sprzętowego wyciszania QuadCast 2, {lang}");
        micShortcut.Checked = true;
        Check(settings.Selection.ToggleMicrophoneShortcut, $"Zapis skrótu mikrofonu, {lang}");
        var patternShortcut = generalChecks[3];
        Check(patternShortcut.AccessibilityObject.Name == T("Ctrl+Shift+F8 zmienia charakterystykę QuadCast 2",
              "Ctrl+Shift+F8 cycles the QuadCast 2 polar pattern") && !patternShortcut.Checked &&
              patternShortcut.AccessibilityObject.Role == AccessibleRole.CheckButton,
            $"Dostępna i opcjonalna zmiana charakterystyki, {lang}");
        patternShortcut.Checked = true;
        var changeButtons = general.OfType<Button>().Where(button => button.Text == T("Zmień…", "Change…")).ToArray();
        Check(settings.Selection.CycleMicrophonePatternShortcut && changeButtons.Length == 3 &&
              changeButtons.Select(button => button.AccessibilityObject.Name).Distinct().Count() == 3 &&
              changeButtons.All(button => button.TabStop && button.AccessibilityObject.Role == AccessibleRole.PushButton),
            $"Każdy skrót ma osobny, nazwany przycisk zmiany, {lang}");
        using var offline = new SettingsDialog(settings.Selection, headsetAvailable: false, microphoneAvailable: false);
        Check(Descendants(offline).OfType<TabControl>().Single().TabPages.Count == 1 &&
            offline.Selection.Announcements.Includes(HardwareSignal.HeadsetVolume) == settings.Selection.Announcements.Includes(HardwareSignal.HeadsetVolume),
            $"Ogólne ustawienia są dostępne, a ukrycie kart zachowuje ustawienia powiadomień, {lang}");
        var options = pages.Skip(1).SelectMany(Descendants).OfType<CheckBox>().ToArray();
        Check(options.Length == Enum.GetValues<HardwareSignal>().Length && options.All(HasAccessibleName),
            $"{options.Length} osobno nazwanych pól komunikatów, {lang}");
        Check(pages.Skip(1).All(page => Descendants(page).OfType<CheckBox>().Select(box => box.TabIndex)
            .SequenceEqual(Enumerable.Range(0, Descendants(page).OfType<CheckBox>().Count()))),
            $"Kolejność Tab w obu kartach ustawień komunikatów, {lang}");
        var volume = options.Single(box => box.Text == T("Głośność słuchawek", "Headset playback volume"));
        var headsetOptions = Descendants(pages[1]).OfType<CheckBox>().ToArray();
        Check(headsetOptions.Length == 11 && headsetOptions.All(box => !box.Checked),
            $"Wszystkie komunikaty na karcie słuchawek domyślnie odznaczone, {lang}");
        volume.Checked = true;
        options.Single(item => item.Text == T("Charakterystyka kierunkowa", "Polar pattern")).Checked = true;
        options.Single(item => item.Text == T("Podsłuch mikrofonu", "Microphone sidetone")).Checked = false;
        var selection = settings.Selection;
        Check(selection.Language == UiLanguage.English && selection.Theme == AppTheme.System && selection.StartWithWindows, $"Osobne zmiany w karcie ogólnej, {lang}");
        Check(selection.Announcements.Includes(HardwareSignal.HeadsetVolume) &&
            selection.Announcements.Includes(HardwareSignal.QuadCastPattern) &&
            !selection.Announcements.Includes(HardwareSignal.HeadsetSidetone), $"Niezależna zmiana wyborów NVDA, {lang}");
        Check(settings.AcceptButton is Button { DialogResult: DialogResult.OK } save &&
            settings.CancelButton is Button { DialogResult: DialogResult.Cancel } cancel &&
            save.Parent == cancel.Parent && ButtonsInReadingOrder(save.Parent!.Controls.OfType<Button>().ToArray(),
                [T("Zapisz ustawienia", "Save settings"), T("Anuluj zmiany", "Cancel changes")]),
            $"Zapis przed anulowaniem w układzie, drzewie dostępności i kolejności Tab, {lang}");

        string releaseNotes = ProductInfo.InstalledReleaseNotes();
        Check(releaseNotes.Contains("Ctrl+Shift+F10", StringComparison.Ordinal) &&
            releaseNotes.Contains(T("sprzętowe wyciszenie", "hardware mute"), StringComparison.Ordinal),
            $"Opis zainstalowanego wydania jest w EXE po {lang}");
        using var whatsNew = new UpdateCompletedDialog(AppTheme.Dark, releaseNotes);
        var text = Descendants(whatsNew).OfType<TextBox>().Single();
        Check(whatsNew.AccessibilityObject.Name == whatsNew.Text && whatsNew.Text.Contains(ProductInfo.VersionText) &&
            text.ReadOnly && text.Multiline && text.TabStop && text.Text == releaseNotes && whatsNew.ActiveControl == text &&
            text.AccessibilityObject.Name == T("Opis zmian", "Release notes"), $"Fokus i pole opisu tylko do odczytu, {lang}");
        var newButtons = Descendants(whatsNew).OfType<Button>().ToArray();
        Check(newButtons.All(HasAccessibleName) && ButtonsInReadingOrder(newButtons,
                [T("Skopiuj do schowka", "Copy to clipboard"), T("Otwórz hyperprosz", "Open hyperprosz"), T("Zamknij", "Close")]) &&
            newButtons[1].DialogResult == DialogResult.OK && whatsNew.CancelButton == newButtons[2],
            $"Kolejność i akcje Kopiuj, Otwórz i Zamknij, {lang}");

        static bool ButtonsInReadingOrder(Button[] buttons, string[] names) =>
            buttons.Select(button => button.AccessibilityObject.Name).SequenceEqual(names) &&
            buttons.Select(button => button.TabIndex).SequenceEqual(Enumerable.Range(0, names.Length)) &&
            buttons.Select(button => button.Left).Distinct().Count() == buttons.Length &&
            buttons.Select(button => button.Left).SequenceEqual(buttons.Select(button => button.Left).Order());

        static bool HasAccessibleName(Control control) => control.TabStop && !string.IsNullOrWhiteSpace(control.AccessibilityObject.Name);
    }

    private static async Task HardwareChecks(bool writes)
    {
        foreach (var item in HidDevices.Find(0x06be, 0x02cc, 0x07b4, 0x09af))
            Console.WriteLine($"03F0:{item.ProductId:X4} rev={item.Revision:X4} usage={item.UsagePage:X4}:{item.Usage:X4} input={item.InputLength} output={item.OutputLength}");

        using var timeLimit = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        var state = await CloudHeadset.ReadAsync(timeLimit.Token);
        Check(state.Linked == true && state.Battery is >= 0 and <= 100,
            $"Odczyt USB słuchawek 03F0:{state.Receiver:X4}, bateria {state.Battery}%, ładowanie {state.Charging}");
        Check(state.MicrophoneMuted is not null && state.Sidetone is not null && state.VoicePrompts is not null &&
            state.AutoOff is not null, $"Odczyt HID: wyciszenie={state.MicrophoneMuted}, podsłuch={state.Sidetone}, komunikaty={state.VoicePrompts}, czas={state.AutoOff} s");
        var headsetAudio = WindowsAudio.Read(WindowsAudio.CloudName);
        var quadAudio = WindowsAudio.Read(WindowsAudio.QuadCastName);
        Check(headsetAudio.Playback is not null && headsetAudio.Capture is not null,
            $"Core Audio słuchawek: odtwarzanie {headsetAudio.Playback?.Percent}%, wejście {headsetAudio.Capture?.Percent}%");
        Check(quadAudio.Capture is not null, $"Core Audio QuadCast 2: wejście {quadAudio.Capture?.Percent}%");
        HidCollection? quad = QuadCast.FindMicrophone();
        Check(quad is not null, "Odbiornik zdarzeń dotyku QuadCast 2");
        using (var handle = quad!.Open(FileAccess.Read))
            Check(handle.CanRead && !handle.CanWrite, "Otwarcie HID QuadCast 2 tylko do odczytu");

        if (!writes)
            return;

        int original = state.AutoOff!.Value;
        if (original is 600 or 1200 or 1800)
        {
            try
            {
                await CloudHeadset.SetAutoOffAsync(0, timeLimit.Token);
                Check(true, "Na słuchawkach potwierdzono czas Nigdy (0 s)");
            }
            finally
            {
                using var restore = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                await CloudHeadset.SetAutoOffAsync(original, restore.Token);
                Check(true, $"Przywrócono wcześniejszy czas {original} s z odczytem");
            }
        }

        await CloudHeadset.SetSwitchAsync(CloudSwitch.MicrophoneMute, state.MicrophoneMuted!.Value, timeLimit.Token);
        Check(true, "Ponowny zapis i odczyt aktualnego wyciszenia sprzętowego");
        await CloudHeadset.SetSwitchAsync(CloudSwitch.Sidetone, state.Sidetone!.Value, timeLimit.Token);
        Check(true, "Ponowny zapis i odczyt aktualnego podsłuchu");
        await CloudHeadset.SetSwitchAsync(CloudSwitch.VoicePrompts, state.VoicePrompts!.Value, timeLimit.Token);
        Check(true, "Ponowny zapis i odczyt aktualnych komunikatów");
        VerifyVolume(headsetAudio.Playback!, "odtwarzania Cloud III S");
        VerifyVolume(headsetAudio.Capture!, "wejścia Cloud III S");
        VerifyVolume(quadAudio.Capture!, "wejścia QuadCast 2");
    }

    private static void VerifyVolume(EndpointState original, string label)
    {
        float target = Math.Max(0, original.Scalar - 0.02f);
        if (target == original.Scalar)
            return;
        try
        {
            var changed = WindowsAudio.Change(original, target, original.Muted);
            Check(changed.Scalar < original.Scalar && changed.Muted == original.Muted,
                $"Core Audio, odwracalny zapis poziomu {label}");
        }
        finally
        {
            var restored = WindowsAudio.Change(original with { Scalar = target }, original.Scalar, original.Muted);
            Check(Math.Abs(restored.Scalar - original.Scalar) < 0.0001,
                $"Core Audio, przywrócenie dokładnego poziomu {label}");
        }
    }

    private static async Task VerifyQuadAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        var original = await QuadCastController.ReadAsync(deadline.Token);
        Check(original is { Pattern: not null, Muted: not null, Gain: not null }, $"Stan QuadCast 2 przed próbą, {original}");
        var endpoint = WindowsAudio.Read(WindowsAudio.QuadCastName).Capture!;
        float testLevel = Math.Max(0, (endpoint.Percent - 2) / 100f);
        try
        {
            var changed = WindowsAudio.Change(endpoint, testLevel, endpoint.Muted);
            var current = await QuadCastController.ReadAsync(deadline.Token);
            Check(current.Gain == changed.Percent, $"Windows i wzmocnienie sprzętowe USB zgadzają się, {changed.Percent}%");
        }
        finally
        {
            var restored = WindowsAudio.Change(endpoint with { Scalar = testLevel }, endpoint.Scalar, endpoint.Muted);
            Check(Math.Abs(restored.Scalar - endpoint.Scalar) < 0.0001, "Przywrócono dokładny poziom wejścia QuadCast 2");
        }

        try
        {
            foreach (var pattern in Enum.GetValues<QuadPolarPattern>())
            {
                var readback = await QuadCastController.ChangeAsync(pattern, null, deadline.Token);
                Check(readback.Pattern == pattern, $"Zapis i odczyt charakterystyki {QuadCastController.Label(pattern)}");
            }
            const bool mute = true;
            var currentMute = await QuadCastController.ChangeAsync(null, mute, deadline.Token);
            Check(currentMute.Muted == mute, $"Odczyt wsteczny sprzętowego wyciszenia QuadCast 2 {mute}");
        }
        finally
        {
            using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var restored = await QuadCastController.ChangeAsync(original.Pattern, original.Muted, recovery.Token);
            Check(restored == original,
                $"Przywrócono ustawienia sprzętowe QuadCast 2, {restored}");
        }
    }

    private static async Task ListenForTouch()
    {
        using var timeLimit = new CancellationTokenSource(TimeSpan.FromSeconds(55));
        Console.WriteLine("Nasłuch dotyku QuadCast 2 przez maksymalnie 55 sekund.");
        await QuadCast.ListenAsync(change =>
        {
            if (change.Signal == HardwareSignal.QuadCastTouchMute)
                Console.WriteLine($"HID QuadCast 2, wyciszenie dotykiem = {change.Value == 1}.");
        }, timeLimit.Token);
    }

    private static char Mnemonic(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return '\0';
        int index = text.IndexOf('&');
        return index >= 0 && index + 1 < text.Length ? char.ToUpperInvariant(text[index + 1]) : '\0';
    }

    private static bool IsTabInput(Control control) =>
        control.TabStop && control is Button or CheckBox or ComboBox or NumericUpDown or TextBox;

    private static bool IsInTab(Control control)
    {
        for (Control? parent = control.Parent; parent is not null; parent = parent.Parent)
            if (parent is TabPage)
                return true;
        return false;
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            if (child is not NumericUpDown)
                foreach (Control nested in Descendants(child))
                    yield return nested;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
            throw new InvalidOperationException(name);
        passed++;
        Console.WriteLine($"OK  {name}");
    }

    private static void Expect<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, name); return; }
        Check(false, name);
    }
}
