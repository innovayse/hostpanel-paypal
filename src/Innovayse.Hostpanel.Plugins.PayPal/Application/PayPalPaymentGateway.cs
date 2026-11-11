using System.Text;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>
/// PayPal payment gateway plugin. A payment is a PayPal order the payer approves on PayPal's own page; the plugin
/// captures it when the host asks for the status after the payer returns, and refunds the capture on request. It also
/// answers the PayPal webhook the host forwards to the callback route declared in <c>plugin.json</c>
/// (<see cref="IPluginEndpoints"/>). It does not implement <see cref="IPaymentCancelPlugin"/>: the plugin creates orders
/// with the <c>CAPTURE</c> intent, and PayPal has no void for an order that is not yet captured (a void exists only for an
/// authorization, which this plugin never makes); an order nobody approves lapses on PayPal's side without a call.
/// Configured from the admin Integrations page through the <c>integration:paypal:*</c> settings.
/// </summary>
public sealed class PayPalPaymentGateway : PaymentGatewayBase, IPaymentPlugin, IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "paypal";

    /// <summary>The currency used until an administrator picks another, so a fresh install charges nothing unexpected.</summary>
    private const string DefaultCurrency = "USD";

    /// <summary>The <c>mode</c> setting value that selects PayPal's test environment.</summary>
    private const string SandboxModeName = "sandbox";

    /// <summary>The <c>mode</c> setting value that selects PayPal's production environment.</summary>
    private const string LiveModeName = "live";

    /// <summary>The HTTP status PayPal answers for an order it does not know.</summary>
    private const int NotFoundStatus = 404;

    /// <summary>The callback path declared in <c>plugin.json</c> under <c>api.callbacks</c>; the host serves it at <c>/api/plugins/paypal/callback/webhook</c>.</summary>
    public const string WebhookRoute = "/webhook";

    /// <summary>The media type of every webhook answer: PayPal reads only the status.</summary>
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

    /// <summary>The longest event id recorded: the store key, with its prefix, must stay within the store's 200 characters.</summary>
    private const int MaxEventIdLength = 150;

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<PayPalPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to PayPal.</summary>
    private readonly HttpClient _http;

    /// <summary>Guards <see cref="_client"/> and <see cref="_clientOptions"/>, which concurrent calls read and replace.</summary>
    private readonly object _clientGate = new();

    /// <summary>The settings the cached client was built for, or <see langword="null"/> before the first call.</summary>
    private PayPalClientOptions? _clientOptions;

    /// <summary>
    /// The cached client. It owns the OAuth access token, so keeping it between calls means a token is requested once
    /// and reused until it expires, not once per call.
    /// </summary>
    private IPayPalApi? _client;

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    public PayPalPaymentGateway(
        IConfiguration configuration,
        ILogger<PayPalPaymentGateway> logger,
        IHttpClientFactory httpClientFactory)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId))
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the activator only ever
    /// sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for PayPal calls.</param>
    internal PayPalPaymentGateway(
        IConfiguration configuration,
        ILogger<PayPalPaymentGateway> logger,
        HttpClient httpClient)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    public async Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // https only: the payer is sent back to this address carrying the order, so it must not travel in clear.
        if (!Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri) || returnUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        var currency = ConfiguredCurrency();
        var order = await CreateClient().CreateOrderAsync(
            instruction,
            currency,
            GetConfig(PayPalConfigKeys.BrandName),
            PayPalRequestIds.ForOrder(instruction.OrderNumber, instruction.AmountMinor, currency.Alpha, instruction.ReturnUrl),
            ct);

        // The payer is sent to whatever address PayPal names; only a PayPal address may be handed to the host.
        if (string.IsNullOrEmpty(order.Id) || !PayPalHosts.IsPayPalHttpsUrl(order.ApprovalUrl))
        {
            throw new PayPalApiException("create order", PayPalApiException.TransportFailure, null, null);
        }

        return new PaymentSession(order.Id, order.ApprovalUrl!);
    }

    /// <inheritdoc/>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        var client = CreateClient();

        PayPalOrder order;
        try
        {
            order = await client.GetOrderAsync(gatewayOrderId, ct);
        }
        catch (PayPalApiException ex) when (IsUnknownOrder(ex))
        {
            // The session is unknown to PayPal: treated as declined, like a session that never completed.
            return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.ErrorName);
        }

        // An approved order moves no money until it is captured, and the host only ever polls: capture here.
        if (PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown) == PayPalOrderStatus.Approved)
        {
            try
            {
                order = await client.CaptureOrderAsync(gatewayOrderId, ct);
            }
            catch (PayPalApiException ex) when (ex.ErrorName == PayPalErrorNames.OrderAlreadyCaptured)
            {
                order = await client.GetOrderAsync(gatewayOrderId, ct);
            }
            catch (PayPalApiException ex) when (ex.ErrorName == PayPalErrorNames.InstrumentDeclined)
            {
                return new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.ErrorName);
            }
        }

        return PayPalOrderStatusMapper.Map(order, gatewayOrderId, _logger);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call gets a fresh <c>PayPal-Request-Id</c>: two refunds of the same
    /// amount are both legitimate. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        return await RefundCoreAsync(gatewayOrderId, amountMinor, PayPalRequestIds.ForRefund(), false, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> becomes the <c>PayPal-Request-Id</c>, so a retry of the same
    /// refund after a timeout or a crash gets PayPal's first answer back instead of a second refund. A capture the first
    /// attempt already refunded in full is still found, so the retry reaches PayPal with the same id.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        return await RefundCoreAsync(
            instruction.GatewayOrderId, instruction.AmountMinor, PayPalRequestIds.ForRefund(instruction.RefundId), true, ct);
    }

    /// <summary>
    /// Verifies a webhook delivery with PayPal and, when genuine, reads the event. The caller decides what to do with the
    /// event; the safe use is to treat it as a hint and confirm the payment with <see cref="GetStatusAsync"/>.
    /// </summary>
    /// <param name="delivery">The delivery exactly as received: headers and unmodified body.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The verification outcome and, when verified, the event.</returns>
    /// <exception cref="InvalidOperationException">The <c>webhook_id</c> setting is not configured.</exception>
    /// <exception cref="PayPalApiException">PayPal could not be asked, so the delivery is neither confirmed nor rejected.</exception>
    public async Task<PayPalWebhookResult> HandleWebhookAsync(PayPalWebhookDelivery delivery, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        var webhookId = Require(PayPalConfigKeys.WebhookId);
        var verified = await CreateClient().VerifyWebhookSignatureAsync(webhookId, delivery, ct);
        if (!verified)
        {
            _logger.LogWarning("A PayPal webhook delivery failed signature verification and was ignored");
            return new PayPalWebhookResult(false, null);
        }

        return new PayPalWebhookResult(true, PayPalWebhookEventParser.Parse(delivery.Body));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Asks PayPal to verify the delivery, drops an event already seen and answers the plain text acknowledgement PayPal
    /// waits for: 200 for an accepted or repeated delivery, 400 for one PayPal did not confirm, 500 when PayPal could not
    /// be asked (so it sends the delivery again). The SDK gives a callback no way to settle a payment, so the event never
    /// decides a payment's state: payments settle through <see cref="GetStatusAsync"/>, which the host's reconciliation
    /// polls and which always reads PayPal's own state.
    /// </remarks>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (call.Area != PluginArea.Callback || call.Method != PluginRouteMethod.Post || call.Route != WebhookRoute)
        {
            // The host only forwards declared callback routes; this guards a call made some other way.
            return PluginReply.Problem(404, "route_not_found");
        }

        if (string.IsNullOrWhiteSpace(GetConfig(PayPalConfigKeys.WebhookId)))
        {
            _logger.LogWarning("A PayPal webhook arrived but webhook_id is not set, so it cannot be verified");
            return Text(400, NotConfigured);
        }

        var delivery = PayPalWebhookDelivery.FromHeaders(FirstValues(call.Headers), Encoding.UTF8.GetString(call.Body.Span));
        PayPalWebhookResult result;
        try
        {
            result = await HandleWebhookAsync(delivery, ct);
        }
        catch (Exception ex) when (ex is PayPalApiException or InvalidOperationException)
        {
            // Neither a confirmation nor a rejection: a non 2xx answer makes PayPal deliver the event again. Only the
            // exception type is logged, since its text can carry a vendor answer.
            _logger.LogError("A PayPal webhook could not be verified: {Failure}", ex.GetType().Name);
            return Text(500, Unavailable);
        }

        if (!result.Verified)
        {
            return Text(400, Refused);
        }

        // An event the plugin does not act on, or one without a usable id, is acknowledged and dropped: a non 2xx answer
        // would only make PayPal send it again.
        var webhookEvent = result.Event;
        if (webhookEvent?.Id is not { Length: > 0 and <= MaxEventIdLength } eventId
            || !PayPalWebhookEventTypes.IsKnown(webhookEvent.EventType)
            || !eventId.All(IsStoreKeyCharacter))
        {
            return Text(200, Acknowledged);
        }

        var key = EventKeyPrefix + eventId;
        if (await call.Store.GetAsync(key, ct) is not null)
        {
            _logger.LogInformation("PayPal event {EventId} was delivered again and is ignored", eventId);
            return Text(200, Acknowledged);
        }

        // Written only after PayPal confirmed the signature, so an unsigned request can never fill the plugin's store
        // quota. The store has no compare and set, so two simultaneous deliveries may both pass the read; nothing here
        // changes a payment, so the worst case is one extra log line.
        await call.Store.SetAsync(key, $"{webhookEvent.EventType};{webhookEvent.State};{webhookEvent.GatewayOrderId}", ct);
        _logger.LogInformation(
            "PayPal event {EventId} verified: {EventType} implies {State} for order {OrderId}",
            eventId, webhookEvent.EventType, webhookEvent.State, webhookEvent.GatewayOrderId);
        return Text(200, Acknowledged);
    }

    /// <summary>Refunds the capture of a paid order.</summary>
    /// <param name="gatewayOrderId">The PayPal order id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="requestId">The <c>PayPal-Request-Id</c> of the refund.</param>
    /// <param name="includeFullyRefunded">Whether a capture already refunded in full still counts, for the retry of a refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PayPal refund id; the same one on a repeat under the same request id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">The order has no capture that can be refunded.</exception>
    /// <exception cref="PayPalApiException">PayPal refused the refund or could not be reached, or the refund did not happen.</exception>
    private async Task<string> RefundCoreAsync(
        string gatewayOrderId, long amountMinor, string requestId, bool includeFullyRefunded, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "A refund amount must be positive.");
        }

        var client = CreateClient();
        var order = await client.GetOrderAsync(gatewayOrderId, ct);
        var capture = PayPalOrderStatusMapper.FindRefundableCapture(order, includeFullyRefunded);
        var currency = PayPalCurrencies.FromAlpha(capture?.CurrencyCode);
        if (capture?.Id is null || currency is null)
        {
            throw new InvalidOperationException("PayPal: the order has no captured payment that can be refunded.");
        }

        // PayPal itself refuses a refund beyond what was captured, so a repeated call cannot over-refund the capture.
        var refund = await client.RefundCaptureAsync(capture.Id, currency, amountMinor, requestId, ct);
        var status = PayPalWire.Parse(refund.Status, PayPalRefundStatus.Unknown);
        if (string.IsNullOrEmpty(refund.Id) || status is PayPalRefundStatus.Failed or PayPalRefundStatus.Cancelled or PayPalRefundStatus.Unknown)
        {
            _logger.LogWarning("PayPal refund of order {OrderId} ended with status {Status}", gatewayOrderId, refund.Status);
            throw new PayPalApiException("refund capture", PayPalApiException.TransportFailure, refund.Status, null);
        }

        return refund.Id;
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

    /// <summary>Tells whether a character may appear in a plugin store key.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an ASCII letter or digit, or <c>.</c>, <c>-</c>, <c>_</c> or <c>:</c>.</returns>
    private static bool IsStoreKeyCharacter(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':';
    }

    /// <summary>Builds a plain text answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(int status, string body)
    {
        return PluginReply.Raw(status, Encoding.UTF8.GetBytes(body), TextPlain);
    }

    /// <summary>Tells whether PayPal's error means the order id is not known.</summary>
    /// <param name="ex">The failure of a show-order call.</param>
    /// <returns><see langword="true"/> for a 404, or a not-found or invalid-id error name.</returns>
    private static bool IsUnknownOrder(PayPalApiException ex)
    {
        return ex.HttpStatus == NotFoundStatus
            || ex.ErrorName is PayPalErrorNames.ResourceNotFound or PayPalErrorNames.InvalidResourceId;
    }

    /// <summary>
    /// Gets the low-level client for the plugin's current settings. The client is kept while the settings stay the same, so
    /// its OAuth token is reused across calls; a changed client id, secret or mode builds a new client and so a new token.
    /// </summary>
    /// <returns>A configured <see cref="IPayPalApi"/>.</returns>
    /// <exception cref="InvalidOperationException">A required setting is missing or the mode is not understood.</exception>
    private IPayPalApi CreateClient()
    {
        var options = new PayPalClientOptions(
            ConfiguredMode(),
            Require(PayPalConfigKeys.ClientId),
            Require(PayPalConfigKeys.ClientSecret));

        // The gate covers only the swap, never a call to PayPal: concurrent requests share one client, and the client
        // serialises its own token requests.
        lock (_clientGate)
        {
            if (_client is null || _clientOptions is null || !_clientOptions.SameAs(options))
            {
                _client = new PayPalApiClient(_http, options, _logger);
                _clientOptions = options;
            }

            return _client;
        }
    }

    /// <summary>Reads the <c>mode</c> setting; an empty one means the sandbox, so a half-configured plugin moves no real money.</summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">The setting holds something other than <c>sandbox</c> or <c>live</c>.</exception>
    private PayPalMode ConfiguredMode()
    {
        var raw = GetConfig(PayPalConfigKeys.Mode)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return PayPalMode.Sandbox;
        }

        return raw.ToLowerInvariant() switch
        {
            SandboxModeName => PayPalMode.Sandbox,
            LiveModeName => PayPalMode.Live,
            _ => throw new InvalidOperationException($"PayPal: the 'mode' setting must be '{SandboxModeName}' or '{LiveModeName}'."),
        };
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to US dollars.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">The setting names a currency PayPal does not settle in.</exception>
    private PayPalCurrency ConfiguredCurrency()
    {
        var raw = GetConfig(PayPalConfigKeys.Currency);
        var alpha = string.IsNullOrWhiteSpace(raw) ? DefaultCurrency : raw.Trim();
        return PayPalCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException($"PayPal: '{alpha}' is not a currency PayPal settles in.");
    }

    /// <summary>Reads a required setting, throwing when it is not configured.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The setting's value.</returns>
    /// <exception cref="InvalidOperationException">The setting is missing or empty.</exception>
    private string Require(string key)
    {
        var value = GetConfig(key);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"PayPal: '{key}' setting is required.")
            : value;
    }
}
