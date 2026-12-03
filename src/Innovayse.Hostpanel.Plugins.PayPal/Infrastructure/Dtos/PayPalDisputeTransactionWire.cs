using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>A transaction a dispute is about.</summary>
/// <param name="SellerTransactionId">The merchant's transaction id, which is the capture id of this plugin's payments.</param>
internal sealed record PayPalDisputeTransactionWire(
    [property: JsonPropertyName("seller_transaction_id")] string? SellerTransactionId);
