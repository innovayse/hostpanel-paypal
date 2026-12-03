using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>attributes</c> object of an order's PayPal payment source.</summary>
/// <param name="Vault">The vault entry, present when the payer let the method be saved.</param>
internal sealed record PayPalWalletAttributesWire(
    [property: JsonPropertyName("vault")] PayPalVaultWire? Vault);
