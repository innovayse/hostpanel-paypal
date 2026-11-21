using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>One capture of a purchase unit.</summary>
/// <param name="Id">The capture id, the reference a refund is made against.</param>
/// <param name="Status">The capture status word, for example <c>COMPLETED</c>.</param>
/// <param name="Amount">The captured amount.</param>
/// <param name="StatusDetails">The details of the status; for a pending capture they hold the reason it is held.</param>
/// <param name="SupplementaryData">
/// The ids of the resources the capture belongs to; only a capture read on its own carries them.
/// </param>
internal sealed record PayPalCaptureWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("amount")] PayPalMoneyWire? Amount = null,
    [property: JsonPropertyName("status_details")] PayPalStatusDetailsWire? StatusDetails = null,
    [property: JsonPropertyName("supplementary_data")] PayPalSupplementaryDataWire? SupplementaryData = null)
{
    /// <summary>Converts the wire capture into the plugin's own capture.</summary>
    /// <returns>The capture.</returns>
    public PayPalCapture ToDomain()
    {
        return new PayPalCapture(
            Id,
            Status,
            Amount?.CurrencyCode,
            Amount?.Value,
            PayPalReasonCode.Clean(StatusDetails?.Reason),
            SupplementaryData?.RelatedIds?.OrderId);
    }
}
