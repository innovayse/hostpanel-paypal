namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>Prepares the payer's e-mail address for PayPal; the one rule both the order body and its idempotency key use.</summary>
internal static class PayPalPayerEmail
{
    /// <summary>The longest e-mail address PayPal accepts.</summary>
    private const int MaxLength = 254;

    /// <summary>Cleans the address the host sent.</summary>
    /// <param name="value">The address the host sent, or <see langword="null"/>.</param>
    /// <returns>The trimmed address when it has an at sign, no white space and fits PayPal's limit; otherwise <see langword="null"/>, so a malformed address never makes PayPal refuse the order.</returns>
    public static string? Clean(string? value)
    {
        var email = value?.Trim();
        return email is { Length: > 0 and <= MaxLength } && email.Contains('@') && !email.Any(char.IsWhiteSpace) ? email : null;
    }
}
