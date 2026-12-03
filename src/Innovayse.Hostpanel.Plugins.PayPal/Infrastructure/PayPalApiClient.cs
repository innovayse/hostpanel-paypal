using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Payment;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;

/// <summary>
/// Low-level HTTP client for the PayPal REST APIs this plugin uses: OAuth token, Orders v2, Payments v2 refunds, Vault v3, the disputes of the Customer Disputes API and
/// webhook signature verification. It owns the access token, turns every failure into a <see cref="PayPalApiException"/>
/// and never logs or reports a credential or a response body.
/// </summary>
internal sealed class PayPalApiClient : IPayPalApi
{
    /// <summary>The scheme of an access token.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The scheme of the client credentials sent to the token endpoint.</summary>
    private const string BasicScheme = "Basic";

    /// <summary>The header that makes a repeated call a no-op at PayPal.</summary>
    private const string RequestIdHeader = "PayPal-Request-Id";

    /// <summary>The header that asks PayPal for the full resource in the answer.</summary>
    private const string PreferHeader = "Prefer";

    /// <summary>The <c>Prefer</c> value that asks for the full resource.</summary>
    private const string ReturnRepresentation = "return=representation";

    /// <summary>The OAuth grant used to get an access token.</summary>
    private const string ClientCredentialsGrant = "client_credentials";

    /// <summary>The HTTP status PayPal answers to a token it no longer accepts.</summary>
    private const int UnauthorizedStatus = 401;

    /// <summary>The HTTP status PayPal answers to a request it understood and refused to carry out.</summary>
    private const int UnprocessableStatus = 422;

    /// <summary>The HTTP status PayPal answers for a resource it does not know.</summary>
    private const int NotFoundStatus = 404;

    /// <summary>The most pages of a customer's payment tokens that are read, so a runaway answer cannot loop forever.</summary>
    private const int MaxTokenPages = 20;

    /// <summary>The most resolved disputes about one capture that are read one by one.</summary>
    private const int MaxDisputesRead = 10;

    /// <summary>The status of a dispute that has been decided.</summary>
    private const string ResolvedDispute = "RESOLVED";

    /// <summary>The verification status PayPal answers for a genuine webhook delivery.</summary>
    private const string VerificationSuccess = "SUCCESS";

    /// <summary>How long before its stated expiry a cached access token is replaced.</summary>
    private static readonly TimeSpan TokenSafetyMargin = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The longest the headers, and then the body, of one call to PayPal may take before it counts as a transport
    /// failure.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The most bytes of an answer that are read; a larger body counts as a transport failure.</summary>
    private const int MaxBodyBytes = 1024 * 1024;

    /// <summary>How the JSON answers of PayPal are read: property names are given on the wire records.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>HTTP client used for every call to PayPal.</summary>
    private readonly HttpClient _http;

    /// <summary>Sends every request with a deadline and reads every answer with a size limit.</summary>
    private readonly PluginHttp _plugin;

    /// <summary>The environment and the REST app credentials.</summary>
    private readonly PayPalClientOptions _options;

    /// <summary>Structured logger; credentials and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>The clock access token expiry is read from.</summary>
    private readonly TimeProvider _time;

    /// <summary>Serialises token requests so concurrent calls fetch one token, not several.</summary>
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    /// <summary>The cached access token, or <see langword="null"/> before the first call and after a rejection.</summary>
    private string? _token;

