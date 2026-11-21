namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>The payer's name in the two parts PayPal takes in a payment source, so the PayPal sign-in and guest
/// checkout are prefilled.</summary>
/// <param name="GivenName">The given name; <see langword="null"/> when the host's name is a single word.</param>
/// <param name="Surname">The surname; the last word of the name, or the whole name when it is a single word.</param>
internal sealed record PayPalPayerName(string? GivenName, string Surname)
{
    /// <summary>The longest given name or surname PayPal accepts.</summary>
    private const int MaxPartLength = 140;

    /// <summary>
    /// Splits the full name the host sent. The last word is the surname and the words before it the given name; a
    /// single word is a surname only, since a company name or a mononym has no given name.
    /// </summary>
    /// <param name="value">The full name or company name the host sent, or <see langword="null"/>.</param>
    /// <returns>The two parts, or <see langword="null"/> for a blank name or a part over PayPal's limit, so an optional
    /// prefill never makes PayPal refuse the order.</returns>
    public static PayPalPayerName? Parse(string? value)
    {
        var words = value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words is not { Length: > 0 })
        {
            return null;
        }

        var surname = words[^1];
        var given = words.Length > 1 ? string.Join(' ', words[..^1]) : null;
        var fits = surname.Length <= MaxPartLength && (given is null || given.Length <= MaxPartLength);
        return fits ? new PayPalPayerName(given, surname) : null;
    }
}
