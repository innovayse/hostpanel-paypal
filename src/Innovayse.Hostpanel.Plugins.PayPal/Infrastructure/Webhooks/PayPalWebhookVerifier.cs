using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;

/// <summary>Asks PayPal to verify a webhook delivery with the saved webhook id and turns every failure to ask into a verdict.</summary>
internal sealed class PayPalWebhookVerifier : IPayPalWebhookVerifier
{
    /// <summary>The webhook id saved in the settings.</summary>
    private readonly string _webhookId;

    /// <summary>Builds the PayPal client; it throws when a required setting is missing.</summary>
    private readonly Func<IPayPalApi> _createClient;

    /// <summary>Structured logger; it never receives a header, a body or the text of a failure.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PayPalWebhookVerifier"/> class.</summary>
    /// <param name="webhookId">The webhook id saved in the settings.</param>
    /// <param name="createClient">Builds the PayPal client that verifies a delivery.</param>
    /// <param name="logger">Structured logger.</param>
    public PayPalWebhookVerifier(string webhookId, Func<IPayPalApi> createClient, ILogger logger)
    {
        _webhookId = webhookId;
        _createClient = createClient;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<PayPalWebhookVerdict> VerifyAsync(PayPalWebhookDelivery delivery, CancellationToken ct)
    {
        try
        {
            return await _createClient().VerifyWebhookSignatureAsync(_webhookId, delivery, ct)
                ? PayPalWebhookVerdict.Verified
                : PayPalWebhookVerdict.Rejected;
        }
        catch (Exception ex) when (ex is PayPalApiException or InvalidOperationException)
        {
            // Neither a confirmation nor a rejection. Only the exception type is logged, since its text can carry a vendor answer.
            _logger.LogError("A PayPal webhook could not be verified: {Failure}", ex.GetType().Name);
            return PayPalWebhookVerdict.Unavailable;
        }
    }
}
