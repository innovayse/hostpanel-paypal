using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The answer of <c>POST /v2/payments/captures/{id}/refund</c>.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="Status">The refund status word, for example <c>COMPLETED</c>.</param>
internal sealed record PayPalRefundWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status)
{
    /// <summary>Converts the wire refund into the plugin's own refund.</summary>
    /// <returns>The refund.</returns>
    public PayPalRefund ToDomain()
    {
        return new PayPalRefund(Id, Status);
    }
}
