using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Refunding a captured payment through the order the host knows.</summary>
public class PayPalRefundTests
{
    /// <summary>The refund is made against the capture found in the order, for the amount asked, in the capture's currency.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefundsTheCaptureOfTheOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, """{"id":"1JU08902781691411","status":"COMPLETED"}""");

        var reference = await harness.Gateway.RefundAsync(PayPalSamples.OrderId, 400, CancellationToken.None);

        Assert.Equal("1JU08902781691411", reference);
        var request = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.RefundPath);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("USD", body.RootElement.GetProperty("amount").GetProperty("currency_code").GetString());
        Assert.Equal("4.00", body.RootElement.GetProperty("amount").GetProperty("value").GetString());
        Assert.StartsWith("hostpanel-refund-", request.Headers["PayPal-Request-Id"], StringComparison.Ordinal);
    }

    /// <summary>A refund PayPal accepts but settles later is still a refund; the host gets its reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_AcceptsAPendingRefund()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, """{"id":"R-PENDING","status":"PENDING"}""");

        var reference = await harness.Gateway.RefundAsync(PayPalSamples.OrderId, 1050, CancellationToken.None);

        Assert.Equal("R-PENDING", reference);
    }

    /// <summary>A refund PayPal reports as failed or cancelled is never reported to the host as done.</summary>
    /// <param name="status">The refund status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("FAILED")]
    [InlineData("CANCELLED")]
    [InlineData("SOMETHING_NEW")]
    public async Task RefundAsync_RaisesWhenTheRefundDidNotHappen(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, $$$"""{"id":"R-1","status":"{{{status}}}"}""");

        await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.RefundAsync(PayPalSamples.OrderId, 100, CancellationToken.None));
    }

    /// <summary>PayPal refusing the refund (for example more than was captured) is raised with its error name.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RaisesPayPalsRefusal()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("CAPTURE_FULLY_REFUNDED"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.RefundAsync(PayPalSamples.OrderId, 100, CancellationToken.None));

        Assert.Equal("CAPTURE_FULLY_REFUNDED", ex.ErrorName);
    }

    /// <summary>An order with nothing captured has nothing to refund, and no refund call is made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnOrderThatWasNeverCaptured()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(PayPalSamples.OrderId, 100, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.RefundPath));
    }

    /// <summary>A fully refunded capture holds no money, so a further refund is not attempted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAFullyRefundedCapture()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("REFUNDED"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(PayPalSamples.OrderId, 100, CancellationToken.None));
    }

    /// <summary>A zero or negative refund amount is refused before any call.</summary>
    /// <param name="amount">The amount.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    public async Task RefundAsync_RefusesANonPositiveAmount(long amount)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => harness.Gateway.RefundAsync(PayPalSamples.OrderId, amount, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
