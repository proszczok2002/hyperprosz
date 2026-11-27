using Microsoft.Win32;

namespace HyperProsz;

internal static class WindowsStartup
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string EntryName = "hyperprosz";
    internal const string Argument = "--startup";

    public static bool IsEnabled(string executable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunPath);
        return Matches(key?.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames), Command(executable));
    }

    public static void Save(string executable, bool enabled, Action saveSettings)
    {
        if (IsEnabled(executable) == enabled)
        {
            saveSettings();
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(RunPath);
        Save(key, executable, enabled, saveSettings);
    }

    internal static void Save(RegistryKey key, string executable, bool enabled, Action saveSettings)
    {
        string command = Command(executable);
        object? previous = key.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (Matches(previous, command) == enabled)
        {
            saveSettings();
            return;
        }

        if (enabled && command.Length >= 260)
            throw new IOException(T("Ścieżka EXE jest za długa dla autostartu Windows.",
                "The EXE path is too long for Windows startup."));

        RegistryValueKind kind = previous is null ? RegistryValueKind.None : key.GetValueKind(EntryName);
        if (enabled)
            key.SetValue(EntryName, command, RegistryValueKind.String);
        else
            key.DeleteValue(EntryName, throwOnMissingValue: false);

        try { saveSettings(); }
        catch
        {
            if (previous is null)
                key.DeleteValue(EntryName, throwOnMissingValue: false);
            else
                key.SetValue(EntryName, previous, kind);
            throw;
        }
    }

    internal static string Command(string executable) => $"\"{Path.GetFullPath(executable)}\" {Argument}";

    private static bool Matches(object? value, string command) =>
        value is string text && string.Equals(text, command, StringComparison.OrdinalIgnoreCase);
}
