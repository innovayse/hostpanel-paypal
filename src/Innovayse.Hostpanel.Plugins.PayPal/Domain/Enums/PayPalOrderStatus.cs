namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// The status of a PayPal order as the Orders v2 API reports it (<c>CREATED</c>, <c>PAYER_ACTION_REQUIRED</c> and so
/// on). Read with <see cref="PayPalWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum PayPalOrderStatus
{
    /// <summary>A status this plugin does not know; treated as not finished.</summary>
    Unknown = 1,

    /// <summary>The order exists and the payer has not approved it yet.</summary>
    Created = 2,

    /// <summary>The order was saved for later.</summary>
    Saved = 3,

    /// <summary>The payer approved the order; it must still be captured.</summary>
    Approved = 4,

    /// <summary>All purchase units were voided.</summary>
    Voided = 5,

    /// <summary>The order was captured.</summary>
    Completed = 6,

    /// <summary>The order waits for the payer to act on the PayPal page.</summary>
    PayerActionRequired = 7,
}
