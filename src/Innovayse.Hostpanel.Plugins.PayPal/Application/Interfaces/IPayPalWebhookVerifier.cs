using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;

/// <summary>The port that asks PayPal whether a webhook delivery is genuine.</summary>
internal interface IPayPalWebhookVerifier
{
    /// <summary>Verifies a delivery with PayPal.</summary>
    /// <param name="delivery">The delivery exactly as received: headers and unmodified body.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The verdict; a failure to ask PayPal is <see cref="PayPalWebhookVerdict.Unavailable"/>, never an exception.</returns>
    Task<PayPalWebhookVerdict> VerifyAsync(PayPalWebhookDelivery delivery, CancellationToken ct);
}
