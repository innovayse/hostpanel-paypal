namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>
/// The rule for a reason word PayPal sends (the reason a capture is pending, the reason of a dispute): it is kept only
/// when it is a plain code, because the word reaches a log and the host, and free text from PayPal must not.
/// </summary>
internal static class PayPalReasonCode
{
    /// <summary>The longest reason code kept.</summary>
    private const int MaxLength = 64;

    /// <summary>Keeps a reason word when it is a plain code.</summary>
    /// <param name="reason">The word PayPal sent, or <see langword="null"/>.</param>
    /// <returns>The word when it is 1 to 64 upper case ASCII letters, digits or underscores; otherwise <see langword="null"/>.</returns>
    public static string? Clean(string? reason)
    {
        return reason is { Length: > 0 and <= MaxLength } && reason.All(IsAllowed) ? reason : null;
    }

    /// <summary>Tells whether a character may appear in a reason code.</summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for an upper case ASCII letter, a digit or an underscore.</returns>
    private static bool IsAllowed(char character)
    {
        return char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character) || character == '_';
    }
}
