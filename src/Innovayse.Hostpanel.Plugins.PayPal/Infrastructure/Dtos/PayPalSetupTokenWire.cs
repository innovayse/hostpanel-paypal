using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>A vault setup token as the Vault v3 API returns it.</summary>
/// <param name="Id">The setup token id.</param>
/// <param name="Status">The status word, for example <c>PAYER_ACTION_REQUIRED</c> or <c>APPROVED</c>.</param>
/// <param name="Links">The links of the token, including the page the payer is sent to.</param>
internal sealed record PayPalSetupTokenWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("links")] IReadOnlyList<PayPalLinkWire>? Links = null)
{
    /// <summary>Converts the wire setup token into the plugin's own; the payer is sent to the <c>approve</c> link.</summary>
    /// <returns>The setup token.</returns>
    public PayPalSetupToken ToDomain()
    {
        return new PayPalSetupToken(Id, Status, Links?.FirstOrDefault(l => l.Rel is "approve")?.Href);
    }
}
