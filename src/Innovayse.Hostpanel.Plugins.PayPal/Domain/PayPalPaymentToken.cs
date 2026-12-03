namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>A payment token: a PayPal account the payer saved, chargeable without the payer by its id.</summary>
/// <param name="Id">The payment token id; the method reference the host passes to a charge.</param>
/// <param name="CustomerId">The vault customer id the token belongs to, or <see langword="null"/> when PayPal stated none.</param>
internal sealed record PayPalPaymentToken(string? Id, string? CustomerId);
