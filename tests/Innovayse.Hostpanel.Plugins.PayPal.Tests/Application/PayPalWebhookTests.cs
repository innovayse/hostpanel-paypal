using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Webhook deliveries: signature verification through PayPal's verify call and the event that comes out of it.</summary>
public class PayPalWebhookTests
{
    /// <summary>The path of PayPal's signature verification endpoint.</summary>
    private const string VerifyPath = "/v1/notifications/verify-webhook-signature";

    /// <summary>A delivery body written the way PayPal writes it, with spacing and an escape the plugin must not disturb.</summary>
    private const string RawBody =
        "{ \"id\" : \"WH-EVENT-1\", \"event_type\":\"PAYMENT.CAPTURE.COMPLETED\", \"summary\":\"Payment caf\\u00e9\",\n"
        + "  \"resource\":{\"id\":\"" + PayPalSamples.CaptureId + "\",\"supplementary_data\":{\"related_ids\":{\"order_id\":\"" + PayPalSamples.OrderId + "\"}}} }";

    /// <summary>The headers of a delivery as PayPal sends them, in the case PayPal uses.</summary>
    private static readonly Dictionary<string, string> Headers = new()
    {
        ["PAYPAL-AUTH-ALGO"] = "SHA256withRSA",
        ["PAYPAL-CERT-URL"] = "https://api.sandbox.paypal.com/v1/notifications/certs/CERT-360caa42-fca2a594-1d93a270",
        ["PAYPAL-TRANSMISSION-ID"] = "b2384410-1d2a-11e3-bfc1-d7d2e8d3c8b6",
        ["PAYPAL-TRANSMISSION-SIG"] = "c2lnbmF0dXJl",
        ["PAYPAL-TRANSMISSION-TIME"] = "2026-01-01T12:00:00Z",
    };

    /// <summary>A verified delivery gives the event: its type, the capture, the order and the state it implies.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_ReturnsTheEventOfAVerifiedDelivery()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None);

