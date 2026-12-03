namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// The status of the vault entry an order reports under <c>payment_source.paypal.attributes.vault</c>. Read with
/// <see cref="PayPalWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum PayPalVaultStatus
{
    /// <summary>A status this plugin does not know; the method is not reported as saved.</summary>
    Unknown = 1,

    /// <summary>PayPal made the id but has not stored the method yet.</summary>
    Created = 2,

    /// <summary>The payer approved saving the method.</summary>
    Approved = 3,

    /// <summary>The method is stored and can be charged by its id.</summary>
    Vaulted = 4,
}
