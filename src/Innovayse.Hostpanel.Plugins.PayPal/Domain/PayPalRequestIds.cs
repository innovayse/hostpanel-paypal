using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>Builds the idempotency keys PayPal deduplicates a create, capture or refund call by.</summary>
internal static class PayPalRequestIds
{
    /// <summary>The prefix of the key of a create-order call.</summary>
    public const string OrderPrefix = "order";

    /// <summary>The prefix of the key of a capture call.</summary>
    public const string CapturePrefix = "capture";

    /// <summary>The prefix of the key of a refund call.</summary>
    public const string RefundPrefix = "refund";

    /// <summary>The prefix of the key of a charge to a saved account.</summary>
    public const string VaultChargePrefix = "vault-charge";

    /// <summary>The prefix of the key that exchanges a setup token.</summary>
    public const string PaymentTokenPrefix = "vault-token";

    /// <summary>The prefix of the key that opens a save-method session.</summary>
    public const string SetupTokenPrefix = "vault-setup";

    /// <summary>The longest <c>PayPal-Request-Id</c> PayPal accepts.</summary>
    private const int MaxLength = 108;

    /// <summary>The separator between the fields that are hashed; none of them can contain a line break, so two different sets never hash alike.</summary>
    private const char FieldSeparator = '\n';

    /// <summary>
    /// Builds the key for creating an order. It is a digest of everything that defines the order, so the same request
    /// repeated after a timeout returns the first order, while a request with a changed amount, currency or return
    /// address is a new key and never gets the earlier order back. The full digest is used and nothing is cut off, so two
    /// long order numbers that differ only at the end cannot collide.
    /// </summary>
    /// <param name="orderNumber">The host's order number.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="currencyAlpha">The alpha code of the currency.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <param name="payerEmail">The payer's e-mail address as the host sent it, or <see langword="null"/>; it is hashed as cleaned by <see cref="PayPalPayerEmail.Clean(string?)"/>, the value sent in the body, and a changed one is a new request, since PayPal refuses one id used with another body.</param>
    /// <param name="payerName">The payer's name as the host sent it, or <see langword="null"/>; hashed as split by <see
    /// cref="PayPalPayerName.Parse(string?)"/>, the value sent in the body.</param>
    /// <param name="billingCountry">The billing country as the host sent it, or <see langword="null"/>; hashed as
    /// cleaned by <see cref="PayPalBillingCountry.Clean(string?)"/>, the value sent in the body.</param>
    /// <param name="items">The order items the body carries, or <see langword="null"/> when it carries none; an item is
    /// hashed with the length of its name, since a name may hold a line break.</param>
    /// <param name="vaultCustomerId">The vault customer id the body saves the method under, or <see langword="null"/> when the payment does not save it.</param>
    /// <returns>The key, within PayPal's length limit.</returns>
    public static string ForOrder(string orderNumber, long amountMinor, string currencyAlpha, string returnUrl,
        string? payerEmail = null,
        string? payerName = null,
        string? billingCountry = null,
        IReadOnlyList<PayPalOrderItem>? items = null,
        string? vaultCustomerId = null)
    {
        var text = string.Join(
            FieldSeparator,
            orderNumber,
            amountMinor.ToString(CultureInfo.InvariantCulture),
            currencyAlpha,
            returnUrl);

        // The cleaned address, the very value sent in the body, so an address the body drops cannot change the key.
        // Added only when there is one, so the key of an order without an address stays what it was.
        if (PayPalPayerEmail.Clean(payerEmail) is { } email)
        {
            text += FieldSeparator + email;
        }

        // The same for the other optional members of the body: each is added only when it is sent, under a label so two
        // members can never read as one, and an order without them keeps its earlier key.
        if (PayPalPayerName.Parse(payerName) is { } name)
        {
            text += $"{FieldSeparator}name={name.GivenName}{FieldSeparator}{name.Surname}";
        }

        if (PayPalBillingCountry.Clean(billingCountry) is { } country)
        {
            text += $"{FieldSeparator}country={country}";
        }

        if (vaultCustomerId is not null)
        {
            // A payment that also saves the method is another request than one that does not: PayPal refuses one id used with another body.
            text += $"{FieldSeparator}vault={vaultCustomerId}";
        }

        foreach (var item in items ?? [])
        {
            text += $"{FieldSeparator}item={item.Name.Length}:{item.Name}"
                + $"{FieldSeparator}{item.Quantity}{FieldSeparator}{item.UnitAmountMinor}";
        }

        return $"hostpanel-{OrderPrefix}-{Digest(text)}";
    }

    /// <summary>
    /// Builds the key of a charge to a saved account from the host's idempotency key. The host reuses its key on every
    /// retry of one attempt, so a retry gets the first order back instead of charging again.
    /// </summary>
    /// <param name="idempotencyKey">The host's key, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key, within PayPal's length limit.</returns>
    /// <exception cref="ArgumentException"><paramref name="idempotencyKey"/> is null, empty or white space.</exception>
    public static string ForVaultCharge(string idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        return $"hostpanel-{VaultChargePrefix}-{Digest(idempotencyKey)}";
    }

    /// <summary>
    /// Builds the key that exchanges one setup token for a payment token; exchanging the same token twice answers the
    /// first payment token.
    /// </summary>
    /// <param name="setupTokenId">The setup token id.</param>
    /// <returns>The key, within PayPal's length limit.</returns>
    /// <exception cref="ArgumentException"><paramref name="setupTokenId"/> is null, empty or white space.</exception>
    public static string ForPaymentToken(string setupTokenId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setupTokenId);
        return $"hostpanel-{PaymentTokenPrefix}-{Digest(setupTokenId)}";
    }

    /// <summary>Builds the key that opens one save-method session; every session is a new operation.</summary>
    /// <returns>The key.</returns>
    public static string ForSetupToken()
    {
        return For(SetupTokenPrefix, Guid.NewGuid().ToString("N"));
    }

    /// <summary>Builds the key for capturing an order; capturing the same order twice is the same operation.</summary>
    /// <param name="orderId">The PayPal order id.</param>
    /// <returns>The key.</returns>
    public static string ForCapture(string orderId)
    {
        return For(CapturePrefix, orderId);
    }

    /// <summary>Builds a key for one refund. It is new on every call: two refunds of the same amount are both legitimate.</summary>
    /// <returns>The key.</returns>
    public static string ForRefund()
    {
        return For(RefundPrefix, Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Builds the key for a refund from the host's stable refund id. The host reuses the id on every retry of one refund
    /// and gives another refund another id, so a retry returns the first refund instead of making a second one.
    /// </summary>
    /// <param name="refundId">The host's refund id, opaque ASCII of at most 64 characters.</param>
    /// <returns>The key, within PayPal's length limit.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ForRefund(string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);
        return For(RefundPrefix, refundId);
    }

    /// <summary>
    /// Builds the key for one operation. The same key on a retry returns the first answer instead of acting twice.
    /// </summary>
    /// <param name="prefix">What the key is for, for example <c>order</c> or <c>capture</c>.</param>
    /// <param name="reference">The host's order number or the PayPal order id.</param>
    /// <returns>The key, within PayPal's length limit.</returns>
    private static string For(string prefix, string reference)
    {
        var key = $"hostpanel-{prefix}-{reference}";

        // A reference that does not fit is digested whole instead of cut, because a cut key makes two references that share
        // a beginning one operation.
        return key.Length <= MaxLength ? key : $"hostpanel-{prefix}-{Digest(reference)}";
    }

    /// <summary>Hashes a text to lower-case hexadecimal.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character SHA-256 digest.</returns>
    private static string Digest(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
