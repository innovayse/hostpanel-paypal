using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>
/// The webhook as the host delivers it: a callback call with the raw body and the headers, answered with a plain
/// acknowledgement. A delivery PayPal confirms is accepted and recorded once, a forged one is refused, a redelivery is a
/// no-op, an event the plugin does not act on is acknowledged so PayPal stops sending it, and an outage on the
/// verification is answered with an error so PayPal sends the delivery again.
/// </summary>
public class PayPalWebhookEndpointTests
{
    /// <summary>The path of PayPal's signature verification endpoint.</summary>
    private const string VerifyPath = "/v1/notifications/verify-webhook-signature";

    /// <summary>A capture completed event written the way PayPal writes it, with spacing the plugin must not disturb.</summary>
    private const string CompletedEvent =
        "{ \"id\" : \"WH-EVENT-1\", \"event_type\":\"PAYMENT.CAPTURE.COMPLETED\",\n"
        + "  \"resource\":{\"id\":\"" + PayPalSamples.CaptureId + "\",\"supplementary_data\":{\"related_ids\":{\"order_id\":\"" + PayPalSamples.OrderId + "\"}}} }";

    /// <summary>The headers of a delivery as PayPal sends them, in lower case as a proxy may forward them.</summary>
    private static readonly string[][] SignatureHeaders =
    [
        ["paypal-auth-algo", "SHA256withRSA"],
        ["paypal-cert-url", "https://api.sandbox.paypal.com/v1/notifications/certs/CERT-360caa42-fca2a594-1d93a270"],
        ["paypal-transmission-id", "b2384410-1d2a-11e3-bfc1-d7d2e8d3c8b6"],
        ["paypal-transmission-sig", "c2lnbmF0dXJl"],
        ["paypal-transmission-time", "2026-01-01T12:00:00Z"],
    ];

    /// <summary>The plugin store the call carries.</summary>
    private readonly FakePluginStore _store = new();

    /// <summary>Builds the callback call the host would forward.</summary>
    /// <param name="body">The raw body.</param>
    /// <param name="area">The area the call is made through.</param>
    /// <param name="route">The declared route that matched.</param>
    /// <param name="withSignatureHeaders">Whether the five signature headers are sent.</param>
    /// <param name="certUrl">The certificate address to send instead of PayPal's, or <see langword="null"/> to keep it.</param>
    /// <param name="store">The store the host hands the call; the fake store of the test when <see langword="null"/>.</param>
    /// <param name="host">The host API the call carries; a plain host without the payment capability when <see
    /// langword="null"/>.</param>
    /// <returns>The call.</returns>
    private PluginCall CallWith(
        string body,
        PluginArea area = PluginArea.Callback,
        string route = "/webhook",
        bool withSignatureHeaders = true,
        string? certUrl = null,
        IPluginStore? store = null,
        IPluginHostApi? host = null)
    {
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = ["application/json"],
        };
        if (withSignatureHeaders)
        {
            foreach (var pair in SignatureHeaders)
            {
                headers[pair[0]] = [pair[0] == "paypal-cert-url" && certUrl is not null ? certUrl : pair[1]];
            }
        }

