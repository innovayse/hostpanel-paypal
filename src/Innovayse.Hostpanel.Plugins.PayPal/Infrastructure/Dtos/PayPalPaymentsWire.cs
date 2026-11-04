using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>payments</c> block of a purchase unit.</summary>
/// <param name="Captures">The captures made for the purchase unit, oldest first; absent before the first capture.</param>
internal sealed record PayPalPaymentsWire(
    [property: JsonPropertyName("captures")] IReadOnlyList<PayPalCaptureWire>? Captures);
