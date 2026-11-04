using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The answer of <c>POST /v1/notifications/verify-webhook-signature</c>.</summary>
/// <param name="VerificationStatus"><c>SUCCESS</c> when the delivery is genuine, <c>FAILURE</c> otherwise.</param>
internal sealed record PayPalVerifyWire(
    [property: JsonPropertyName("verification_status")] string? VerificationStatus);
