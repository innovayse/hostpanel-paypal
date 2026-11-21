using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The ids PayPal links to a capture, from the <c>related_ids</c> object of its supplementary data.</summary>
/// <param name="OrderId">The id of the order the capture was taken for.</param>
internal sealed record PayPalRelatedIdsWire(
    [property: JsonPropertyName("order_id")] string? OrderId);
