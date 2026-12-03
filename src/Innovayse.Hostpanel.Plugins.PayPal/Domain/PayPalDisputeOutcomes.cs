namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>The dispute outcome words this plugin acts on, from the Customer Disputes API.</summary>
internal static class PayPalDisputeOutcomes
{
    /// <summary>The dispute was decided for the payer: PayPal took the money back from the merchant.</summary>
    public const string ResolvedBuyerFavour = "RESOLVED_BUYER_FAVOUR";
}
