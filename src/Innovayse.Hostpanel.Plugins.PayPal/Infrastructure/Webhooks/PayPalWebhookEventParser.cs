using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;

/// <summary>Reads the fields this plugin needs out of a webhook event body.</summary>
internal sealed class PayPalWebhookEventParser : IPayPalWebhookEventReader
{
    /// <inheritdoc/>
    /// <remarks>Only call this for a delivery whose signature PayPal has confirmed.</remarks>
    public PayPalWebhookEvent? Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "event_type") is not { Length: > 0 } eventType)
            {
                return null;
            }

            var resource = root.TryGetProperty("resource", out var r) && r.ValueKind == JsonValueKind.Object ? r : (JsonElement?)null;
            return new PayPalWebhookEvent(
                Text(root, "id"), eventType, OrderIdOf(resource), StateOf(eventType), ReasonOf(eventType, resource), CaptureIdOf(eventType, resource));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the reason word of an event that has one: <c>resource.status_details.reason</c> of a pending capture, or
    /// <c>resource.reason</c> of a dispute. It is kept only when it is a plain code (<see cref="PayPalReasonCode"/>), since the word is logged.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <param name="resource">The <c>resource</c> object, if the event has one.</param>
    /// <returns>The reason code, or <see langword="null"/>.</returns>
    private static string? ReasonOf(string eventType, JsonElement? resource)
    {
        if (resource is not { } res)
        {
            return null;
        }

        string? reason = null;
        if (eventType == PayPalWebhookEventTypes.CapturePending)
        {
            reason = res.TryGetProperty("status_details", out var details) && details.ValueKind == JsonValueKind.Object
                ? Text(details, "reason")
                : null;
        }
        else if (eventType is PayPalWebhookEventTypes.DisputeCreated or PayPalWebhookEventTypes.DisputeUpdated or PayPalWebhookEventTypes.DisputeResolved)
        {
            reason = Text(res, "reason");
        }

        return PayPalReasonCode.Clean(reason);
    }

    /// <summary>
    /// Finds the capture an event is about: the <c>resource.id</c> of a capture event, or the seller transaction of the first
    /// disputed transaction of a dispute, which is the capture id of this plugin's payments.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <param name="resource">The <c>resource</c> object, if the event has one.</param>
    /// <returns>The capture id, or <see langword="null"/>.</returns>
    private static string? CaptureIdOf(string eventType, JsonElement? resource)
    {
        if (resource is not { } res)
        {
            return null;
        }

        if (eventType is PayPalWebhookEventTypes.DisputeCreated or PayPalWebhookEventTypes.DisputeUpdated or PayPalWebhookEventTypes.DisputeResolved)
        {
            return res.TryGetProperty("disputed_transactions", out var transactions)
                && transactions.ValueKind == JsonValueKind.Array
                && transactions.GetArrayLength() > 0
                && transactions[0].ValueKind == JsonValueKind.Object
                    ? Text(transactions[0], "seller_transaction_id")
                    : null;
        }

        return Text(res, "id");
    }

    /// <summary>Finds the order id in <c>resource.supplementary_data.related_ids.order_id</c>.</summary>
    /// <param name="resource">The <c>resource</c> object, if the event has one.</param>
    /// <returns>The order id, or <see langword="null"/>.</returns>
    private static string? OrderIdOf(JsonElement? resource)
    {
        if (resource is { } res
            && res.TryGetProperty("supplementary_data", out var supplementary)
            && supplementary.ValueKind == JsonValueKind.Object
            && supplementary.TryGetProperty("related_ids", out var related)
            && related.ValueKind == JsonValueKind.Object)
        {
            return Text(related, "order_id");
        }

        return null;
    }

    /// <summary>
    /// Maps an event type to the payment state it implies. A refund and a reversal imply none: money moved back, and
    /// declined would tell the host the payment never happened.
    /// </summary>
    /// <param name="eventType">The event type.</param>
    /// <returns>The state, or <see langword="null"/> for a type that implies none.</returns>
    private static GatewayPaymentState? StateOf(string eventType)
    {
        return eventType switch
        {
            PayPalWebhookEventTypes.CaptureCompleted => GatewayPaymentState.Paid,
            PayPalWebhookEventTypes.CapturePending => GatewayPaymentState.Pending,
            PayPalWebhookEventTypes.CaptureDenied => GatewayPaymentState.Declined,
            _ => null,
        };
    }

    /// <summary>Reads a string member of an object.</summary>
    /// <param name="element">The object.</param>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or <see langword="null"/> when the member is missing or not a string.</returns>
    private static string? Text(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}