    /// <summary>When the cached access token should be replaced.</summary>
    private DateTimeOffset _tokenValidUntil;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="options">The environment and credentials.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="time">The clock; the system clock when <see langword="null"/>.</param>
    public PayPalApiClient(HttpClient http, PayPalClientOptions options, ILogger logger, TimeProvider? time = null)
    {
        _http = http;
        _options = options;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _plugin = new PluginHttp(_time);
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalOrder> CreateOrderAsync(
        PaymentInstruction instruction, PayPalCurrency currency, string? brandName, string requestId, CancellationToken ct)
    {
        var body = PayPalRequests.CreateOrder(instruction, currency, brandName);
        var text = await SendAuthorizedAsync(
            HttpMethod.Post, PayPalEndpoints.Orders, "create order", body, requestId, fullRepresentation: false, ct);
        return Read<PayPalOrderWire>(text, "create order").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalOrder> GetOrderAsync(string orderId, CancellationToken ct)
    {
        var text = await SendAuthorizedAsync(
            HttpMethod.Get, PayPalEndpoints.Order(orderId), "show order", null, null, fullRepresentation: false, ct);
        return Read<PayPalOrderWire>(text, "show order").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalOrder> CaptureOrderAsync(string orderId, CancellationToken ct)
    {
        var text = await SendAuthorizedAsync(
            HttpMethod.Post,
            PayPalEndpoints.CaptureOrder(orderId),
            "capture order",
            "{}",
            PayPalRequestIds.ForCapture(orderId),
            fullRepresentation: true,
            ct);
        return Read<PayPalOrderWire>(text, "capture order").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalCapture> GetCaptureAsync(string captureId, CancellationToken ct)
    {
        var text = await SendAuthorizedAsync(
            HttpMethod.Get,
            PayPalEndpoints.Capture(captureId),
            "show capture",
            null,
            null,
            fullRepresentation: false,
            ct);
        return Read<PayPalCaptureWire>(text, "show capture").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalRefund> RefundCaptureAsync(
        string captureId, PayPalCurrency currency, long amountMinor, string requestId, CancellationToken ct)
    {
        var body = PayPalRequests.Refund(currency, amountMinor);
        var text = await SendAuthorizedAsync(
            HttpMethod.Post, PayPalEndpoints.RefundCapture(captureId), "refund capture", body, requestId, fullRepresentation: false, ct);
        return Read<PayPalRefundWire>(text, "refund capture").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalRefund> GetRefundAsync(string refundId, CancellationToken ct)
    {
        var text = await SendAuthorizedAsync(
            HttpMethod.Get, PayPalEndpoints.Refund(refundId), "show refund", null, null, fullRepresentation: false, ct);
        return Read<PayPalRefundWire>(text, "show refund").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalSetupToken> CreateSetupTokenAsync(
        string customerId, string returnUrl, string? brandName, string requestId, CancellationToken ct)
    {
        var body = PayPalRequests.SetupToken(customerId, returnUrl, brandName);
        var text = await SendAuthorizedAsync(
            HttpMethod.Post, PayPalEndpoints.SetupTokens, "create setup token", body, requestId, fullRepresentation: false, ct);
        return Read<PayPalSetupTokenWire>(text, "create setup token").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalSetupToken?> GetSetupTokenAsync(string setupTokenId, CancellationToken ct)
    {
        var text = await SendOrNullWhenUnknownAsync(
            HttpMethod.Get, PayPalEndpoints.SetupToken(setupTokenId), "show setup token", ct);
        return text is null ? null : Read<PayPalSetupTokenWire>(text, "show setup token").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalPaymentToken> CreatePaymentTokenAsync(string setupTokenId, string requestId, CancellationToken ct)
    {
        var body = PayPalRequests.PaymentTokenFromSetup(setupTokenId);
        var text = await SendAuthorizedAsync(
            HttpMethod.Post, PayPalEndpoints.PaymentTokens, "create payment token", body, requestId, fullRepresentation: false, ct);
        return Read<PayPalPaymentTokenWire>(text, "create payment token").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<PayPalPaymentToken?> GetPaymentTokenAsync(string paymentTokenId, CancellationToken ct)
    {
        var text = await SendOrNullWhenUnknownAsync(
            HttpMethod.Get, PayPalEndpoints.PaymentToken(paymentTokenId), "show payment token", ct);
        return text is null ? null : Read<PayPalPaymentTokenWire>(text, "show payment token").ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<IReadOnlyList<PayPalPaymentToken>> ListPaymentTokensAsync(string customerId, CancellationToken ct)
    {
        var tokens = new List<PayPalPaymentToken>();
        for (var page = 1; page <= MaxTokenPages; page++)
        {
            var text = await SendAuthorizedAsync(
                HttpMethod.Get,
                PayPalEndpoints.PaymentTokensOf(customerId, page),
                "list payment tokens",
                null,
                null,
                fullRepresentation: false,
                ct);
            var answer = Read<PayPalPaymentTokenListWire>(text, "list payment tokens");
            tokens.AddRange((answer.PaymentTokens ?? []).Where(t => t.IsPayPalAccount && !string.IsNullOrEmpty(t.Id)).Select(t => t.ToDomain()));
            if (page >= answer.TotalPages)
            {
                break;
            }
        }

        return tokens;
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task DeletePaymentTokenAsync(string paymentTokenId, CancellationToken ct)
    {
        await SendOrNullWhenUnknownAsync(
            HttpMethod.Delete, PayPalEndpoints.PaymentToken(paymentTokenId), "delete payment token", ct);
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal failed in a way that does not refuse the charge, or could not be reached.</exception>
    public async Task<PayPalOrder?> ChargePaymentTokenAsync(
        string paymentTokenId,
        PayPalCurrency currency,
        long amountMinor,
        string invoiceReference,
        string? returnUrl,
        string requestId,
        CancellationToken ct)
    {
        var body = PayPalRequests.VaultedOrder(paymentTokenId, currency, amountMinor, invoiceReference, returnUrl);
        try
        {
            var text = await SendAuthorizedAsync(
                HttpMethod.Post, PayPalEndpoints.Orders, "charge payment token", body, requestId, fullRepresentation: true, ct);
            return Read<PayPalOrderWire>(text, "charge payment token").ToDomain();
        }
        catch (PayPalApiException ex) when (ex.HttpStatus == UnprocessableStatus)
        {
            // PayPal understood the request and refused to take the money (a declined account, a payer who cannot pay).
            // Any other failure leaves the outcome unknown and is raised.
            return null;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    public async Task<bool> HasBuyerFavourDisputeAsync(string captureId, CancellationToken ct)
    {
        var listText = await SendOrNullWhenUnknownAsync(
            HttpMethod.Get, PayPalEndpoints.DisputesAbout(captureId), "list disputes", ct);
        if (listText is null)
        {
            return false;
        }

        var resolved = (Read<PayPalDisputeListWire>(listText, "list disputes").Items ?? [])
            .Where(d => !string.IsNullOrEmpty(d.DisputeId) && string.Equals(d.Status, ResolvedDispute, StringComparison.Ordinal))
            .Take(MaxDisputesRead);
        foreach (var listed in resolved)
        {
            var text = await SendAuthorizedAsync(
                HttpMethod.Get, PayPalEndpoints.Dispute(listed.DisputeId!), "show dispute", null, null, fullRepresentation: false, ct);
            var dispute = Read<PayPalDisputeWire>(text, "show dispute");

            // The outcome counts only for a dispute that names this very capture, so a dispute about another payment of
            // the same payer can never reverse this one.
            if (string.Equals(dispute.DisputeOutcome?.OutcomeCode, PayPalDisputeOutcomes.ResolvedBuyerFavour, StringComparison.Ordinal)
                && (dispute.DisputedTransactions ?? []).Any(t => string.Equals(t.SellerTransactionId, captureId, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Sends an authorised call whose answer may be "PayPal does not know that resource".</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the environment's host.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The response body text, or <see langword="null"/> when PayPal answered that the resource is unknown.</returns>
    /// <exception cref="PayPalApiException">PayPal refused the call in any other way or could not be reached.</exception>
    private async Task<string?> SendOrNullWhenUnknownAsync(HttpMethod method, string path, string operation, CancellationToken ct)
    {
        try
        {
            return await SendAuthorizedAsync(method, path, operation, null, null, fullRepresentation: false, ct);
        }
        catch (PayPalApiException ex) when (ex.HttpStatus == NotFoundStatus
            || ex.ErrorName is PayPalErrorNames.ResourceNotFound or PayPalErrorNames.InvalidResourceId)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task VerifyCredentialsAsync(CancellationToken ct)
    {
        await GetTokenAsync(true, ct);
    }

    /// <summary>
    /// Asks PayPal whether a webhook delivery is genuine. Anything short of an explicit <c>SUCCESS</c> answer is a
    /// rejection: missing headers, a certificate URL that is not PayPal's, a body that is not JSON, and a
    /// <c>FAILURE</c> answer all return <see langword="false"/>.
    /// </summary>
    /// <param name="webhookId">The id of the webhook registered with PayPal.</param>
    /// <param name="delivery">The delivery as received.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> only when PayPal confirmed the signature.</returns>
    /// <exception cref="PayPalApiException">PayPal could not be asked, so the delivery is neither confirmed nor rejected.</exception>
    public async Task<bool> VerifyWebhookSignatureAsync(string webhookId, PayPalWebhookDelivery delivery, CancellationToken ct)
    {
        // PayPal checks the certificate itself; refusing a non-PayPal certificate URL here stops a forged delivery
        // from steering the verification request at an address of the sender's choosing.
        if (string.IsNullOrWhiteSpace(webhookId) || !delivery.HasSignatureHeaders || !PayPalHosts.IsPayPalHttpsUrl(delivery.CertUrl))
        {
            return false;
        }

        string body;
        try
        {
            body = PayPalRequests.VerifyWebhook(webhookId, delivery);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            return false;
        }

        var text = await SendAuthorizedAsync(
            HttpMethod.Post, PayPalEndpoints.VerifyWebhookSignature, "verify webhook signature", body, null, fullRepresentation: false, ct);
        var answer = Read<PayPalVerifyWire>(text, "verify webhook signature");
        return string.Equals(answer.VerificationStatus, VerificationSuccess, StringComparison.Ordinal);
    }

    /// <summary>Sends an authorised call, replacing a rejected cached token once.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the environment's host.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="requestId">The <c>PayPal-Request-Id</c>, or <see langword="null"/> for none.</param>
    /// <param name="fullRepresentation">Whether to ask PayPal for the full resource in the answer.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="PayPalApiException">PayPal refused the call or could not be reached.</exception>
    private async Task<string> SendAuthorizedAsync(
        HttpMethod method,
        string path,
        string operation,
        string? jsonBody,
        string? requestId,
        bool fullRepresentation,
        CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var token = await GetTokenAsync(false, ct);
            using var request = NewRequest(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, token);
            if (requestId is not null)
            {
                request.Headers.TryAddWithoutValidation(RequestIdHeader, requestId);
            }

            if (fullRepresentation)
            {
                request.Headers.TryAddWithoutValidation(PreferHeader, ReturnRepresentation);
            }

            if (jsonBody is not null)
            {
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            }

            try
            {
                return await SendAsync(request, operation, ct);
            }
            catch (PayPalApiException ex) when (ex.HttpStatus == UnauthorizedStatus && attempt == 0)
            {
                // A 401 means PayPal rejected the token before acting, so one retry with a fresh token cannot repeat
                // a side effect. A second 401 is a real credential problem and is raised.
                await InvalidateTokenAsync(token, ct);
            }
        }
    }

    /// <summary>Gets a valid access token, requesting one when none is cached or it is about to expire, or when a new one is asked for.</summary>
    /// <param name="forceNew">Whether to request a token even when a cached one is still valid, as the connection check does.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The access token.</returns>
    /// <exception cref="PayPalApiException">PayPal rejected the credentials or could not be reached.</exception>
    private async Task<string> GetTokenAsync(bool forceNew, CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!forceNew && _token is not null && _time.GetUtcNow() < _tokenValidUntil)
            {
                return _token;
            }

            using var request = NewRequest(HttpMethod.Post, PayPalEndpoints.Token);
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue(BasicScheme, credentials);
            request.Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", ClientCredentialsGrant)]);

            var text = await SendAsync(request, "get access token", ct);
            var token = Read<PayPalTokenWire>(text, "get access token");
            if (string.IsNullOrEmpty(token.AccessToken))
            {
                throw new PayPalApiException("get access token", PayPalApiException.TransportFailure, null, null);
            }

            _token = token.AccessToken;
            _tokenValidUntil = _time.GetUtcNow().AddSeconds(token.ExpiresIn) - TokenSafetyMargin;
            return _token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    /// <summary>
    /// Forgets the cached token so the next call requests a new one, unless another call already replaced the token
    /// PayPal rejected: a fresh token must not be thrown away by a late 401 about an old one.
    /// </summary>
    /// <param name="rejected">The token PayPal answered 401 to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the cache has been updated.</returns>
    private async Task InvalidateTokenAsync(string rejected, CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (string.Equals(_token, rejected, StringComparison.Ordinal))
            {
                _token = null;
            }
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    /// <summary>Starts a request to the configured environment.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the environment's host.</param>
    /// <returns>The request, which the caller disposes.</returns>
    private HttpRequestMessage NewRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(PayPalEndpoints.BaseAddress(_options.Mode) + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    /// <summary>Sends a request and returns the body of a success answer.</summary>
    /// <param name="request">The request.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="ct">Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="PayPalApiException">PayPal answered with a failure status, or could not be reached in time.</exception>
    private async Task<string> SendAsync(HttpRequestMessage request, string operation, CancellationToken ct)
    {
        try
        {
            using var response = await _plugin.SendAsync(_http, request, RequestTimeout, ct);
            PluginHttp.EnsureFinalHost(response, request.RequestUri!);
            var bytes = await _plugin.ReadBoundedAsync(response, MaxBodyBytes, RequestTimeout, ct);
            var text = Encoding.UTF8.GetString(bytes);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, (int)response.StatusCode, text);
        }
        catch (PluginHttpException ex)
        {
            // The one place a transport fault, a timeout, a foreign host or an oversized body becomes the plugin's
            // own error.
            _logger.LogWarning("PayPal {Operation} got no usable answer from PayPal: {Fault}", operation, ex.Fault);
            throw new PayPalApiException(operation, PayPalApiException.TransportFailure, null, null, ex);
        }
    }

    /// <summary>Builds the exception for a failure answer, taking only the error name and debug id from the body.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">The response body text; read for the two safe fields and discarded.</param>
    /// <returns>The exception.</returns>
    private PayPalApiException Failure(string operation, int httpStatus, string text)
    {
        string? name = null;
        string? debugId = null;
        try
        {
            var error = JsonSerializer.Deserialize<PayPalErrorWire>(text, JsonOptions);
            name = error?.Name ?? error?.Error;
            debugId = error?.DebugId;
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning(
            "PayPal {Operation} answered HTTP {Status} {ErrorName} (debug id {DebugId})",
            operation,
            httpStatus,
            name,
            debugId);
        return new PayPalApiException(operation, httpStatus, name, debugId);
    }

    /// <summary>Reads a success body into a wire record.</summary>
    /// <typeparam name="T">The wire record.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The record.</returns>
    /// <exception cref="PayPalApiException">The body is not the JSON the call promises.</exception>
    private static T Read<T>(string text, string operation)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonOptions)
                ?? throw new PayPalApiException(operation, PayPalApiException.TransportFailure, null, null);
        }
        catch (JsonException ex)
        {
            throw new PayPalApiException(operation, PayPalApiException.TransportFailure, null, null, ex);
        }
    }
}
