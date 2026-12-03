using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>paypal</c> object of a payment source. Only what the plugin reads is declared; the payer's name, address and e-mail are not.</summary>
/// <param name="Attributes">The attributes of the payment source, which carry the vault entry.</param>
internal sealed record PayPalWalletWire(
    [property: JsonPropertyName("attributes")] PayPalWalletAttributesWire? Attributes);
