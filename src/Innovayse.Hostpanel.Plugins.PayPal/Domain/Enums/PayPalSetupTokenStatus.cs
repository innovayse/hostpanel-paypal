namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// The status of a vault setup token as the Vault v3 API reports it. Read with <see cref="PayPalWire.Parse{TEnum}"/>.
/// Values start at 1.
/// </summary>
internal enum PayPalSetupTokenStatus
{
    /// <summary>A status this plugin does not know; the payer has not finished, so nothing is stored.</summary>
    Unknown = 1,

    /// <summary>The token exists and the payer has not been sent to PayPal yet.</summary>
    Created = 2,

    /// <summary>The payer has to approve the saving on PayPal's page.</summary>
    PayerActionRequired = 3,

    /// <summary>The payer approved; the setup token can now be exchanged for a payment token.</summary>
    Approved = 4,
}
