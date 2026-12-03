using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The answer of <c>GET /v1/customer/disputes</c>.</summary>
/// <param name="Items">The disputes found; absent when there are none.</param>
internal sealed record PayPalDisputeListWire(
    [property: JsonPropertyName("items")] IReadOnlyList<PayPalDisputeWire>? Items);
