namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// The status of one capture inside an order (<c>COMPLETED</c>, <c>PARTIALLY_REFUNDED</c> and so on), as the Payments
/// v2 API reports it. Read with <see cref="PayPalWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum PayPalCaptureStatus
{
    /// <summary>A status this plugin does not know; treated as not finished.</summary>
    Unknown = 1,

    /// <summary>The funds were captured and are available.</summary>
    Completed = 2,

    /// <summary>PayPal declined the capture.</summary>
    Declined = 3,

    /// <summary>Part of the captured amount was refunded; the rest is still held.</summary>
    PartiallyRefunded = 4,

    /// <summary>The capture is held by PayPal (for example for review) and has not settled yet.</summary>
    Pending = 5,

    /// <summary>The whole captured amount was refunded.</summary>
    Refunded = 6,

    /// <summary>The capture failed.</summary>
    Failed = 7,
}
