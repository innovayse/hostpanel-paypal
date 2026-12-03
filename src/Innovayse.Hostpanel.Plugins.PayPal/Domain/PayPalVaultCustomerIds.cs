using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>
/// The customer ids this plugin gives PayPal's vault. PayPal keeps a payment token under a customer id the merchant
/// chooses, and lists a customer's tokens by it, so the id must be stable for one client and must never be one another
/// client can guess.
/// </summary>
internal static class PayPalVaultCustomerIds
{
    /// <summary>The prefix of every id this plugin makes, so an id of another source never reads as ours.</summary>
    private const string Prefix = "hp";

    /// <summary>The longest <c>customer.id</c> PayPal's vault accepts.</summary>
    private const int MaxLength = 22;

    /// <summary>How many hexadecimal characters of the digest the id keeps: the whole id is <see cref="MaxLength"/> long.</summary>
    private const int DigestLength = MaxLength - 2;

    /// <summary>Makes the customer id of a client from the reference the host keeps for the client.</summary>
    /// <param name="clientReference">The host's stable, opaque reference of the client.</param>
    /// <returns>The same id for the same reference: <c>hp</c> and 20 lower-case hexadecimal characters of its SHA-256 digest.</returns>
    /// <exception cref="ArgumentException"><paramref name="clientReference"/> is null, empty or white space.</exception>
    public static string For(string clientReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientReference);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clientReference))).ToLowerInvariant();
        return Prefix + digest[..DigestLength];
    }

    /// <summary>Tells whether a text is a customer id PayPal's vault accepts: 1 to 22 ASCII letters, digits, underscores or hyphens.</summary>
    /// <param name="customerId">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when PayPal takes it as <c>customer.id</c>.</returns>
    public static bool IsValid(string? customerId)
    {
        return customerId is { Length: > 0 and <= MaxLength }
            && customerId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    }
}
