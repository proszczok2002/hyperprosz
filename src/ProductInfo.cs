using System.Reflection;

namespace HyperProsz;

internal static class ProductInfo
{
    internal const string Name = "hyperprosz";
    internal static Version Version { get; } = typeof(ProductInfo).Assembly.GetName().Version!;
    internal static string VersionText { get; } = typeof(ProductInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+', 2)[0];
    internal static string Caption { get; } = $"{Name} {VersionText}";
    internal static Icon ApplicationIcon { get; } = ReadIcon();

    internal static string InstalledReleaseNotes()
    {
        using var stream = typeof(ProductInfo).Assembly.GetManifestResourceStream("HyperProsz.ReleaseNotes.md");
        if (stream is null)
            return "";
        using var reader = new StreamReader(stream);
        return ReleaseUpdate.FormatNotes(reader.ReadToEnd(), IsEnglish);
    }

    private static Icon ReadIcon()
    {
        using var stream = typeof(ProductInfo).Assembly.GetManifestResourceStream("HyperProsz.hyperprosz.ico")!;
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }

    internal static string FormatReleaseVersion(Version version) => version switch
    {
        { Build: 0 } => version.ToString(2),
        { Minor: 0, Build: > 0 and < 10 } => $"{version.Major}.{version.Build:D2}",
        _ => version.ToString(3)
    };
}
