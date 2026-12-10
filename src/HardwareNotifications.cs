namespace HyperProsz;

internal enum HardwareSignal
{
    HeadsetMicrophone,
    HeadsetSidetone,
    HeadsetLink,
    HeadsetCharging,
    HeadsetVolume,
    HeadsetPlaybackMute,
    HeadsetInput,
    HeadsetInputMute,
    QuadCastPattern,
    QuadCastTouchMute,
    QuadCastInput,
    QuadCastInputMute,
    HeadsetVoicePrompts,
    HeadsetAutoOff,
    HeadsetEqualizer,
    QuadCastHighPass
}

internal readonly record struct HardwareUpdate(HardwareSignal Signal, int? Value, bool Announce = true);

internal readonly record struct HardwareMessage(HardwareSignal Signal, string Text);

internal sealed class HardwareNotifications
{
    internal const int LevelDelay = 320;

    private readonly Dictionary<HardwareSignal, int> observed = [];
    private readonly Dictionary<HardwareSignal, (int Value, long Due)> pending = [];

    public bool HasPending => pending.Count > 0;

    internal int? Observed(HardwareSignal signal) => observed.TryGetValue(signal, out int value) ? value : null;

    public void Accept(HardwareUpdate update, long timestamp)
    {
        if (update.Value is not int value)
        {
            observed.Remove(update.Signal);
            pending.Remove(update.Signal);
            return;
        }

        bool changed = !observed.TryGetValue(update.Signal, out int previous) || value != previous;
        observed[update.Signal] = value;
        if (!update.Announce)
        {
            pending.Remove(update.Signal);
            return;
        }
        if (changed)
        {
            long delay = update.Signal is HardwareSignal.HeadsetVolume or HardwareSignal.HeadsetInput or HardwareSignal.QuadCastInput
                ? LevelDelay : 0;
            pending[update.Signal] = (value, timestamp + delay);
        }
    }

    public HardwareMessage[] TakeReady(long timestamp)
    {
        var ready = pending.Where(entry => entry.Value.Due <= timestamp).OrderBy(entry => entry.Value.Due).ToArray();
        foreach (var entry in ready)
            pending.Remove(entry.Key);
        return ready.Select(entry => Describe(entry.Key, entry.Value.Value)).ToArray();
    }

    internal static HardwareMessage Describe(HardwareSignal signal, int value) => new(signal, signal switch
    {
        HardwareSignal.HeadsetMicrophone => value == 1
            ? T("Mikrofon wyciszony sprzętowo.", "Microphone muted on the device.")
            : T("Mikrofon odciszony sprzętowo.", "Microphone unmuted on the device."),
        HardwareSignal.QuadCastTouchMute => value == 1
            ? T("QuadCast 2 wyciszony sprzętowo.", "QuadCast 2 muted on the device.")
            : T("QuadCast 2 odciszony sprzętowo.", "QuadCast 2 unmuted on the device."),
        HardwareSignal.HeadsetSidetone => value == 1
            ? T("Podsłuch włączony.", "Sidetone on.") : T("Podsłuch wyłączony.", "Sidetone off."),
        HardwareSignal.HeadsetLink => value == 1
            ? T("Połączono z odbiornikiem.", "Receiver connected.")
            : T("Rozłączono z odbiornikiem.", "Receiver disconnected."),
        HardwareSignal.HeadsetCharging => value switch
        {
            1 => T("Ładowanie.", "Charging."),
            2 => T("Naładowane.", "Fully charged."),
            _ => T("Ładowanie zakończone.", "Charging stopped.")
        },
        HardwareSignal.HeadsetVolume => T($"Głośność {value} procent.", $"Volume {value} percent."),
        HardwareSignal.HeadsetPlaybackMute => value == 1
            ? T("Odtwarzanie wyciszone w Windows.", "Playback muted in Windows.")
            : T("Odtwarzanie odciszone w Windows.", "Playback unmuted in Windows."),
        HardwareSignal.HeadsetInput or HardwareSignal.QuadCastInput
            => T($"Poziom mikrofonu {value} procent.", $"Microphone level {value} percent."),
        HardwareSignal.HeadsetInputMute or HardwareSignal.QuadCastInputMute => value == 1
            ? T("Mikrofon wyciszony w Windows.", "Microphone muted in Windows.")
            : T("Mikrofon odciszony w Windows.", "Microphone unmuted in Windows."),
        HardwareSignal.QuadCastHighPass => value == 1
            ? T("Filtr górnoprzepustowy włączony.", "High-pass filter on.")
            : T("Filtr górnoprzepustowy wyłączony.", "High-pass filter off."),
        HardwareSignal.QuadCastPattern
            => T("Charakterystyka. ", "Pattern. ") + QuadCastController.Label((QuadPolarPattern)value) + ".",
        HardwareSignal.HeadsetVoicePrompts => value == 1
            ? T("Komunikaty głosowe włączone.", "Voice prompts on.")
            : T("Komunikaty głosowe wyłączone.", "Voice prompts off."),
        HardwareSignal.HeadsetAutoOff => value == 0
            ? T("Bez automatycznego wyłączania.", "Auto power-off disabled.")
            : T($"Wyłączenie po {value / 60} minutach bezczynności.", $"Power off after {value / 60} idle minutes."),
        HardwareSignal.HeadsetEqualizer => value == 0
            ? T("Wysłano profil płaski.", "Flat profile sent.") : T("Wysłano korektor.", "Equalizer sent."),
        _ => throw new ArgumentOutOfRangeException(nameof(signal))
    });
}
