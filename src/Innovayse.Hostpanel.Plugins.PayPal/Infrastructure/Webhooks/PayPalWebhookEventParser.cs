using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;

/// <summary>Reads the fields this plugin needs out of a webhook event body.</summary>
internal static class PayPalWebhookEventParser
{
    /// <summary>
    /// Parses an event body. Only call this for a delivery whose signature PayPal has confirmed.
    /// </summary>
    /// <param name="body">The raw event body.</param>
    /// <returns>The event, or <see langword="null"/> when the body is not JSON or has no event type.</returns>
    public static PayPalWebhookEvent? Parse(string body)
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
            var captureId = resource is { } res ? Text(res, "id") : null;
            return new PayPalWebhookEvent(Text(root, "id"), eventType, captureId, OrderIdOf(resource), StateOf(eventType));
        }
        catch (JsonException)
        {
            return null;
        }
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
