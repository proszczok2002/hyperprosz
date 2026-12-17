namespace HyperProsz;

internal enum ShortcutAction { Window = 1, MicrophoneMute, MicrophonePattern }

[Flags]
internal enum ShortcutModifiers : uint { Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

internal readonly record struct KeyboardShortcut(ShortcutModifiers Modifiers, Keys Key)
{
    internal static readonly ShortcutModifiers[] ModifierKeys =
        [ShortcutModifiers.Ctrl, ShortcutModifiers.Shift, ShortcutModifiers.Alt, ShortcutModifiers.Win];

    internal static readonly Keys[] KeyChoices = [
        .. Enumerable.Range((int)Keys.F1, 24).Select(key => (Keys)key).Where(key => key != Keys.F12),
        .. Enumerable.Range((int)Keys.A, 26).Select(key => (Keys)key),
        .. Enumerable.Range((int)Keys.D0, 10).Select(key => (Keys)key)
    ];

    internal static KeyboardShortcut Default(ShortcutAction action) => new(ShortcutModifiers.Ctrl | ShortcutModifiers.Shift,
        action switch
        {
            ShortcutAction.Window => Keys.F11,
            ShortcutAction.MicrophoneMute => Keys.F10,
            ShortcutAction.MicrophonePattern => Keys.F8,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        });

    internal static string KeyLabel(Keys key) => key is >= Keys.D0 and <= Keys.D9
        ? ((char)('0' + (int)(key - Keys.D0))).ToString() : key.ToString();

    internal static KeyboardShortcut? Parse(string? text)
    {
        if (text is null)
            return null;

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        ShortcutModifiers modifiers = 0;
        foreach (string part in parts[..^1])
        {
            var modifier = ModifierKeys.FirstOrDefault(value => value.ToString().Equals(part, StringComparison.OrdinalIgnoreCase));
            if (modifier == 0 || (modifiers & modifier) != 0)
                return null;
            modifiers |= modifier;
        }

        var key = KeyChoices.FirstOrDefault(value => KeyLabel(value).Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
        return modifiers != 0 && key != Keys.None ? new KeyboardShortcut(modifiers, key) : null;
    }

    internal bool Matches(nint value)
    {
        uint message = unchecked((uint)value);
        return (message & 0x000f) == (uint)Modifiers && (message >> 16) == (uint)Key;
    }

    public override string ToString()
    {
        var modifiers = Modifiers;
        return string.Join("+", ModifierKeys.Where(key => (modifiers & key) != 0).Select(key => key.ToString()).Append(KeyLabel(Key)));
    }
}
