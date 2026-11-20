using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The details PayPal gives for the status of a capture.</summary>
/// <param name="Reason">The reason word of a pending capture, for example <c>ECHECK</c>.</param>
internal sealed record PayPalStatusDetailsWire(
    [property: JsonPropertyName("reason")] string? Reason);
