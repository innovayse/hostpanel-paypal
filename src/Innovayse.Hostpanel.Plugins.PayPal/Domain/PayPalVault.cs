namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>The vault entry an order reports when the payer let the payment method be saved.</summary>
/// <param name="Id">The payment token id; the method reference the host charges later.</param>
/// <param name="Status">The status word exactly as PayPal wrote it, for example <c>VAULTED</c>.</param>
/// <param name="CustomerId">The vault customer id the token belongs to, or <see langword="null"/> when PayPal stated none.</param>
internal sealed record PayPalVault(string? Id, string? Status, string? CustomerId);