        return new PluginCall
        {
            Area = area,
            Method = PluginRouteMethod.Post,
            Route = route,
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host ?? new FakePluginHost(),
            Store = store ?? _store,
            Headers = headers,
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
        };
    }

    /// <summary>Reads the text of a raw reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>A delivery PayPal confirms is accepted with a plain 200, and recorded once under its event id with the state it implies.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcceptsADeliveryPayPalConfirms()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(200, reply.Status);
        Assert.StartsWith("text/plain", reply.ContentType, StringComparison.Ordinal);
        Assert.Equal("OK", TextOf(reply));
        Assert.Equal(
            $"PAYMENT.CAPTURE.COMPLETED;Paid;{PayPalSamples.OrderId}",
            _store.Values["paypal:event:WH-EVENT-1"]);
    }

    /// <summary>The verify request carries the headers whatever case they arrived in, and the event exactly as received.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_SendsTheDeliveryToPayPalUnmodified()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        var sent = harness.Handler.Requests.Single(r => r.Path == VerifyPath);
        Assert.Contains("\"transmission_id\":\"b2384410-1d2a-11e3-bfc1-d7d2e8d3c8b6\"", sent.Body, StringComparison.Ordinal);
        Assert.Contains(CompletedEvent, sent.Body, StringComparison.Ordinal);
    }

    /// <summary>A delivery PayPal answers FAILURE for is refused with a plain 400 that says nothing about why, and nothing is recorded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesADeliveryPayPalDoesNotConfirm()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"FAILURE"}""");

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.StartsWith("text/plain", reply.ContentType, StringComparison.Ordinal);
        Assert.Equal("Invalid signature", TextOf(reply));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A request without the signature headers is refused without asking PayPal anything.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesARequestWithoutSignatureHeaders()
    {
        var harness = new GatewayHarness();

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, withSignatureHeaders: false), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, VerifyPath));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A certificate address that is not PayPal's is never followed: the delivery is refused without a verify call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesACertificateAddressThatIsNotPayPals()
    {
        var harness = new GatewayHarness();

        var reply = await harness.Gateway.HandleAsync(
            CallWith(CompletedEvent, certUrl: "https://attacker.example.com/cert.pem"), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, VerifyPath));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>The same event delivered twice is acknowledged both times but recorded once, so a redelivery changes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesARedeliveryWithoutRecordingItAgain()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var first = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);
        var second = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(200, first.Status);
        Assert.Equal(200, second.Status);
        Assert.Equal("OK", TextOf(second));
        Assert.Equal(1, _store.Writes);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, VerifyPath));
    }

    /// <summary>An event type the plugin does not act on is acknowledged with 200, so PayPal does not retry it, and is not recorded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesAnUnknownEventType()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        const string body = """{"id":"WH-EVENT-9","event_type":"BILLING.PLAN.CREATED","resource":{"id":"P-1"}}""";

        var reply = await harness.Gateway.HandleAsync(CallWith(body), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal("OK", TextOf(reply));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A verified body that is not an event is acknowledged and dropped.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesAVerifiedBodyThatIsNotAnEvent()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var reply = await harness.Gateway.HandleAsync(CallWith("""{"hello":"world"}"""), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>When PayPal cannot be asked the delivery is neither confirmed nor rejected, so the answer is an error and PayPal sends it again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AsksPayPalToRetryWhenVerificationIsUnavailable()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVICE_ERROR"));

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(500, reply.Status);
        Assert.Equal("Verification is unavailable", TextOf(reply));
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>With no webhook id saved nothing can be verified, so every delivery is refused and PayPal is not called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusesEveryDeliveryWhenNoWebhookIdIsSaved()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.WebhookId] = null });

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal("Webhook is not configured", TextOf(reply));
        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A call that did not come through the declared callback route gets a problem, never an acknowledgement.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AnswersAProblemForACallThatIsNotTheCallbackRoute()
    {
        var harness = new GatewayHarness();

        var wrongArea = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, area: PluginArea.Client), CancellationToken.None);
        var wrongRoute = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, route: "/other"), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, wrongArea.Kind);
        Assert.Equal(PluginReplyKind.Problem, wrongRoute.Kind);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>Only an exact SUCCESS counts: a missing or different status is a rejection.</summary>
    /// <param name="answer">The body PayPal answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"verification_status":"success"}""")]
    [InlineData("""{"verification_status":"PENDING"}""")]
    [InlineData("""{"verification_status":null}""")]
    public async Task HandleAsync_TreatsAnythingButSuccessAsRejected(string answer)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, answer);

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>An event is recorded with an expiry inside the store's limit, so old markers never fill the quota.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RecordsTheEventWithATimeToLive()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.NotNull(_store.LastTimeToLive);
        Assert.True(_store.LastTimeToLive > TimeSpan.Zero);
        Assert.True(_store.LastTimeToLive <= PluginStoreLimits.MaxTimeToLive);
        Assert.True(_store.Values.ContainsKey("paypal:event:WH-EVENT-1"));
    }

    /// <summary>A store that is full answers PayPal 200 anyway and the event is still logged, so PayPal stops retrying.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesAnEventWhenTheStoreQuotaIsFull()
    {
        _store.QuotaFull = true;
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal("OK", TextOf(reply));
        Assert.Equal(0, _store.Writes);
        Assert.Contains(harness.Log.Messages, message => message.Contains("store is full", StringComparison.Ordinal));
        Assert.Contains(harness.Log.Messages, message => message.Contains("verified", StringComparison.Ordinal));
    }

    /// <summary>A host store that cannot expire keys gets no never-expiring record: the event is acknowledged and not recorded.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesAnEventWithoutRecordingItWhenTheStoreCannotExpireKeys()
    {
        var plain = new PlainPluginStore();
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, store: plain), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal(0, plain.Writes);
        Assert.Contains(harness.Log.Messages, message => message.Contains("cannot expire keys", StringComparison.Ordinal));
    }

    /// <summary>An event id that cannot be a store key is acknowledged and dropped, using the SDK's own key rule.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_DropsAnEventWhoseIdCannotBeAStoreKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var body = CompletedEvent.Replace("WH-EVENT-1", "WH EVENT/1", StringComparison.Ordinal);

        var reply = await harness.Gateway.HandleAsync(CallWith(body), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A dispute is recorded and logged as a warning with its reason code, since the host cannot receive it.</summary>
    /// <param name="eventType">The dispute event type.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("CUSTOMER.DISPUTE.CREATED")]
    [InlineData("CUSTOMER.DISPUTE.UPDATED")]
    [InlineData("CUSTOMER.DISPUTE.RESOLVED")]
    public async Task HandleAsync_RecordsAndAcknowledgesADispute(string eventType)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var body = "{\"id\":\"WH-DISPUTE-1\",\"event_type\":\"" + eventType + "\",\"resource\":{\"dispute_id\":\"PP-D-1\",\"reason\":\"UNAUTHORISED\"}}";

        var reply = await harness.Gateway.HandleAsync(CallWith(body), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.True(_store.Values.ContainsKey("paypal:event:WH-DISPUTE-1"));
        Assert.Contains(harness.Log.Messages, message => message.Contains("WH-DISPUTE-1", StringComparison.Ordinal) && message.Contains("UNAUTHORISED", StringComparison.Ordinal));
    }

    /// <summary>A verified capture event that names its order asks the host to read that order, once.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AsksTheHostToReadTheOrderOfACaptureEvent()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var host = new RecordingPaymentHost();

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, host: host), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal(new[] { PayPalSamples.OrderId }, host.RequestedOrders);
    }

    /// <summary>A dispute names no order, so nothing is asked of the host.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_DoesNotAskTheHostForADispute()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var host = new RecordingPaymentHost();
        var body = "{\"id\":\"WH-DISPUTE-2\",\"event_type\":\"CUSTOMER.DISPUTE.CREATED\","
            + "\"resource\":{\"reason\":\"UNAUTHORISED\"}}";

        var reply = await harness.Gateway.HandleAsync(CallWith(body, host: host), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Empty(host.RequestedOrders);
    }

    /// <summary>A redelivered event is dropped before the host is asked, so a repeat does not ask twice.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_DoesNotAskTheHostAgainForARedelivery()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var host = new RecordingPaymentHost();

        await harness.Gateway.HandleAsync(CallWith(CompletedEvent, host: host), CancellationToken.None);
        await harness.Gateway.HandleAsync(CallWith(CompletedEvent, host: host), CancellationToken.None);

        Assert.Single(host.RequestedOrders);
    }

    /// <summary>A delivery PayPal did not confirm never reaches the host.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_DoesNotAskTheHostForAnUnverifiedDelivery()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"FAILURE"}""");
        var host = new RecordingPaymentHost();

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, host: host), CancellationToken.None);

        Assert.Equal(400, reply.Status);
        Assert.Empty(host.RequestedOrders);
    }

    /// <summary>A host that cannot take the request does not change the answer to PayPal: the event is still
    /// acknowledged.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_StillAcknowledgesWhenTheHostFailsTheRequest()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        var host = new RecordingPaymentHost { Fails = true };

        var reply = await harness.Gateway.HandleAsync(CallWith(CompletedEvent, host: host), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal("OK", TextOf(reply));
        Assert.Contains(
            harness.Log.Messages, message => message.Contains("InvalidOperationException", StringComparison.Ordinal));
    }

    /// <summary>A host without the payment capability is not asked and the event is acknowledged as before.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AcknowledgesWhenTheHostLacksThePaymentCapability()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var call = CallWith(CompletedEvent, host: new FakePluginHost());

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        Assert.Equal(200, reply.Status);
    }
}
