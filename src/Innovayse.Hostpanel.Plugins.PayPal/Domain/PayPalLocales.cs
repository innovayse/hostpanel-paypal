namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>Maps the host's two-letter payment page language to the locale PayPal's checkout page accepts.</summary>
internal static class PayPalLocales
{
    /// <summary>The locales PayPal documents for the checkout page, by two-letter language.</summary>
    private static readonly Dictionary<string, string> ByLanguage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cs"] = "cs-CZ",
        ["da"] = "da-DK",
        ["de"] = "de-DE",
        ["en"] = "en-US",
        ["es"] = "es-ES",
        ["fr"] = "fr-FR",
        ["it"] = "it-IT",
        ["ja"] = "ja-JP",
        ["nl"] = "nl-NL",
        ["pl"] = "pl-PL",
        ["pt"] = "pt-PT",
        ["ru"] = "ru-RU",
        ["sv"] = "sv-SE",
        ["tr"] = "tr-TR",
        ["zh"] = "zh-CN",
    };

    /// <summary>Resolves a language to a PayPal locale.</summary>
    /// <param name="language">The two-letter language of the payment instruction; may be <see langword="null"/>.</param>
    /// <returns>The locale, or <see langword="null"/> when PayPal has none for the language (PayPal then picks one itself).</returns>
    public static string? Resolve(string? language)
    {
        return language is not null && ByLanguage.TryGetValue(language, out var locale) ? locale : null;
    }
}
