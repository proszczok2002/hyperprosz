using System.Globalization;

namespace HyperProsz;

internal enum AppTheme { Dark, Light, System }

internal sealed record AppSettings
{
    internal static string PortablePath => Path.Combine(AppContext.BaseDirectory, "config.ini");

    public UiLanguage Language { get; init; } = UiLanguage.Polish;
    public AppTheme Theme { get; init; } = AppTheme.Dark;
    public bool StartWithWindows { get; init; }
    public bool SpeakTrayStatus { get; init; } = true;
    public AnnouncementPreferences Announcements { get; init; } = new();
    public bool AutomaticUpdates { get; init; } = true;
    public int UpdateIntervalDays { get; init; }
    public DateTimeOffset? LastUpdateCheck { get; init; }

    public bool ShouldCheckForUpdates(DateTimeOffset now) => AutomaticUpdates &&
        (UpdateIntervalDays == 0 || LastUpdateCheck is not DateTimeOffset previous ||
            previous > now || now - previous >= TimeSpan.FromDays(UpdateIntervalDays));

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
            SpeakTrayStatus = Flag("NVDA.TrayStatusOnHover", true),
            AutomaticUpdates = Flag("Updates.Automatic", true),
            UpdateIntervalDays = int.TryParse(Value("Updates.IntervalDays"), NumberStyles.None,
                CultureInfo.InvariantCulture, out int days) && days is 0 or 1 or 7 or 30 ? days : 0,
            LastUpdateCheck = DateTimeOffset.TryParseExact(Value("Updates.LastCheckUtc"), "O", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var checkedAt) ? checkedAt.ToUniversalTime() : null,
            Announcements = new(Flag("NVDA.Enabled", true),
                Enum.GetValues<HardwareSignal>().Where(signal =>
                    !Flag($"NVDA.{signal}", signal != HardwareSignal.HeadsetVolume)))
        };

        string? Value(string key) => values.GetValueOrDefault(key);
        bool Flag(string key, bool fallback) => bool.TryParse(Value(key), out bool value) ? value : fallback;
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
            "",
            "[NVDA]",
            $"Enabled={Flag(Announcements.Enabled)}",
            $"TrayStatusOnHover={Flag(SpeakTrayStatus)}"
        ];
        lines.AddRange(Enum.GetValues<HardwareSignal>()
            .Select(signal => $"{signal}={Flag(Announcements.Includes(signal))}"));
        lines.AddRange(["", "[Updates]", $"Automatic={Flag(AutomaticUpdates)}", $"IntervalDays={UpdateIntervalDays}",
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
