using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>
/// Receives the PayPal webhook the host forwards to the plugin's callback route: it asks PayPal to verify the delivery,
/// drops an event it has already seen and answers the plain text acknowledgement PayPal waits for: 200 for an accepted
/// or repeated delivery, 400 for one PayPal did not confirm, 500 when PayPal could not be asked (so it sends the delivery
/// again).
/// </summary>
/// <remarks>
/// The event never decides a payment's state: payments settle through
/// <see cref="PayPalPaymentGateway.GetStatusAsync(string, CancellationToken)"/>, which the host calls and which always reads
/// PayPal's own state, the dispute outcome included. A verified event is recorded once in the plugin store, for a limited
/// time, and logged; disputes, reversals and denials are logged as warnings. When an event names an order, or names a capture
/// whose order PayPal can tell (a resolved dispute names only the capture), and the host offers
/// <see cref="IPluginHostPaymentApi"/>, the endpoint asks the host to read that order now, which is how a refund, a denial or a
/// charge-back reaches the host before its own schedule would. That is only a hint the host may ignore: the plugin never marks
/// anything paid or reversed itself.
/// </remarks>
internal sealed class PayPalWebhookEndpoint
{
    /// <summary>The callback path declared in <c>plugin.json</c> under <c>api.callbacks</c>; the host serves it at <c>/api/plugins/paypal/callback/webhook</c>.</summary>
    public const string Route = "/webhook";

    /// <summary>The media type of every answer: PayPal reads only the status.</summary>
    private const string TextPlain = "text/plain; charset=utf-8";

    /// <summary>The acknowledgement body of an accepted delivery.</summary>
    private const string Acknowledged = "OK";

    /// <summary>The body of a delivery PayPal did not confirm; it names nothing about why, so it teaches a forger nothing.</summary>
    private const string Refused = "Invalid signature";

    /// <summary>The body answered when the plugin has no webhook id and so can verify nothing.</summary>
    private const string NotConfigured = "Webhook is not configured";

    /// <summary>The body answered when PayPal could not be asked, so PayPal sends the delivery again.</summary>
    private const string Unavailable = "Verification is unavailable";

    /// <summary>The prefix of the store key under which a seen event is recorded.</summary>
    private const string EventKeyPrefix = "paypal:event:";

    /// <summary>How long a seen event is remembered: past PayPal's retry window (it retries for three days), and inside the store's limit.</summary>
    private static readonly TimeSpan EventRetention = TimeSpan.FromDays(7);

    /// <summary>Asks PayPal whether a delivery is genuine; null when no webhook id is saved, so nothing can be verified.</summary>
    private readonly IPayPalWebhookVerifier? _verifier;

    /// <summary>Reads the event of a verified delivery.</summary>
    private readonly IPayPalWebhookEventReader _reader;

    /// <summary>Gives the client that asks PayPal which order a capture belongs to.</summary>
    private readonly Func<IPayPalApi> _client;

    /// <summary>Structured logger; it never receives a header or a body.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PayPalWebhookEndpoint"/> class.</summary>
    /// <param name="verifier">Asks PayPal whether a delivery is genuine; null when no webhook id is saved.</param>
    /// <param name="reader">Reads the event of a verified delivery.</param>
    /// <param name="client">Gives the client that asks PayPal which order a capture belongs to.</param>
    /// <param name="logger">Structured logger.</param>
    public PayPalWebhookEndpoint(
        IPayPalWebhookVerifier? verifier, IPayPalWebhookEventReader reader, Func<IPayPalApi> client, ILogger logger)
    {
        _verifier = verifier;
        _reader = reader;
        _client = client;
        _logger = logger;
    }

    /// <summary>Answers one delivery.</summary>
    /// <param name="call">The callback call the host forwarded: raw body, headers and the plugin store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A raw reply: 200, 400 or 500 as plain text, or a problem for a call that is not the callback route.</returns>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.Area != PluginArea.Callback || call.Method != PluginRouteMethod.Post || call.Route != Route)
        {
            // The host only forwards declared callback routes; this guards a call made some other way.
            return PluginReply.Problem(404, "route_not_found");
        }

        if (_verifier is null)
        {
            _logger.LogWarning("A PayPal webhook arrived but webhook_id is not set, so it cannot be verified");
            return Text(400, NotConfigured);
        }

        var delivery = PayPalWebhookDelivery.FromHeaders(FirstValues(call.Headers), Encoding.UTF8.GetString(call.Body.Span));
        var verdict = await _verifier.VerifyAsync(delivery, ct);
        if (verdict == PayPalWebhookVerdict.Unavailable)
        {
            // Neither a confirmation nor a rejection: a non 2xx answer makes PayPal deliver the event again.
            return Text(500, Unavailable);
        }

        if (verdict != PayPalWebhookVerdict.Verified)
        {
            _logger.LogWarning("A PayPal webhook delivery failed signature verification and was ignored");
            return Text(400, Refused);
        }

        // An event the plugin does not act on, or one without a usable id, is acknowledged and dropped: a non 2xx answer
        // would only make PayPal send it again.
        var webhookEvent = _reader.Parse(delivery.Body);
        if (webhookEvent?.Id is not { Length: > 0 } eventId
            || !PayPalWebhookEventTypes.IsKnown(webhookEvent.EventType)
            || !PluginStoreKeys.IsValidKey(EventKeyPrefix + eventId))
        {
            return Text(200, Acknowledged);
        }

        if (!await IsFirstDeliveryAsync(call.Store, webhookEvent, eventId, ct))
        {
            _logger.LogInformation("PayPal event {EventId} was delivered again and is ignored", eventId);
            return Text(200, Acknowledged);
        }

