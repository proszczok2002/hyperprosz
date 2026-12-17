using System.Globalization;

namespace HyperProsz;

internal enum AppTheme { Dark, Light, System }

internal sealed record AppSettings
{
    public const int DefaultUpdateIntervalMinutes = 5;
    public const int MaximumUpdateIntervalMinutes = 30 * 24 * 60;

    internal static string PortablePath => Path.Combine(AppContext.BaseDirectory, "config.ini");

    public UiLanguage Language { get; init; } = UiLanguage.Polish;
    public AppTheme Theme { get; init; } = AppTheme.Dark;
    public bool StartWithWindows { get; init; }
    public bool ToggleWindowShortcut { get; init; }
    public bool ToggleMicrophoneShortcut { get; init; }
    public bool CycleMicrophonePatternShortcut { get; init; }
    public KeyboardShortcut WindowShortcutKeys { get; init; } = KeyboardShortcut.Default(ShortcutAction.Window);
    public KeyboardShortcut MicrophoneMuteShortcutKeys { get; init; } = KeyboardShortcut.Default(ShortcutAction.MicrophoneMute);
    public KeyboardShortcut MicrophonePatternShortcutKeys { get; init; } = KeyboardShortcut.Default(ShortcutAction.MicrophonePattern);
    public bool ApplyDeviceChangesImmediately { get; init; } = true;
    public bool QuadCastLightsOff { get; init; }
    public AnnouncementPreferences Announcements { get; init; } = new();
    public bool AutomaticUpdates { get; init; } = true;
    public int UpdateIntervalMinutes { get; init; } = DefaultUpdateIntervalMinutes;
    public DateTimeOffset? LastUpdateCheck { get; init; }

    internal Dictionary<ShortcutAction, KeyboardShortcut> EnabledShortcuts()
    {
        var shortcuts = new Dictionary<ShortcutAction, KeyboardShortcut>();
        if (ToggleWindowShortcut)
            shortcuts.Add(ShortcutAction.Window, WindowShortcutKeys);
        if (ToggleMicrophoneShortcut)
            shortcuts.Add(ShortcutAction.MicrophoneMute, MicrophoneMuteShortcutKeys);
        if (CycleMicrophonePatternShortcut)
            shortcuts.Add(ShortcutAction.MicrophonePattern, MicrophonePatternShortcutKeys);
        return shortcuts;
    }

    public TimeSpan TimeUntilNextUpdateCheck(DateTimeOffset now, DateTimeOffset? lastAttempt = null)
    {
        DateTimeOffset? last = LastUpdateCheck <= now ? LastUpdateCheck : null;
        if (lastAttempt is { } attempt && attempt <= now && (last is null || attempt > last.Value))
            last = attempt;
        if (last is not { } previous)
            return TimeSpan.Zero;
        TimeSpan remaining = TimeSpan.FromMinutes(UpdateIntervalMinutes) - (now - previous);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public static AppSettings LoadOrCreate(string path, string? legacyPath = null)
    {
        try { return Read(path); }
        catch (FileNotFoundException) { }

        var settings = new AppSettings
        {
            Announcements = legacyPath is null ? new() : AnnouncementPreferences.ReadLegacy(legacyPath)
        };
        try { settings.Save(path, createOnly: true); }
        catch (IOException) when (File.Exists(path)) { return Read(path); }
        return settings;
    }

    public static AppSettings Read(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string section = "";
        foreach (string entry in File.ReadLines(path))
        {
            string line = entry.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                continue;
            }
            if (line.StartsWith(';') || line.StartsWith('#'))
                continue;
            int equals = line.IndexOf('=');
            if (equals > 0)
                values[$"{section}.{line[..equals].Trim()}"] = line[(equals + 1)..].Trim();
        }

        return new()
        {
            Language = Value("Interface.Language")?.ToLowerInvariant() switch
            {
                "en" => UiLanguage.English,
                "auto" => UiLanguage.System,
                _ => UiLanguage.Polish
            },
            Theme = Value("Interface.Theme")?.ToLowerInvariant() switch
            {
                "light" => AppTheme.Light,
                "system" => AppTheme.System,
                _ => AppTheme.Dark
            },
            StartWithWindows = Flag("Interface.StartWithWindows", false),
            ToggleWindowShortcut = Flag("Interface.ToggleWindowShortcut", false),
            ToggleMicrophoneShortcut = Flag("Interface.ToggleMicrophoneShortcut", false),
            CycleMicrophonePatternShortcut = Flag("Interface.CycleMicrophonePatternShortcut", false),
            WindowShortcutKeys = Shortcut(ShortcutAction.Window),
            MicrophoneMuteShortcutKeys = Shortcut(ShortcutAction.MicrophoneMute),
            MicrophonePatternShortcutKeys = Shortcut(ShortcutAction.MicrophonePattern),
            ApplyDeviceChangesImmediately = Flag("Devices.ApplyChangesImmediately", true),
            QuadCastLightsOff = Flag("Devices.QuadCastLightsOff", false),
            AutomaticUpdates = Flag("Updates.Automatic", true),
            UpdateIntervalMinutes = ReadUpdateInterval(Value("Updates.IntervalMinutes"), Value("Updates.IntervalDays")),
            LastUpdateCheck = DateTimeOffset.TryParseExact(Value("Updates.LastCheckUtc"), "O", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var checkedAt) ? checkedAt.ToUniversalTime() : null,
            Announcements = new(Flag("NVDA.Enabled", true),
                Enum.GetValues<HardwareSignal>().Where(signal =>
                    !Flag($"NVDA.{signal}", AnnouncementPreferences.EnabledByDefault(signal))))
        };

        string? Value(string key) => values.GetValueOrDefault(key);
        bool Flag(string key, bool fallback) => bool.TryParse(Value(key), out bool value) ? value : fallback;
        KeyboardShortcut Shortcut(ShortcutAction action) =>
            KeyboardShortcut.Parse(Value($"Shortcuts.{action}")) ?? KeyboardShortcut.Default(action);
    }

