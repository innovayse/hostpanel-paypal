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
}
