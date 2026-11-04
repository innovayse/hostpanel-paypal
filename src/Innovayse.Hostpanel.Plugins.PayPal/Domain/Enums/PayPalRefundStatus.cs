namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// The status of a refund as the Payments v2 API reports it. Read with <see cref="PayPalWire.Parse{TEnum}"/>.
/// Values start at 1.
/// </summary>
internal enum PayPalRefundStatus
{
    /// <summary>A status this plugin does not know; treated as a failed refund.</summary>
    Unknown = 1,

    /// <summary>The refund was cancelled.</summary>
    Cancelled = 2,

    /// <summary>The refund failed.</summary>
    Failed = 3,

    /// <summary>The refund is accepted and settles later; money will move back.</summary>
    Pending = 4,

    /// <summary>The refund completed.</summary>
    Completed = 5,
}
