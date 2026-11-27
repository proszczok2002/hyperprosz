using System.Text.Json;

namespace HyperProsz;

internal sealed record EqualizerProfile(int Version, decimal[] Gains)
{
    public static EqualizerProfile Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 16384)
            throw new InvalidDataException(T("Plik profilu jest za duży.", "The profile file is too large."));
        EqualizerProfile? profile = JsonSerializer.Deserialize<EqualizerProfile>(stream);
        if (profile is not { Version: 1, Gains: not null })
            throw new InvalidDataException(T("Nieznany format profilu korektora hyperprosz.", "Unknown hyperprosz equalizer profile format."));
        _ = CloudProtocol.Equalizer(profile.Gains);
        return profile;
    }

    public static void Save(string path, decimal[] gains)
    {
        _ = CloudProtocol.Equalizer(gains);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new EqualizerProfile(1, gains),
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
