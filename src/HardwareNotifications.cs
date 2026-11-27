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
    HeadsetEqualizer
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
            ? T("Mikrofon słuchawek wyciszony sprzętowo.", "Headset microphone muted on the device.") : T("Wyciszenie sprzętowe mikrofonu słuchawek wyłączone.", "Headset microphone unmuted on the device."),
        HardwareSignal.HeadsetSidetone => value == 1
            ? T("Podsłuch mikrofonu słuchawek włączony.", "Headset microphone sidetone on.") : T("Podsłuch mikrofonu słuchawek wyłączony.", "Headset microphone sidetone off."),
        HardwareSignal.HeadsetLink => value == 1
            ? T("Słuchawki połączone z odbiornikiem.", "Headset connected to the receiver.") : T("Słuchawki rozłączone z odbiornikiem.", "Headset disconnected from the receiver."),
        HardwareSignal.HeadsetCharging => value switch
        {
            1 => T("Słuchawki się ładują.", "Headset charging."),
            2 => T("Słuchawki naładowane.", "Headset fully charged."),
            _ => T("Ładowanie słuchawek zakończone.", "Headset stopped charging.")
        },
        HardwareSignal.HeadsetVolume => T($"Głośność słuchawek. {value} procent.", $"Headset volume. {value} percent."),
        HardwareSignal.HeadsetPlaybackMute => value == 1
            ? T("Odtwarzanie słuchawek wyciszone w Windows.", "Headset playback muted in Windows.") : T("Odtwarzanie słuchawek włączone w Windows.", "Headset playback unmuted in Windows."),
        HardwareSignal.HeadsetInput => T($"Poziom mikrofonu słuchawek. {value} procent.", $"Headset microphone level. {value} percent."),
        HardwareSignal.HeadsetInputMute => value == 1
            ? T("Mikrofon słuchawek wyciszony w Windows.", "Headset microphone muted in Windows.") : T("Wyciszenie mikrofonu słuchawek w Windows wyłączone.", "Headset microphone unmuted in Windows."),
        HardwareSignal.QuadCastPattern => T($"Charakterystyka QuadCast 2. {QuadCastController.Label((QuadPolarPattern)value)}.", $"QuadCast 2 polar pattern. {QuadCastController.Label((QuadPolarPattern)value)}."),
        HardwareSignal.QuadCastTouchMute => value == 1
            ? T("QuadCast 2. Mikrofon wyciszony sprzętowo.", "QuadCast 2. Microphone muted on the device.") : T("QuadCast 2. Mikrofon włączony sprzętowo.", "QuadCast 2. Microphone unmuted on the device."),
        HardwareSignal.QuadCastInput => T($"Poziom mikrofonu QuadCast 2. {value} procent.", $"QuadCast 2 microphone level. {value} percent."),
        HardwareSignal.QuadCastInputMute => value == 1
            ? T("QuadCast 2 wyciszony w Windows.", "QuadCast 2 muted in Windows.") : T("QuadCast 2 włączony w Windows.", "QuadCast 2 unmuted in Windows."),
        HardwareSignal.HeadsetVoicePrompts => value == 1
            ? T("Komunikaty głosowe słuchawek włączone.", "Headset voice prompts on.") : T("Komunikaty głosowe słuchawek wyłączone.", "Headset voice prompts off."),
        HardwareSignal.HeadsetAutoOff => value == 0
            ? T("Automatyczne wyłączanie słuchawek wyłączone.", "Headset automatic power-off disabled.") : T($"Automatyczne wyłączanie słuchawek. {value / 60} minut.", $"Headset automatic power-off. {value / 60} minutes."),
        HardwareSignal.HeadsetEqualizer => value == 0
            ? T("Wysłano profil płaski. Słuchawki nie zwracają wartości pasm.", "Flat profile sent. Band values cannot be read from the headset.")
            : T("Wysłano dziesięć pasm. Słuchawki nie zwracają wartości pasm.", "Ten bands sent. Band values cannot be read from the headset."),
        _ => throw new ArgumentOutOfRangeException(nameof(signal))
    });
}
