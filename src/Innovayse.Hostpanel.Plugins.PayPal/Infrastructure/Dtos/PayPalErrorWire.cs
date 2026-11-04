using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>
/// The error body of a failed call. The REST APIs write <c>name</c>, <c>message</c> and <c>debug_id</c>; the token
/// endpoint writes <c>error</c> and <c>error_description</c> instead.
/// </summary>
/// <param name="Name">The error name, for example <c>INSTRUMENT_DECLINED</c>.</param>
/// <param name="DebugId">PayPal's correlation id, safe to quote to PayPal support.</param>
/// <param name="Error">The error name the token endpoint uses, for example <c>invalid_client</c>.</param>
internal sealed record PayPalErrorWire(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("debug_id")] string? DebugId,
    [property: JsonPropertyName("error")] string? Error);
