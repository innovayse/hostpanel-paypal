namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>Prepares the payer's billing country for PayPal; the one rule both the order body and its idempotency key
/// use.</summary>
internal static class PayPalBillingCountry
{
    /// <summary>The length of an ISO 3166-1 alpha-2 code.</summary>
    private const int CodeLength = 2;

    /// <summary>Cleans the country the host sent.</summary>
    /// <param name="value">The ISO 3166-1 alpha-2 code the host sent, or <see langword="null"/>.</param>
    /// <returns>The upper case code when it is exactly two ASCII letters; otherwise <see langword="null"/>, so an
    /// unusable value never makes PayPal refuse the order.</returns>
    public static string? Clean(string? value)
    {
        var code = value?.Trim();
        return code is { Length: CodeLength } && code.All(char.IsAsciiLetter) ? code.ToUpperInvariant() : null;
    }
}