    private static int ReadUpdateInterval(string? minutes, string? legacyDays)
    {
        if (int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out int interval) &&
            interval is >= 1 and <= MaximumUpdateIntervalMinutes)
            return interval;
        return int.TryParse(legacyDays, NumberStyles.None, CultureInfo.InvariantCulture, out int days) &&
            days is 1 or 7 or 30 ? days * 24 * 60 : DefaultUpdateIntervalMinutes;
    }

    public void Save(string path, bool createOnly = false)
    {
        string language = Language switch
        {
            UiLanguage.English => "en",
            UiLanguage.System => "auto",
            _ => "pl"
        };
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        List<string> lines =
        [
            "[Interface]",
            $"Language={language}",
            $"Theme={Theme.ToString().ToLowerInvariant()}",
            $"StartWithWindows={Flag(StartWithWindows)}",
            $"ToggleWindowShortcut={Flag(ToggleWindowShortcut)}",
            $"ToggleMicrophoneShortcut={Flag(ToggleMicrophoneShortcut)}",
            $"CycleMicrophonePatternShortcut={Flag(CycleMicrophonePatternShortcut)}",
            "",
            "[Shortcuts]",
            $"Window={WindowShortcutKeys}",
            $"MicrophoneMute={MicrophoneMuteShortcutKeys}",
            $"MicrophonePattern={MicrophonePatternShortcutKeys}",
            "",
            "[Devices]",
            $"ApplyChangesImmediately={Flag(ApplyDeviceChangesImmediately)}",
            $"QuadCastLightsOff={Flag(QuadCastLightsOff)}",
            "",
            "[NVDA]",
            $"Enabled={Flag(Announcements.Enabled)}"
        ];
        lines.AddRange(Enum.GetValues<HardwareSignal>()
            .Select(signal => $"{signal}={Flag(Announcements.Includes(signal))}"));
        lines.AddRange(["", "[Updates]", $"Automatic={Flag(AutomaticUpdates)}", $"IntervalMinutes={UpdateIntervalMinutes}",
            $"LastCheckUtc={LastUpdateCheck?.ToString("O", CultureInfo.InvariantCulture)}"]);
        try
        {
            File.WriteAllLines(temporary, lines);
            File.Move(temporary, path, overwrite: !createOnly);
        }
        finally { File.Delete(temporary); }

        static string Flag(bool value) => value ? "true" : "false";
    }
}
