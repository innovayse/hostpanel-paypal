using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

/// <summary>What this plugin reads from a verified webhook event: only what it records and logs.</summary>
/// <param name="Id">The PayPal event id; the same event is delivered again until it is acknowledged, so a consumer deduplicates by it.</param>
/// <param name="EventType">The event type, for example <see cref="PayPalWebhookEventTypes.CaptureCompleted"/>.</param>
/// <param name="GatewayOrderId">The PayPal order id the capture belongs to, which is the host's gateway order id; <see langword="null"/> when the event does not carry it.</param>
/// <param name="State">The payment state the event implies, or <see langword="null"/> for an event type that implies none.</param>
/// <param name="Reason">
/// PayPal's reason word for a pending capture (for example <c>ECHECK</c>) or for a dispute (for example
/// <c>MERCHANDISE_OR_SERVICE_NOT_RECEIVED</c>); <see langword="null"/> when the event carries none or the word is not a plain
/// code, so no free text from PayPal ever reaches a log.
/// </param>
/// <param name="CaptureId">
/// The capture the event is about: the resource id of a capture event, or the seller transaction of a dispute; <see langword="null"/>
/// when the event names none. It lets the plugin find the order of a dispute, which names none itself.
/// </param>
internal sealed record PayPalWebhookEvent(
    string? Id,
    string EventType,
    string? GatewayOrderId,
    GatewayPaymentState? State,
    string? Reason,
    string? CaptureId = null);
