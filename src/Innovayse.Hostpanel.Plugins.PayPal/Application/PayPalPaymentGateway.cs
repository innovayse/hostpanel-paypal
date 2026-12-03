using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>
/// PayPal payment gateway plugin. A payment is a PayPal order the payer approves on PayPal's own page; the plugin
/// captures it when the payer comes back (<see cref="CompleteAsync"/>), never inside a status read, and refunds the capture
/// on request. It also answers the PayPal webhook the host forwards to the callback route declared in <c>plugin.json</c>
/// (<see cref="IPluginEndpoints"/>, see <see cref="PayPalWebhookEndpoint"/>) and reports the state of its connection to the
/// admin's Test connection (<see cref="IPluginStatus"/>). A PayPal account the payer let be saved is kept in PayPal's vault and
/// charged later without the payer (<see cref="IStoredCredentialPlugin"/>, see <see cref="PayPalStoredCredentials"/>), and a
/// refund PayPal has not settled yet is followed until it has (<see cref="IPaymentRefundStatePlugin"/>). A payment PayPal
/// took back through a dispute decided for the payer is reported as reversed. It does not implement <see cref="IPaymentCancelPlugin"/>: the
/// plugin creates orders with the <c>CAPTURE</c> intent, and PayPal has no void for an order that is not yet captured (a
/// void exists only for an authorization, which this plugin never makes); an order nobody approves lapses on PayPal's side
/// without a call. Configured from the admin Integrations page through the <c>integration:paypal:*</c> settings.
/// </summary>
public sealed class PayPalPaymentGateway : PaymentGatewayBase, IStoredCredentialPlugin, IPaymentRefundStatePlugin, IPaymentReturnPlugin, IPluginEndpoints, IPluginStatus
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

    /// <summary>The HTTP status PayPal answers for credentials it does not accept.</summary>
    private const int UnauthorizedStatus = 401;

    /// <summary>The raw status text reported for a payment PayPal took back through a dispute decided for the payer.</summary>
    private const string ReversedByDispute = "REVERSED/DISPUTE_RESOLVED_BUYER_FAVOUR";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<PayPalPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to PayPal.</summary>
    private readonly HttpClient _http;

    /// <summary>Saving a PayPal account and charging it later; the vault half of the gateway.</summary>
    private readonly PayPalStoredCredentials _stored;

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
    /// <param name="pluginStore">The host's plugin-wide store, which remembers the orders of stored charges and the default saved account of a customer.</param>
    public PayPalPaymentGateway(
        IConfiguration configuration,
        ILogger<PayPalPaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore pluginStore)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), pluginStore)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client. Internal on purpose, so the activator only ever
    /// sees the factory constructor (a bare <see cref="HttpClient"/> is not registered for injection).
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for PayPal calls.</param>
    /// <param name="pluginStore">The plugin-wide store.</param>
    internal PayPalPaymentGateway(
        IConfiguration configuration,
        ILogger<PayPalPaymentGateway> logger,
        HttpClient httpClient,
        IPluginStore pluginStore)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _stored = new PayPalStoredCredentials(
            CreateClient,
            ConfiguredCurrency,
            () => GetConfig(PayPalConfigKeys.BrandName),
            (orderId, ct) => SettleAsync(orderId, true, ct),
            new PayPalMarkerStore(pluginStore, logger),
            logger);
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
            PayPalRequestIds.ForOrder(
                instruction.OrderNumber,
                instruction.AmountMinor,
                currency.Alpha,
                instruction.ReturnUrl,
                instruction.PayerEmail,
                instruction.PayerName,
                instruction.BillingCountry,
                PayPalOrderItems.TryBuild(instruction.Lines, instruction.AmountMinor, currency),
                instruction.SavePaymentMethod && PayPalVaultCustomerIds.IsValid(instruction.CustomerRef) ? instruction.CustomerRef : null),
            ct);

        // The payer is sent to whatever address PayPal names; only a PayPal address may be handed to the host.
        if (string.IsNullOrEmpty(order.Id) || !PayPalHosts.IsPayPalHttpsUrl(order.ApprovalUrl))
        {
            throw new PayPalApiException("create order", PayPalApiException.TransportFailure, null, null);
        }

        return new PaymentSession(order.Id, order.ApprovalUrl!);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only reads. An approved order is reported as pending until <see cref="CompleteAsync"/> captures it: a read that
    /// moved money would make the payment depend on how often the host polls.
    /// </remarks>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        return (await SettleAsync(gatewayOrderId, false, ct)).Status;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Captures an order the payer approved, which is the step that takes the money, and answers the state it is in
    /// afterwards. The host calls it when the payer comes back, and again when the payer returns twice: an order already
    /// captured is read and not captured twice, and the capture carries a stable <c>PayPal-Request-Id</c>. The values the
    /// payer's browser brings back (<c>token</c>, <c>PayerID</c>) are untrusted and are not read: PayPal captures only an
    /// order the payer really approved, and the order captured is the one the host stored.
    /// </remarks>
    public async Task<GatewayPaymentStatus> CompleteAsync(
        string gatewayOrderId,
        IReadOnlyDictionary<string, string> returnParameters,
        CancellationToken ct)
    {
        return (await SettleAsync(gatewayOrderId, true, ct)).Status;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call gets a fresh <c>PayPal-Request-Id</c>: two refunds of the same
    /// amount are both legitimate. The host calls <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        return (await RefundCoreAsync(gatewayOrderId, amountMinor, PayPalRequestIds.ForRefund(), false, null, ct)).Id!;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The host's <see cref="RefundInstruction.RefundId"/> becomes the <c>PayPal-Request-Id</c>, so a retry of the same
    /// refund after a timeout or a crash gets PayPal's first answer back instead of a second refund. A capture the first
    /// attempt already refunded in full is still found, so the retry reaches PayPal with the same id. When the host
    /// holds the transaction id the plugin reported for the payment (<see cref="RefundInstruction.TransactionId"/>, the
    /// PayPal capture id), that capture is read and refunded only when PayPal states it was taken for the order the
    /// refund is asked for; otherwise nothing is sent. A payment recorded before the host kept it takes the lookup
    /// through the order.
    /// </remarks>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        return (await StartRefundCoreAsync(instruction, ct)).Id!;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The same refund as <see cref="RefundAsync(RefundInstruction, CancellationToken)"/>, which PayPal may accept and settle
    /// later (a refund of a payment that is still clearing, or one PayPal holds for review). Its answer says which: the host holds
    /// a pending amount as reserved and asks <see cref="GetRefundStateAsync"/> until PayPal has finished it.
    /// </remarks>
    public async Task<PaymentRefundResult> StartRefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        var refund = await StartRefundCoreAsync(instruction, ct);
        return PayPalWire.Parse(refund.Status, PayPalRefundStatus.Unknown) == PayPalRefundStatus.Completed
            ? PaymentRefundResult.Completed(refund.Id!)
            : PaymentRefundResult.Pending(refund.Id!);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the refund PayPal made, by the id <see cref="StartRefundAsync"/> answered, and changes nothing. A refund PayPal
    /// cancelled or failed is reported as failed, so the host releases the amount it holds; a status this plugin does not know is
    /// raised, because the refund's state is then unknown and the host asks again later.
    /// </remarks>
    public async Task<PaymentRefundResult> GetRefundStateAsync(
        RefundInstruction instruction, string gatewayReference, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayReference);
        var refund = await CreateClient().GetRefundAsync(gatewayReference, ct);
        return PayPalWire.Parse(refund.Status, PayPalRefundStatus.Unknown) switch
        {
            PayPalRefundStatus.Completed => PaymentRefundResult.Completed(gatewayReference),
            PayPalRefundStatus.Pending => PaymentRefundResult.Pending(gatewayReference),
            PayPalRefundStatus.Failed or PayPalRefundStatus.Cancelled => PaymentRefundResult.Failed(gatewayReference),
            _ => throw new PayPalApiException("show refund", PayPalApiException.TransportFailure, refund.Status, null),
        };
    }

    /// <inheritdoc/>
    public Task<CredentialCustomerResult> EnsureCustomerAsync(CredentialCustomerContext context, CancellationToken ct)
    {
        return Task.FromResult(_stored.EnsureCustomer(context));
    }

    /// <inheritdoc/>
    public async Task<SaveMethodSession> BeginSaveMethodAsync(SaveMethodContext context, CancellationToken ct)
    {
        return await _stored.BeginSaveMethodAsync(context, ct);
    }

    /// <inheritdoc/>
    public async Task<SavedMethodResult> CompleteSaveMethodAsync(string sessionId, CancellationToken ct)
    {
        return await _stored.CompleteSaveMethodAsync(sessionId, ct);
    }

    /// <inheritdoc/>
    public async Task<StoredChargeResult> ChargeAsync(StoredChargeInstruction instruction, CancellationToken ct)
    {
        return await _stored.ChargeAsync(instruction, ct);
    }

    /// <inheritdoc/>
    public async Task<StoredChargeLookup> FindChargeAsync(string customerRef, string idempotencyKey, CancellationToken ct)
    {
        return await _stored.FindChargeAsync(customerRef, idempotencyKey, ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SavedMethod>> ListMethodsAsync(string customerRef, CancellationToken ct)
    {
        return await _stored.ListMethodsAsync(customerRef, ct);
    }

    /// <inheritdoc/>
    public async Task SetDefaultMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await _stored.SetDefaultMethodAsync(customerRef, methodRef, ct);
    }

    /// <inheritdoc/>
    public async Task RemoveMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        await _stored.RemoveMethodAsync(customerRef, methodRef, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Asks PayPal for an access token with the saved credentials, which proves the client id, the secret and the mode
    /// agree. The report is a fixed sentence, never text from PayPal.
    /// </remarks>
    public async Task<PluginStatusReport> GetStatusAsync(CancellationToken ct)
    {
        IPayPalApi client;
        try
        {
            client = CreateClient();
        }
        catch (InvalidOperationException)
        {
            // CreateClient refuses a missing credential or a mode that is not sandbox or live, with a fixed message.
            return new PluginStatusReport(PluginHealth.Unavailable, "The client id, the client secret or the mode is missing or not valid.");
        }

        try
        {
            await client.VerifyCredentialsAsync(ct);
        }
        catch (PayPalApiException ex)
        {
            _logger.LogWarning("The PayPal connection check failed with HTTP status {Status}", ex.HttpStatus);
            return ex.HttpStatus == UnauthorizedStatus
                ? new PluginStatusReport(PluginHealth.Unavailable, "PayPal does not accept the client id and secret for this mode.")
                : new PluginStatusReport(PluginHealth.Unavailable, "PayPal could not be reached or answered with an error.");
        }

        return string.IsNullOrWhiteSpace(GetConfig(PayPalConfigKeys.WebhookId))
            ? new PluginStatusReport(PluginHealth.Degraded, "Connected, but webhook_id is not set, so PayPal events are not verified.")
            : new PluginStatusReport(PluginHealth.Healthy, "Connected to PayPal.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Asks PayPal to verify the delivery, drops an event already seen and answers the plain text acknowledgement PayPal
    /// waits for. See <see cref="PayPalWebhookEndpoint"/>.
    /// </remarks>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        // The webhook id is read per call, since the admin may change it while the plugin is loaded.
        var webhookId = GetConfig(PayPalConfigKeys.WebhookId);
        var verifier = string.IsNullOrWhiteSpace(webhookId)
            ? null
            : new PayPalWebhookVerifier(webhookId, CreateClient, _logger);
        return await new PayPalWebhookEndpoint(verifier, new PayPalWebhookEventParser(), CreateClient, _logger).HandleAsync(call, ct);
    }

    /// <summary>Reads an order and, when asked, captures it first if the payer approved it.</summary>
    /// <param name="gatewayOrderId">The PayPal order id.</param>
    /// <param name="capture">Whether an approved order is captured; a plain status read never captures.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The status of the payment and the PayPal page the payer still has to open, if any; an order PayPal does not know, or a
    /// funding source it declines, is declined.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="PayPalApiException">PayPal failed in a way that does not settle the payment.</exception>
    private async Task<PayPalSettlement> SettleAsync(string gatewayOrderId, bool capture, CancellationToken ct)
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
            return new PayPalSettlement(new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.ErrorName), null);
        }

        if (capture && PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown) == PayPalOrderStatus.Approved)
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
                return new PayPalSettlement(
                    new GatewayPaymentStatus(GatewayPaymentState.Declined, null, ex.ErrorName)
                    {
                        FailureReason = PaymentFailureReason.Declined,
                    },
                    null);
            }
        }

        var status = PayPalOrderStatusMapper.Map(order, gatewayOrderId, _logger);
        status = await ReportReversalAsync(client, order, status, ct);
        var actionUrl = status.State == GatewayPaymentState.Pending
            && PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown) == PayPalOrderStatus.PayerActionRequired
            && PayPalHosts.IsPayPalHttpsUrl(order.ApprovalUrl)
                ? order.ApprovalUrl
                : null;
        return new PayPalSettlement(status, actionUrl);
    }

    /// <summary>
    /// Turns the pending answer for a fully refunded capture into a reversal when PayPal's own disputes say the payer won. A
    /// refund the host made is not a reversal and stays pending; so does a capture whose disputes cannot be read (the app may
    /// lack the disputes permission, or PayPal may not answer), because a payment is never called reversed on a guess.
    /// </summary>
    /// <param name="client">The client for the current settings.</param>
    /// <param name="order">The order as PayPal reports it.</param>
    /// <param name="status">The status the order mapped to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reversed status, or <paramref name="status"/> unchanged.</returns>
    private async Task<GatewayPaymentStatus> ReportReversalAsync(
        IPayPalApi client, PayPalOrder order, GatewayPaymentStatus status, CancellationToken ct)
    {
        var capture = order.Captures.LastOrDefault();
        if (status.State != GatewayPaymentState.Pending
            || string.IsNullOrEmpty(capture?.Id)
            || PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown) != PayPalOrderStatus.Completed
            || PayPalWire.Parse(capture.Status, PayPalCaptureStatus.Unknown) != PayPalCaptureStatus.Refunded)
        {
            return status;
        }

        try
        {
            return await client.HasBuyerFavourDisputeAsync(capture.Id, ct)
                ? new GatewayPaymentStatus(GatewayPaymentState.Reversed, null, ReversedByDispute)
                : status;
        }
        catch (PayPalApiException ex)
        {
            _logger.LogWarning(
                "The disputes about a refunded PayPal capture could not be read (HTTP status {Status}), so the payment is not reported as reversed",
                ex.HttpStatus);
            return status;
        }
    }

    /// <summary>Refunds the capture of a paid order.</summary>
    /// <param name="gatewayOrderId">The PayPal order id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="requestId">The <c>PayPal-Request-Id</c> of the refund.</param>
    /// <param name="includeFullyRefunded">Whether a capture already refunded in full still counts, for the retry of a refund.</param>
    /// <param name="transactionId">
    /// The PayPal capture id the host recorded for the payment; when it is not blank that capture is read and refunded
    /// only if it belongs to the order, otherwise the capture is found through the order.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PayPal refund, completed or pending; the same one on a repeat under the same request id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">The order has no capture that can be refunded, the transaction does
    /// not belong to the order, or the capture's currency is not one PayPal settles in.</exception>
    /// <exception cref="PayPalApiException">PayPal refused the refund or could not be reached, or the refund did not happen.</exception>
    private async Task<PayPalRefund> RefundCoreAsync(
        string gatewayOrderId,
        long amountMinor,
        string requestId,
        bool includeFullyRefunded,
        string? transactionId,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "A refund amount must be positive.");
        }

        var client = CreateClient();
        PayPalCapture? capture;
        if (string.IsNullOrWhiteSpace(transactionId))
        {
            var order = await client.GetOrderAsync(gatewayOrderId, ct);
            capture = PayPalOrderStatusMapper.FindRefundableCapture(order, includeFullyRefunded);
        }
        else
        {
            // The host's transaction id is only a claim: the capture is refunded only when PayPal says it was taken for
            // the order the refund is asked for, so a mistaken or forged id never refunds another order's payment.
            capture = await client.GetCaptureAsync(transactionId, ct);
            if (!string.Equals(capture.OrderId, gatewayOrderId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("PayPal: the transaction does not belong to the order.");
            }
        }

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

        return refund;
    }

    /// <summary>Starts the refund the host asked for, keyed by its stable refund id.</summary>
    /// <param name="instruction">The host's refund instruction.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PayPal refund; the same one on a repeat of the same refund id.</returns>
    /// <exception cref="InvalidOperationException">The order has no capture that can be refunded, or the transaction does not belong to it.</exception>
    /// <exception cref="PayPalApiException">PayPal refused the refund or could not be reached, or the refund did not happen.</exception>
    private async Task<PayPalRefund> StartRefundCoreAsync(RefundInstruction instruction, CancellationToken ct)
    {
        return await RefundCoreAsync(
            instruction.GatewayOrderId,
            instruction.AmountMinor,
            PayPalRequestIds.ForRefund(instruction.RefundId),
            true,
            instruction.TransactionId,
            ct);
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

    /// <summary>Reads the <c>mode</c> setting. A missing one is refused, not read as the sandbox: a plugin that looks configured but talks to the test environment would take no real money and say nothing.</summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">The setting is empty or holds something other than <c>sandbox</c> or <c>live</c>.</exception>
    private PayPalMode ConfiguredMode()
    {
        return Require(PayPalConfigKeys.Mode).Trim().ToLowerInvariant() switch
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
