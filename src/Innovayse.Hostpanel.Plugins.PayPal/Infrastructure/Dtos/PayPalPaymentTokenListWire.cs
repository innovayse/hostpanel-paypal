using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>One page of a customer's payment tokens.</summary>
/// <param name="PaymentTokens">The tokens of the page.</param>
/// <param name="TotalPages">How many pages the customer's tokens fill.</param>
internal sealed record PayPalPaymentTokenListWire(
    [property: JsonPropertyName("payment_tokens")] IReadOnlyList<PayPalPaymentTokenWire>? PaymentTokens,
    [property: JsonPropertyName("total_pages")] int TotalPages = 1);
