using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>A dispute as the Customer Disputes API returns it, in a list or on its own.</summary>
/// <param name="DisputeId">The dispute id.</param>
/// <param name="Status">The dispute status word, for example <c>RESOLVED</c>.</param>
/// <param name="DisputeOutcome">The outcome; present on a resolved dispute read on its own.</param>
/// <param name="DisputedTransactions">The transactions the dispute is about.</param>
internal sealed record PayPalDisputeWire(
    [property: JsonPropertyName("dispute_id")] string? DisputeId,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("dispute_outcome")] PayPalDisputeOutcomeWire? DisputeOutcome = null,
    [property: JsonPropertyName("disputed_transactions")] IReadOnlyList<PayPalDisputeTransactionWire>? DisputedTransactions = null);
