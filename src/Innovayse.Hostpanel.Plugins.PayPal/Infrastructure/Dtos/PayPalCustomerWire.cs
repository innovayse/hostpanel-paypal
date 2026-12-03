using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>customer</c> object of a vault resource.</summary>
/// <param name="Id">The vault customer id.</param>
internal sealed record PayPalCustomerWire(
    [property: JsonPropertyName("id")] string? Id);
