using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>A money amount as PayPal writes it: an alphabetic currency and the value as decimal text.</summary>
/// <param name="CurrencyCode">The alphabetic ISO 4217 currency code, for example <c>USD</c>.</param>
/// <param name="Value">The amount as decimal text with a dot, for example <c>10.50</c>.</param>
internal sealed record PayPalMoneyWire(
    [property: JsonPropertyName("currency_code")] string? CurrencyCode,
    [property: JsonPropertyName("value")] string? Value);
