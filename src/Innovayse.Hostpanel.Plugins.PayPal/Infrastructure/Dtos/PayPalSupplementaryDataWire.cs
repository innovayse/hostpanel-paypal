using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>supplementary_data</c> object of a capture.</summary>
/// <param name="RelatedIds">The ids of the resources the capture belongs to.</param>
internal sealed record PayPalSupplementaryDataWire(
    [property: JsonPropertyName("related_ids")] PayPalRelatedIdsWire? RelatedIds);
