using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;

/// <summary>The calls this plugin makes to PayPal. The application layer depends on this port, never on the HTTP client behind it.</summary>
internal interface IPayPalApi
{
    /// <summary>Creates an order. PayPal answers with the order id and the page to send the payer to.</summary>
    /// <param name="instruction">The payment to start.</param>
    /// <param name="currency">The currency to charge in.</param>
    /// <param name="brandName">The name shown on the checkout page, or <see langword="null"/> for the account's own.</param>
    /// <param name="requestId">The idempotency key; the same key returns the first order instead of creating another.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created order.</returns>
    Task<PayPalOrder> CreateOrderAsync(
        PaymentInstruction instruction, PayPalCurrency currency, string? brandName, string requestId, CancellationToken ct);

    /// <summary>Reads an order.</summary>
    /// <param name="orderId">The PayPal order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order.</returns>
    Task<PayPalOrder> GetOrderAsync(string orderId, CancellationToken ct);

    /// <summary>Captures an approved order. The call is idempotent for one order: a repeat returns the first result.</summary>
    /// <param name="orderId">The PayPal order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order with its capture.</returns>
    Task<PayPalOrder> CaptureOrderAsync(string orderId, CancellationToken ct);

    /// <summary>
    /// Reads a capture on its own, which is the only read that states the order the capture belongs to.
    /// </summary>
    /// <param name="captureId">The PayPal capture id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The capture.</returns>
    Task<PayPalCapture> GetCaptureAsync(string captureId, CancellationToken ct);

    /// <summary>Refunds a capture, fully or partly.</summary>
    /// <param name="captureId">The PayPal capture id.</param>
    /// <param name="currency">The currency of the capture.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <param name="requestId">The idempotency key of this refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<PayPalRefund> RefundCaptureAsync(string captureId, PayPalCurrency currency, long amountMinor, string requestId, CancellationToken ct);

    /// <summary>Asks PayPal for a fresh access token with the saved credentials, which proves they are accepted in this mode.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when PayPal has issued a token.</returns>
    /// <remarks>PayPal refusing the credentials, or not being reachable, is raised as the plugin's API exception.</remarks>
    Task VerifyCredentialsAsync(CancellationToken ct);

    /// <summary>Asks PayPal whether a webhook delivery is genuine.</summary>
    /// <param name="webhookId">The id of the webhook registered with PayPal.</param>
    /// <param name="delivery">The delivery as received.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> only when PayPal confirmed the signature.</returns>
    Task<bool> VerifyWebhookSignatureAsync(string webhookId, PayPalWebhookDelivery delivery, CancellationToken ct);

    /// <summary>Reads a refund on its own, to learn whether one PayPal accepted earlier has settled.</summary>
    /// <param name="refundId">The PayPal refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refund.</returns>
    Task<PayPalRefund> GetRefundAsync(string refundId, CancellationToken ct);

    /// <summary>Opens a vault session in which the payer approves saving a PayPal account.</summary>
    /// <param name="customerId">The vault customer id the saved account is kept under.</param>
    /// <param name="returnUrl">The address the payer is returned to.</param>
    /// <param name="brandName">The name shown on PayPal's page, or <see langword="null"/> for the account's own.</param>
    /// <param name="requestId">The idempotency key of the session.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The setup token, with the page to send the payer to.</returns>
    Task<PayPalSetupToken> CreateSetupTokenAsync(
        string customerId, string returnUrl, string? brandName, string requestId, CancellationToken ct);

    /// <summary>Reads a setup token.</summary>
    /// <param name="setupTokenId">The setup token id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The setup token, or <see langword="null"/> when PayPal does not know it.</returns>
    Task<PayPalSetupToken?> GetSetupTokenAsync(string setupTokenId, CancellationToken ct);

    /// <summary>Exchanges an approved setup token for a payment token. The call is idempotent for one setup token.</summary>
    /// <param name="setupTokenId">The approved setup token id.</param>
    /// <param name="requestId">The idempotency key of the exchange.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment token.</returns>
    Task<PayPalPaymentToken> CreatePaymentTokenAsync(string setupTokenId, string requestId, CancellationToken ct);

    /// <summary>Reads a payment token.</summary>
    /// <param name="paymentTokenId">The payment token id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payment token, or <see langword="null"/> when PayPal does not know it.</returns>
    Task<PayPalPaymentToken?> GetPaymentTokenAsync(string paymentTokenId, CancellationToken ct);

    /// <summary>Lists the saved PayPal accounts of a vault customer, reading every page.</summary>
    /// <param name="customerId">The vault customer id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The saved accounts; empty when there are none. Another kind of saved method is left out.</returns>
    Task<IReadOnlyList<PayPalPaymentToken>> ListPaymentTokensAsync(string customerId, CancellationToken ct);

    /// <summary>Deletes a payment token. Deleting one PayPal no longer knows is not an error.</summary>
    /// <param name="paymentTokenId">The payment token id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the token is gone.</returns>
    Task DeletePaymentTokenAsync(string paymentTokenId, CancellationToken ct);

    /// <summary>Charges a saved PayPal account with an immediate capture, without the payer.</summary>
    /// <param name="paymentTokenId">The payment token id.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="invoiceReference">The host's invoice reference.</param>
    /// <param name="returnUrl">The address the payer returns to when PayPal asks them to confirm, or <see langword="null"/>.</param>
    /// <param name="requestId">The idempotency key of the charge; the same key returns the first order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when PayPal refused to create it (an HTTP 422, such as a declined account).</returns>
    Task<PayPalOrder?> ChargePaymentTokenAsync(
        string paymentTokenId,
        PayPalCurrency currency,
        long amountMinor,
        string invoiceReference,
        string? returnUrl,
        string requestId,
        CancellationToken ct);

    /// <summary>Asks whether PayPal decided a dispute about a capture for the payer, which took the money back from the merchant.</summary>
    /// <param name="captureId">The PayPal capture id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> only when a resolved dispute about the capture names the payer's favour.</returns>
    /// <remarks>PayPal not answering, or the app lacking the disputes permission, is raised as the plugin's API exception, so a capture is never called reversed on a guess.</remarks>
    Task<bool> HasBuyerFavourDisputeAsync(string captureId, CancellationToken ct);
}
