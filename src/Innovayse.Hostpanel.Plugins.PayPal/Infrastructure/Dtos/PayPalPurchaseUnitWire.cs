using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>One purchase unit of an order; this plugin always creates exactly one.</summary>
/// <param name="Payments">What was captured; absent before the first capture.</param>
internal sealed record PayPalPurchaseUnitWire(
    [property: JsonPropertyName("payments")] PayPalPaymentsWire? Payments);
