using System.Text.Json;

namespace HyperProsz;

internal sealed class AnnouncementPreferences(bool enabled = true, IEnumerable<HardwareSignal>? excluded = null)
{
    private static readonly HardwareSignal[] DefaultExcluded = Enum.GetValues<HardwareSignal>()
        .Where(signal => !EnabledByDefault(signal)).ToArray();

    private readonly HashSet<HardwareSignal> excludedSignals = new(excluded ?? DefaultExcluded);

    public static string LegacyPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hyperprosz", "komunikaty.json");

    public bool Enabled { get; } = enabled;

    internal static bool EnabledByDefault(HardwareSignal signal) =>
        signal is HardwareSignal.QuadCastPattern or HardwareSignal.QuadCastTouchMute or HardwareSignal.QuadCastInput
            or HardwareSignal.QuadCastInputMute or HardwareSignal.QuadCastHighPass;

    public bool Includes(HardwareSignal signal) => !excludedSignals.Contains(signal);

    public AnnouncementPreferences WithEnabled(bool enabled) => new(enabled, excludedSignals);

    public string SelectText(IEnumerable<HardwareMessage> messages) => Enabled
        ? string.Join(" ", messages.Where(message => Includes(message.Signal)).Select(message => message.Text))
        : "";

    public static AnnouncementPreferences ReadLegacy(string path)
    {
        try
        {
            var document = JsonSerializer.Deserialize<SettingsDocument>(File.ReadAllText(path));
            var signals = new HashSet<HardwareSignal>(DefaultExcluded);
            foreach (string name in document?.Excluded ?? [])
            {
                if (Enum.TryParse(name, out HardwareSignal signal) && Enum.IsDefined(signal))
                    signals.Add(signal);
            }
            return new(document?.Enabled ?? true, signals);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    private sealed record SettingsDocument(bool Enabled = true, string[]? Excluded = null);
}
