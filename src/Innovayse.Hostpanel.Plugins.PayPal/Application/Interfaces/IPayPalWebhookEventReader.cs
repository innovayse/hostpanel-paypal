using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;

/// <summary>The port that reads the event of a webhook delivery whose signature PayPal has confirmed.</summary>
internal interface IPayPalWebhookEventReader
{
    /// <summary>Reads an event body.</summary>
    /// <param name="body">The raw event body.</param>
    /// <returns>The event, or <see langword="null"/> when the body is not JSON or has no event type.</returns>
    PayPalWebhookEvent? Parse(string body);
}
