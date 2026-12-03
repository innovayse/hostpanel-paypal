using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>Turns a PayPal order into the status the host understands.</summary>
internal static class PayPalOrderStatusMapper
{
    /// <summary>The reason logged when the order PayPal returned is not the order the host asked about.</summary>
    private const string OrderIdDiffers = "the order id differs from the requested one";

    /// <summary>The reason logged when the completed capture has no id to use as the transaction id.</summary>
    private const string CaptureIdMissing = "the capture has no id";

    /// <summary>The reason logged when the capture's currency is missing or one PayPal does not settle in.</summary>
    private const string CurrencyUnknown = "the captured currency is missing or unknown";

    /// <summary>The reason logged when the capture's amount is missing, unreadable, zero or negative.</summary>
    private const string AmountNotPositive = "the captured amount is missing or not positive";

    /// <summary>
    /// Maps an order. Only a completed order with a completed (or partly refunded) capture is paid; everything PayPal has not
    /// finished is pending, and a voided order or a denied or failed capture is declined. A fully refunded capture is
    /// pending, not declined: the SDK has no refunded state, and declined tells the host the session is dead so another
    /// payment may open against money that was taken and returned. Pending keeps the host waiting and credits nothing, so
    /// an operator settles it; the gateway turns it into a reversal only when PayPal's disputes say the payer won.
    /// </summary>
    /// <param name="order">The order as PayPal reports it.</param>
    /// <param name="requestedOrderId">The order id the host asked about; a paid order must carry exactly this id.</param>
    /// <param name="logger">Where a completed order that is held as pending is logged.</param>
    /// <returns>
    /// The mapped status, with the capture id as transaction id and the captured amount and currency when paid. A capture
    /// without an id, a known currency or a positive amount, or an order whose id is not the requested one, is pending.
    /// </returns>
    public static GatewayPaymentStatus Map(PayPalOrder order, string requestedOrderId, ILogger logger)
    {
        var orderStatus = PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown);
        switch (orderStatus)
        {
            case PayPalOrderStatus.Voided:
                // A voided order carries no reason: nobody paid and PayPal does not say why.
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, order.Status);
            case PayPalOrderStatus.Completed:
                return MapCompleted(order, requestedOrderId, logger);
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, order.Status);
        }
    }

    /// <summary>Finds the capture a refund can be made against: the latest one that holds money.</summary>
    /// <param name="order">The order as PayPal reports it.</param>
    /// <param name="includeFullyRefunded">
    /// Whether a fully refunded capture counts. A retry of a refund that already took the whole capture must still reach
    /// PayPal with the same request id to get the first refund back; PayPal itself refuses a new refund of a spent capture.
    /// </param>
    /// <returns>The capture, or <see langword="null"/> when the order has none that is completed or partly refunded (or refunded, when asked).</returns>
    public static PayPalCapture? FindRefundableCapture(PayPalOrder order, bool includeFullyRefunded = false)
    {
        return order.Captures.LastOrDefault(c =>
        {
            var status = PayPalWire.Parse(c.Status, PayPalCaptureStatus.Unknown);
            return status is PayPalCaptureStatus.Completed or PayPalCaptureStatus.PartiallyRefunded
                || (includeFullyRefunded && status == PayPalCaptureStatus.Refunded);
        });
    }

    /// <summary>Maps an order whose status is completed by the status of its capture.</summary>
    /// <param name="order">The completed order.</param>
    /// <param name="requestedOrderId">The order id the host asked about.</param>
    /// <param name="logger">Where a completed order that is held as pending is logged.</param>
    /// <returns>The mapped status.</returns>
    private static GatewayPaymentStatus MapCompleted(PayPalOrder order, string requestedOrderId, ILogger logger)
    {
        var capture = order.Captures.LastOrDefault();
        if (capture is null)
        {
            // Completed without a capture should not happen; never call it paid.
            return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, $"{order.Status}/none");
        }

        // A held capture says why (an eCheck still clearing, say), so the host and the operator can tell it from a plain pending one.
        var raw = capture.PendingReason is null ? $"{order.Status}/{capture.Status}" : $"{order.Status}/{capture.Status}/{capture.PendingReason}";
        switch (PayPalWire.Parse(capture.Status, PayPalCaptureStatus.Unknown))
        {
            case PayPalCaptureStatus.Completed:
            case PayPalCaptureStatus.PartiallyRefunded:
                return MapPaid(order, capture, raw, requestedOrderId, logger);
            case PayPalCaptureStatus.Declined:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, raw) { FailureReason = PaymentFailureReason.Declined };
            case PayPalCaptureStatus.Failed:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, raw) { FailureReason = PaymentFailureReason.ProcessingError };
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
        }
    }

    /// <summary>
    /// Maps a completed capture to paid, but only when PayPal states everything the host checks the payment against: the
    /// order is the one asked about, the capture has an id, the currency is one PayPal settles in and the amount is positive.
    /// The host skips its amount and currency check for a value that is missing, so a gap here would settle an invoice for any
    /// sum. Anything less is pending with a warning, which credits nothing and keeps the payment open for an operator.
    /// </summary>
    /// <param name="order">The completed order.</param>
    /// <param name="capture">The capture that completed it.</param>
    /// <param name="raw">The raw status text to report.</param>
    /// <param name="requestedOrderId">The order id the host asked about.</param>
    /// <param name="logger">Where a held payment is logged.</param>
    /// <returns>The paid status, or a pending one when something the host must check is missing.</returns>
    private static GatewayPaymentStatus MapPaid(
        PayPalOrder order, PayPalCapture capture, string raw, string requestedOrderId, ILogger logger)
    {
        if (!string.Equals(order.Id, requestedOrderId, StringComparison.Ordinal))
        {
            return Hold(raw, requestedOrderId, OrderIdDiffers, logger);
        }

        if (string.IsNullOrEmpty(capture.Id))
        {
            return Hold(raw, requestedOrderId, CaptureIdMissing, logger);
        }

        var currency = PayPalCurrencies.FromAlpha(capture.CurrencyCode);
        if (currency is null)
        {
            return Hold(raw, requestedOrderId, CurrencyUnknown, logger);
        }

        var amountMinor = PayPalCurrencies.ToMinor(capture.Value, currency);
        if (amountMinor is not > 0)
        {
            return Hold(raw, requestedOrderId, AmountNotPositive, logger);
        }

        return new GatewayPaymentStatus(GatewayPaymentState.Paid, capture.Id, raw, amountMinor, currency.Numeric, SavedMethodOf(order));
    }

    /// <summary>
    /// Reads the PayPal account the payer let be saved with the payment. It counts only when PayPal says the account is
    /// stored (<c>VAULTED</c>): an id PayPal has made but not stored cannot be charged yet, and a method the host holds
    /// but cannot charge is worse than none.
    /// </summary>
    /// <param name="order">The order as PayPal reports it.</param>
    /// <returns>The saved method, or <see langword="null"/> when no method was stored with the payment.</returns>
    public static SavedMethod? SavedMethodOf(PayPalOrder order)
    {
        return order.Vault is { Id: { Length: > 0 } id } vault
            && PayPalWire.Parse(vault.Status, PayPalVaultStatus.Unknown) == PayPalVaultStatus.Vaulted
                ? PayPalStoredCredentials.Method(id, false)
                : null;
    }

    /// <summary>Answers pending for a completed order that cannot be reported as paid, and logs why.</summary>
    /// <param name="raw">The raw status text to report.</param>
    /// <param name="requestedOrderId">The order id the host asked about.</param>
    /// <param name="reason">The fixed reason, never text taken from PayPal's answer.</param>
    /// <param name="logger">Where the warning is written.</param>
    /// <returns>The pending status.</returns>
    private static GatewayPaymentStatus Hold(string raw, string requestedOrderId, string reason, ILogger logger)
    {
        logger.LogWarning("PayPal order {OrderId} is completed but is held as pending: {Reason}", requestedOrderId, reason);
        return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
    }
}
