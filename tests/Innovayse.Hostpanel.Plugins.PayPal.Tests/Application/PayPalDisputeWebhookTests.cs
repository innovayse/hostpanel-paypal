using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>A resolved dispute names the capture only; the plugin finds the order and asks the host to read it.</summary>
public class PayPalDisputeWebhookTests
{
    /// <summary>A verified resolved dispute leads to a request to the host to read the order of the disputed capture.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_AsksTheHostToReadTheOrderOfAResolvedDispute()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v1/notifications/verify-webhook-signature", HttpStatusCode.OK, """{"verification_status":"SUCCESS"}""");
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.CaptureReadPath, HttpStatusCode.OK, PayPalSamples.CaptureRead());
        var host = new RecordingPaymentHost();
        var body = "{\"id\":\"WH-D-9\",\"event_type\":\"CUSTOMER.DISPUTE.RESOLVED\",\"resource\":{\"dispute_id\":\"PP-D-1\","
            + "\"disputed_transactions\":[{\"seller_transaction_id\":\"" + PayPalSamples.CaptureId + "\"}]}}";
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["paypal-auth-algo"] = ["SHA256withRSA"],
            ["paypal-cert-url"] = ["https://api.sandbox.paypal.com/v1/notifications/certs/CERT-1"],
            ["paypal-transmission-id"] = ["id-1"],
            ["paypal-transmission-sig"] = ["c2ln"],
            ["paypal-transmission-time"] = ["2026-01-01T12:00:00Z"],
        };
        var call = new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/webhook",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = new FakePluginStore(),
            Headers = headers,
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/json",
        };

        var reply = await harness.Gateway.HandleAsync(call, CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Equal(new[] { PayPalSamples.OrderId }, host.RequestedOrders);
    }
}