        Assert.True(result.Verified);
        Assert.NotNull(result.Event);
        Assert.Equal("WH-EVENT-1", result.Event.Id);
        Assert.Equal(PayPalWebhookEventTypes.CaptureCompleted, result.Event.EventType);
        Assert.Equal(PayPalSamples.CaptureId, result.Event.CaptureId);
        Assert.Equal(PayPalSamples.OrderId, result.Event.GatewayOrderId);
        Assert.Equal(GatewayPaymentState.Paid, result.Event.State);
    }

    /// <summary>The verify request names the webhook, carries the five headers, and embeds the event exactly as received.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_SendsTheDeliveryToPayPalUnmodified()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");

        await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None);

        var sent = harness.Handler.Requests.Single(r => r.Path == VerifyPath);
        Assert.Equal("Bearer tok-1", sent.Headers["Authorization"]);
        using var json = JsonDocument.Parse(sent.Body);
        var root = json.RootElement;
        Assert.Equal("SHA256withRSA", root.GetProperty("auth_algo").GetString());
        Assert.Equal(Headers["PAYPAL-CERT-URL"], root.GetProperty("cert_url").GetString());
        Assert.Equal(Headers["PAYPAL-TRANSMISSION-ID"], root.GetProperty("transmission_id").GetString());
        Assert.Equal(Headers["PAYPAL-TRANSMISSION-SIG"], root.GetProperty("transmission_sig").GetString());
        Assert.Equal(Headers["PAYPAL-TRANSMISSION-TIME"], root.GetProperty("transmission_time").GetString());
        Assert.Equal(GatewayHarness.WebhookId, root.GetProperty("webhook_id").GetString());
        Assert.Contains(RawBody, sent.Body, StringComparison.Ordinal);
    }

    /// <summary>PayPal answering FAILURE makes the delivery untrusted: no event comes out of it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_RejectsADeliveryPayPalDoesNotConfirm()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, """{"verification_status":"FAILURE"}""");

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None);

        Assert.False(result.Verified);
        Assert.Null(result.Event);
    }

    /// <summary>Only an exact SUCCESS counts: a missing or different status is a rejection.</summary>
    /// <param name="answer">The body PayPal answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"verification_status":"success"}""")]
    [InlineData("""{"verification_status":"PENDING"}""")]
    [InlineData("""{"verification_status":null}""")]
    public async Task HandleWebhookAsync_TreatsAnythingButSuccessAsRejected(string answer)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.OK, answer);

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None);

        Assert.False(result.Verified);
    }

    /// <summary>A delivery missing any signature header is rejected without asking PayPal.</summary>
    /// <param name="missing">The header to leave out.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PAYPAL-AUTH-ALGO")]
    [InlineData("PAYPAL-CERT-URL")]
    [InlineData("PAYPAL-TRANSMISSION-ID")]
    [InlineData("PAYPAL-TRANSMISSION-SIG")]
    [InlineData("PAYPAL-TRANSMISSION-TIME")]
    public async Task HandleWebhookAsync_RejectsADeliveryWithAMissingHeader(string missing)
    {
        var harness = new GatewayHarness();
        var headers = Headers.Where(h => h.Key != missing).ToDictionary(h => h.Key, h => h.Value);

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(headers, RawBody), CancellationToken.None);

        Assert.False(result.Verified);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A certificate URL outside PayPal is rejected without asking PayPal.</summary>
    /// <param name="certUrl">The certificate URL the delivery names.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example.com/certs/CERT-1")]
    [InlineData("http://api.paypal.com/v1/notifications/certs/CERT-1")]
    [InlineData("https://paypal.com.evil.example/certs/CERT-1")]
    [InlineData("not a url")]
    public async Task HandleWebhookAsync_RejectsAForeignCertificateUrl(string certUrl)
    {
        var harness = new GatewayHarness();
        var headers = new Dictionary<string, string>(Headers) { ["PAYPAL-CERT-URL"] = certUrl };

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(headers, RawBody), CancellationToken.None);

        Assert.False(result.Verified);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A body that is not JSON is rejected without asking PayPal.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_RejectsABodyThatIsNotJson()
    {
        var harness = new GatewayHarness();

        var result = await harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, "<xml/>"), CancellationToken.None);

        Assert.False(result.Verified);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>Without the webhook id setting the plugin cannot verify and says so, rather than accepting deliveries.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_RequiresTheWebhookIdSetting()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.WebhookId] = null });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None));
    }

    /// <summary>When PayPal cannot be asked the delivery is neither accepted nor rejected: the failure is raised so the caller can retry.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleWebhookAsync_RaisesWhenPayPalCannotBeAsked()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, VerifyPath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVER_ERROR"));

        await Assert.ThrowsAsync<PayPalApiException>(() =>
            harness.Gateway.HandleWebhookAsync(PayPalWebhookDelivery.FromHeaders(Headers, RawBody), CancellationToken.None));
    }

    /// <summary>The text form of a delivery shows neither the signature headers nor the body, so a log line cannot leak them.</summary>
    [Fact]
    public void ToString_HidesTheHeadersAndTheBody()
    {
        var text = PayPalWebhookDelivery.FromHeaders(Headers, RawBody).ToString();

        Assert.DoesNotContain("c2lnbmF0dXJl", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CERT-360caa42", text, StringComparison.Ordinal);
        Assert.DoesNotContain("WH-EVENT-1", text, StringComparison.Ordinal);
        Assert.Contains("BodyLength", text, StringComparison.Ordinal);
    }

    /// <summary>Header names are matched without regard to case, as HTTP servers deliver them in either form.</summary>
    [Fact]
    public void FromHeaders_MatchesNamesWithoutCase()
    {
        var lower = Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => h.Value);

        var delivery = PayPalWebhookDelivery.FromHeaders(lower, RawBody);

        Assert.True(delivery.HasSignatureHeaders);
        Assert.Equal("SHA256withRSA", delivery.AuthAlgo);
        Assert.Equal(RawBody, delivery.Body);
    }
}
