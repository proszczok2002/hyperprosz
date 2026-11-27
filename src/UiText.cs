global using static HyperProsz.UiText;
using System.Globalization;

namespace HyperProsz;

internal enum UiLanguage { Polish, English, System }

internal static class UiText
{
    private static bool english;
    internal static bool IsEnglish => english;

    internal static void SetLanguage(UiLanguage language) => english = language == UiLanguage.English ||
        (language == UiLanguage.System && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pl");

    internal static string T(string polish, string englishText) => english ? englishText : polish;

    internal static string SpeechTest => T("Próba komunikatu hyperprosz w NVDA.", "hyperprosz speech test in NVDA.");
}
