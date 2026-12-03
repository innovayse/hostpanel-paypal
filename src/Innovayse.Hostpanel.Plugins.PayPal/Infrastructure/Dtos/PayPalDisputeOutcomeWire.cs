using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The outcome of a resolved dispute.</summary>
/// <param name="OutcomeCode">The outcome word, for example <c>RESOLVED_BUYER_FAVOUR</c>.</param>
internal sealed record PayPalDisputeOutcomeWire(
    [property: JsonPropertyName("outcome_code")] string? OutcomeCode);
