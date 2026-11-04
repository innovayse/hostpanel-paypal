using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>One HATEOAS link of a PayPal response.</summary>
/// <param name="Href">The absolute URL.</param>
/// <param name="Rel">The relation, for example <c>payer-action</c> or <c>approve</c>.</param>
/// <param name="Method">The HTTP method the link expects, when PayPal states it.</param>
internal sealed record PayPalLinkWire(
    [property: JsonPropertyName("href")] string? Href,
    [property: JsonPropertyName("rel")] string? Rel,
    [property: JsonPropertyName("method")] string? Method = null);
