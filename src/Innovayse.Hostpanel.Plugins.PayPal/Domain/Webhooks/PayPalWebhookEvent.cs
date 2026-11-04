using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

/// <summary>What this plugin reads from a verified webhook event.</summary>
/// <param name="Id">The PayPal event id; the same event is delivered again until it is acknowledged, so a consumer deduplicates by it.</param>
/// <param name="EventType">The event type, for example <see cref="PayPalWebhookEventTypes.CaptureCompleted"/>.</param>
/// <param name="CaptureId">The id of the capture the event is about, when it is about one.</param>
/// <param name="GatewayOrderId">The PayPal order id the capture belongs to, which is the host's gateway order id; <see langword="null"/> when the event does not carry it.</param>
/// <param name="State">The payment state the event implies, or <see langword="null"/> for an event type that implies none.</param>
public sealed record PayPalWebhookEvent(
    string? Id,
    string EventType,
    string? CaptureId,
    string? GatewayOrderId,
    GatewayPaymentState? State);