        _logger.Log(
            RequiresAttention(webhookEvent.EventType) ? LogLevel.Warning : LogLevel.Information,
            "PayPal event {EventId} verified: {EventType} implies {State} for order {OrderId}, reason {Reason}",
            eventId,
            webhookEvent.EventType,
            webhookEvent.State,
            webhookEvent.GatewayOrderId,
            webhookEvent.Reason);
        var orderId = webhookEvent.GatewayOrderId ?? await FindOrderIdAsync(webhookEvent, eventId, ct);
        await RequestOrderReadAsync(call.Host, orderId, eventId, ct);
        return Text(200, Acknowledged);
    }

    /// <summary>
    /// Finds the order of an event that names none. A resolved dispute names the capture it is about, not the order, and the
    /// order is what the host reads. Any failure leaves the order unknown: the host reads pending payments on its own schedule.
    /// </summary>
    /// <param name="webhookEvent">The verified event.</param>
    /// <param name="eventId">The event id, for the log.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order id, or <see langword="null"/> when the event is not a resolved dispute, names no capture or PayPal could not say.</returns>
    private async Task<string?> FindOrderIdAsync(PayPalWebhookEvent webhookEvent, string eventId, CancellationToken ct)
    {
        if (webhookEvent.EventType != PayPalWebhookEventTypes.DisputeResolved || string.IsNullOrWhiteSpace(webhookEvent.CaptureId))
        {
            return null;
        }

        try
        {
            return (await _client().GetCaptureAsync(webhookEvent.CaptureId, ct)).OrderId;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type only: neither the message nor a response body belongs in a log of this plugin.
            _logger.LogWarning(
                "The order of the dispute in PayPal event {EventId} could not be found: {ExceptionType}",
                eventId,
                ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Asks the host to read the order an event names, when the event names one and the host can be asked. Called only
    /// for the first delivery of an event, so a redelivery does not ask twice. A refusal or a failure of the host never
    /// changes the answer to PayPal: the event is already recorded, and the host reads pending orders on its own
    /// schedule.
    /// </summary>
    /// <param name="host">The host API of the call.</param>
    /// <param name="gatewayOrderId">The order id of the event, or <see langword="null"/> for an event that names none,
    /// such as a dispute.</param>
    /// <param name="eventId">The event id, for the log.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the host has taken the request or it was not made.</returns>
    private async Task RequestOrderReadAsync(
        IPluginHostApi host, string? gatewayOrderId, string eventId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(gatewayOrderId) || host is not IPluginHostPaymentApi paymentHost)
        {
            return;
        }

        try
        {
            await paymentHost.RequestOrderReadAsync(gatewayOrderId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type only: the message of a host failure is not for a log of this plugin.
            _logger.LogWarning(
                "The host did not take the request to read the order of PayPal event {EventId}: {ExceptionType}",
                eventId,
                ex.GetType().Name);
        }
    }

    /// <summary>
    /// Records an event in the plugin store and tells whether this is the first time it was seen. The write is one atomic
    /// step with a time to live, so two simultaneous deliveries cannot both pass and an old marker expires instead of
    /// filling the store's key quota. When the host's store cannot do that, or its quota is full, the event is treated as
    /// new: nothing here changes a payment, so the worst case is one extra log line.
    /// </summary>
    /// <param name="store">The plugin store of the call.</param>
    /// <param name="webhookEvent">The verified event.</param>
    /// <param name="eventId">The event id, already checked to make a valid key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="false"/> only when the store holds the event already.</returns>
    private async Task<bool> IsFirstDeliveryAsync(
        IPluginStore store, PayPalWebhookEvent webhookEvent, string eventId, CancellationToken ct)
    {
        if (store is not IPluginStoreAdvanced advanced)
        {
            _logger.LogWarning("The host's plugin store cannot expire keys, so PayPal events are not recorded and a redelivery is not detected");
            return true;
        }

        // Written only after PayPal confirmed the signature, so an unsigned request can never fill the plugin's store quota.
        try
        {
            return await advanced.SetIfAbsentAsync(
                EventKeyPrefix + eventId,
                $"{webhookEvent.EventType};{webhookEvent.State};{webhookEvent.GatewayOrderId}",
                EventRetention,
                ct);
        }
        catch (PluginStoreQuotaException)
        {
            // PayPal must still get its 200, or it keeps retrying an event the plugin cannot record.
            _logger.LogWarning("The plugin store is full, so PayPal event {EventId} is not recorded", eventId);
            return true;
        }
    }

    /// <summary>Tells whether an event is one an operator should look at, so it is logged as a warning.</summary>
    /// <param name="eventType">The event type.</param>
    /// <returns><see langword="true"/> for a dispute, a reversal and a denied capture.</returns>
    private static bool RequiresAttention(string eventType)
    {
        return eventType is PayPalWebhookEventTypes.DisputeCreated
            or PayPalWebhookEventTypes.DisputeUpdated
            or PayPalWebhookEventTypes.DisputeResolved
            or PayPalWebhookEventTypes.CaptureReversed
            or PayPalWebhookEventTypes.CaptureDenied;
    }

    /// <summary>Reduces the forwarded headers to one value per name, the way a delivery is read.</summary>
    /// <param name="headers">The headers the host forwarded; a repeated name keeps its values in order.</param>
    /// <returns>The first value of each header, matched without regard to the case of the name.</returns>
    private static Dictionary<string, string> FirstValues(IReadOnlyDictionary<string, IReadOnlyList<string>> headers)
    {
        var first = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in headers)
        {
            if (values.Count > 0)
            {
                first.TryAdd(name, values[0]);
            }
        }

        return first;
    }

    /// <summary>Builds a plain text answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(int status, string body)
    {
        return PluginReply.Raw(status, Encoding.UTF8.GetBytes(body), TextPlain);
    }
}
