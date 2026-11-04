using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The OAuth 2.0 token response of <c>POST /v1/oauth2/token</c>.</summary>
/// <param name="AccessToken">The bearer token for the next calls.</param>
/// <param name="ExpiresIn">The lifetime of the token in seconds.</param>
internal sealed record PayPalTokenWire(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);
