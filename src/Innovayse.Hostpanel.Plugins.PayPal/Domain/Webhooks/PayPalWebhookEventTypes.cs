namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

/// <summary>The webhook event types this plugin understands; subscribe the webhook to these.</summary>
internal static class PayPalWebhookEventTypes
{
    /// <summary>A capture completed: the money arrived.</summary>
    public const string CaptureCompleted = "PAYMENT.CAPTURE.COMPLETED";

    /// <summary>A capture is held by PayPal and has not settled.</summary>
    public const string CapturePending = "PAYMENT.CAPTURE.PENDING";

    /// <summary>A capture was denied.</summary>
    public const string CaptureDenied = "PAYMENT.CAPTURE.DENIED";

    /// <summary>A captured payment was refunded.</summary>
    public const string CaptureRefunded = "PAYMENT.CAPTURE.REFUNDED";

    /// <summary>A captured payment was reversed (for example a chargeback).</summary>
    public const string CaptureReversed = "PAYMENT.CAPTURE.REVERSED";

    /// <summary>A payer opened a dispute.</summary>
    public const string DisputeCreated = "CUSTOMER.DISPUTE.CREATED";

    /// <summary>A dispute changed, for example a new offer or a new message.</summary>
    public const string DisputeUpdated = "CUSTOMER.DISPUTE.UPDATED";

    /// <summary>A dispute was resolved.</summary>
    public const string DisputeResolved = "CUSTOMER.DISPUTE.RESOLVED";

    /// <summary>Tells whether an event type is one of the types this plugin understands.</summary>
    /// <param name="eventType">The event type of a delivery.</param>
    /// <returns><see langword="true"/> for a capture or a dispute event listed here.</returns>
    public static bool IsKnown(string eventType)
    {
        return eventType is CaptureCompleted or CapturePending or CaptureDenied or CaptureRefunded or CaptureReversed
            or DisputeCreated or DisputeUpdated or DisputeResolved;
    }
}
