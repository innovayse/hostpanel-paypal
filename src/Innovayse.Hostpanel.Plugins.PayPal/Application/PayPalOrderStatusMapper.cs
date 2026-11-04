using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>Turns a PayPal order into the status the host understands.</summary>
internal static class PayPalOrderStatusMapper
{
    /// <summary>
    /// Maps an order. Only a completed order with a completed (or partly refunded) capture is paid; everything PayPal has not
    /// finished is pending, and a voided order or a denied or failed capture is declined. A fully refunded capture is
    /// pending, not declined: the SDK has no refunded state, and declined tells the host the session is dead so another
    /// payment may open against money that was taken and returned. Pending keeps the host waiting and credits nothing, so
    /// an operator settles it.
    /// </summary>
    /// <param name="order">The order as PayPal reports it.</param>
    /// <returns>The mapped status, with the capture id as transaction id and the captured amount when paid.</returns>
    public static GatewayPaymentStatus Map(PayPalOrder order)
    {
        var orderStatus = PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown);
        switch (orderStatus)
        {
            case PayPalOrderStatus.Voided:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, order.Status);
            case PayPalOrderStatus.Completed:
                return MapCompleted(order);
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
    /// <returns>The mapped status.</returns>
    private static GatewayPaymentStatus MapCompleted(PayPalOrder order)
    {
        var capture = order.Captures.LastOrDefault();
        if (capture is null)
        {
            // Completed without a capture should not happen; never call it paid.
            return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, $"{order.Status}/none");
        }

        var raw = $"{order.Status}/{capture.Status}";
        switch (PayPalWire.Parse(capture.Status, PayPalCaptureStatus.Unknown))
        {
            case PayPalCaptureStatus.Completed:
            case PayPalCaptureStatus.PartiallyRefunded:
                var currency = PayPalCurrencies.FromAlpha(capture.CurrencyCode);
                return new GatewayPaymentStatus(
                    GatewayPaymentState.Paid,
                    capture.Id,
                    raw,
                    currency is null ? null : PayPalCurrencies.ToMinor(capture.Value, currency),
                    currency?.Numeric);
            case PayPalCaptureStatus.Declined:
            case PayPalCaptureStatus.Failed:
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, raw);
            default:
                return new GatewayPaymentStatus(GatewayPaymentState.Pending, null, raw);
        }
    }
}
