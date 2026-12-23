using System.Globalization;
using LocalizationCatalog;

namespace RclShared.Localization;

/// <summary>
///     Sprachen, die diese Anwendung tatsächlich ausliefert - die Auswahl aus
///     dem Vorrat in <see cref="LocaleCatalog" />. Hier pflegen, nicht im Katalog.
/// </summary>
public static class AppLocales
{
    /// <summary>Sprachcodes (BCP-47), für die .resx-Dateien existieren.</summary>
    public static IReadOnlyList<string> SupportedLanguagesXXXXXXXXXXXXXXXXX { get; } =
    [
        "en", "de", "it", "ru", "ar", "zh-Hant"
    ];

    /// <summary>
    ///     Alle im <see cref="LocaleCatalog" /> definierten Sprachcodes.
    ///     Reihenfolge: die zuvor explizit unterstützten Sprachen zuerst, danach alphabetisch.
    /// </summary>
    public static IReadOnlyList<string> SupportedLanguages { get; } =
    [
        // Zuvor explizit unterstützt (Reihenfolge unverändert)
        "de", "en", "it", "ru", "ar", "fr",

        // Restliche Katalog-Sprachen, alphabetisch gruppiert
        // Europa
        "bg", "bs", "ca", "cs", "da", "el", "es", "et", "eu", "fi",
        "ga", "gl", "hr", "hu", "is", "lb", "lt", "lv", "mk", "mt",
        "nb", "nl", "pl", "pt", "pt-BR", "ro", "si", "sk", "sl", "sq",
        "sr", "sv",
        // Eurasien / Naher Osten
        "af", "am", "az", "be", "fa", "he", "hy", "ka", "kk", "mn",
        "sw", "tr", "uk", "uz",
        // Asien
        "bn", "gu", "hi", "id", "ja", "km", "kn", "ko", "lo", "ml",
        "mr", "ms", "my", "ne", "pa", "ta", "te", "th", "tl", "ur",
        "vi", "zh", "zh-Hant"
    ];

    /// <summary>
    ///     Formatting-Kultur für den ersten Besuch. Bewusst regionsspezifisch
    ///     ("de-DE"), damit Datum/Zahlen korrekt formatiert werden - die UI-Texte
    ///     fallen über IStringLocalizer auf Resources.de.resx zurück.
    /// </summary>
    public static string DefaultCulture { get; } = "en-US";

    /// <summary>
    ///     Optionale Flaggen pro Sprache. Bewusst NICHT im LocaleCatalog,
    ///     weil Flagge -> Region eine App-spezifische Wahl ist
    ///     (z. B. "ar" -> 🇸🇦, aber "ar" wird in 20+ Ländern gesprochen).
    /// </summary>
    public static IReadOnlyDictionary<string, string> FlagsByLanguage { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["de"] = "🇩🇪",
            ["en"] = "🇬🇧",
            ["it"] = "🇮🇹",
            ["ru"] = "🇷🇺",
            ["ar"] = "🇸🇦",
            ["fr"] = "🇫🇷"
        };

    /// <summary>Liefert die Flagge für einen Sprachcode, oder null wenn keine hinterlegt ist.</summary>
    public static string? GetFlag(string code)
    {
        return FlagsByLanguage.GetValueOrDefault(code);
    }

    /// <summary>
    ///     Veraltete oder abweichende Codes, die Browser/Systeme liefern, deren
    ///     BCL-Parent-Kette aber nicht auf unseren Katalog-Code führt.
    ///     Beispiel: "no" und "nn" sind keine Eltern von "nb".
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Aliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["no"] = "nb",
            ["nn"] = "nb",
            ["iw"] = "he",
            ["in"] = "id",
            ["fil"] = "tl",
            ["zh-TW"] = "zh-Hant",
            ["zh-HK"] = "zh-Hant",
            ["zh-MO"] = "zh-Hant",
            ["zh-CN"] = "zh",
            ["zh-SG"] = "zh",
            ["zh-Hans"] = "zh"
        };

    /// <summary>
    ///     Prüft, ob die Sprache eines BCP-47-Codes unterstützt wird.
    ///     Nutzt die BCL-Parent-Kette: "de-AT" -> "de" -> unterstützt.
    /// </summary>
    public static bool IsSupported(string? code)
    {
        return Match(code) is not null;
    }

    /// <summary>
    ///     Liefert den unterstützten Sprachcode (Schreibweise aus
    ///     <see cref="SupportedLanguages" />) für einen beliebigen BCP-47-Code,
    ///     oder null. Reihenfolge: exakter Treffer, BCL-Parent-Kette
    ///     ("de-AT" -> "de", "zh-TW" -> "zh-Hant"), danach Aliase für Code und Eltern
    ///     ("nn-NO" -> "nn" -> "nb").
    /// </summary>
    public static string? Match(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        code = code.Trim().Replace('_', '-');

        CultureInfo culture;
        try
        {
            culture = CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            // Unbekannt für die BCL: wenigstens Alias oder Primärsprache versuchen.
            return FindSupported(code)
                   ?? FindAlias(code)
                   ?? FindSupported(code.Split('-')[0])
                   ?? FindAlias(code.Split('-')[0]);
        }

        // Erst die ganze Kette direkt, dann die Kette über Aliase - so gewinnt
        // z. B. "pt-BR" vor "pt" und "zh-Hant" vor einem Alias auf "zh".
        for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            if (FindSupported(c.Name) is { } hit)
            {
                return hit;
            }
        }

        for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            if (FindAlias(c.Name) is { } hit)
            {
                return hit;
            }
        }

        return null;
    }

    /// <summary>
    ///     Erster unterstützter Treffer aus einer Präferenzliste (z. B. navigator.languages),
    ///     oder null.
    /// </summary>
    public static string? MatchFirst(IEnumerable<string?>? codes)
    {
        if (codes is null)
        {
            return null;
        }

        foreach (var code in codes)
        {
            if (Match(code) is { } hit)
            {
                return hit;
            }
        }

        return null;
    }

    private static string? FindSupported(string code)
    {
        foreach (var supported in SupportedLanguages)
        {
            if (string.Equals(supported, code, StringComparison.OrdinalIgnoreCase))
            {
                return supported;
            }
        }

        return null;
    }

    private static string? FindAlias(string code)
    {
        return Aliases.TryGetValue(code, out var target) ? FindSupported(target) : null;
    }
}