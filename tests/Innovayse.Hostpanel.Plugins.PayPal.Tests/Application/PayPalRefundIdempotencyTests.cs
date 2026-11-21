using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>
/// The refund the host calls with a stable refund id: that id travels to PayPal as the <c>PayPal-Request-Id</c>, so a
/// retry of one refund cannot refund twice, while another refund of the same payment is not blocked by it.
/// </summary>
public class PayPalRefundIdempotencyTests
{
    /// <summary>The refund id the host stored before the first call.</summary>
    private const string RefundId = "9f2c1a7e5b3d4c0f8a6e";

    /// <summary>The refund answer PayPal gives for the first attempt.</summary>
    private const string RefundDone = """{"id":"1JU08902781691411","status":"COMPLETED"}""";

    /// <summary>The refund id becomes the request id of the refund call, called the way the host calls it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_SendsTheRefundIdAsThePayPalRequestId()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);
        IPaymentPlugin plugin = harness.Gateway;

        var reference = await plugin.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 400, RefundId, AlreadyRefundedMinor: 0), CancellationToken.None);

        Assert.Equal("1JU08902781691411", reference);
        var refund = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.RefundPath);
        Assert.Equal("hostpanel-refund-" + RefundId, refund.Headers["PayPal-Request-Id"]);
        Assert.Contains("4.00", refund.Body, StringComparison.Ordinal);
    }

    /// <summary>A retry of the same refund repeats the request id and gets the same reference, so PayPal answers the first refund.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RepeatsTheRequestIdAndTheReferenceOnARetry()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, RefundId, AlreadyRefundedMinor: 0);

        var first = await harness.Gateway.RefundAsync(instruction, CancellationToken.None);
        var retry = await harness.Gateway.RefundAsync(instruction, CancellationToken.None);

        Assert.Equal(first, retry);
        var ids = harness.Handler.Requests.Where(r => r.Path == PayPalSamples.RefundPath).Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(new[] { "hostpanel-refund-" + RefundId, "hostpanel-refund-" + RefundId }, ids);
    }

    /// <summary>A retry of a refund that already took the whole capture still reaches PayPal with the same id, so it gets the first answer instead of an error.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RetryAfterTheCaptureWasRefundedInFullStillReachesPayPal()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("REFUNDED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);

        var reference = await harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 1050, RefundId, AlreadyRefundedMinor: 0), CancellationToken.None);

        Assert.Equal("1JU08902781691411", reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, PayPalSamples.RefundPath));
    }

    /// <summary>Two refunds of the same amount have different ids, so their request ids differ and neither is taken for a repeat of the other.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_GivesAnotherRefundAnotherRequestId()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);

        await harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 400, "a", AlreadyRefundedMinor: 0), CancellationToken.None);
        await harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 400, "b", AlreadyRefundedMinor: 0), CancellationToken.None);

        var ids = harness.Handler.Requests.Where(r => r.Path == PayPalSamples.RefundPath).Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(new[] { "hostpanel-refund-a", "hostpanel-refund-b" }, ids);
    }

    /// <summary>The overload without a refund id still sends a fresh request id each call, as before.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithoutARefundIdUsesAFreshRequestIdEachCall()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);

        await harness.Gateway.RefundAsync(PayPalSamples.OrderId, 400, CancellationToken.None);
        await harness.Gateway.RefundAsync(PayPalSamples.OrderId, 400, CancellationToken.None);

        var ids = harness.Handler.Requests.Where(r => r.Path == PayPalSamples.RefundPath).Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(2, ids.Distinct().Count());
    }

    /// <summary>A refund of a capture that never held money is refused here too, and no refund call is made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesAnOrderThatWasNeverCaptured()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 100, RefundId, AlreadyRefundedMinor: 0), CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.RefundPath));
    }

    /// <summary>An instruction with a blank refund id is refused before any request is made, since a key built from nothing would protect nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesABlankRefundId()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 100, " ", AlreadyRefundedMinor: 0), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A refund of nothing is refused on this overload too, before any request is made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_RefusesANonPositiveAmount()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.RefundAsync(new RefundInstruction(PayPalSamples.OrderId, 0, RefundId, AlreadyRefundedMinor: 0), CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>With the host's transaction id the capture is read, found to belong to the order, and refunded, with no
    /// order read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_WithATransactionIdOfTheOrderRefundsThatCaptureWithoutReadingTheOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.CaptureReadPath, HttpStatusCode.OK, PayPalSamples.CaptureRead());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, RefundId, AlreadyRefundedMinor: 0)
        {
            TransactionId = PayPalSamples.CaptureId,
        };

        var reference = await harness.Gateway.RefundAsync(instruction, CancellationToken.None);

        Assert.Equal("1JU08902781691411", reference);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
        var refund = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.RefundPath);
        Assert.Equal("hostpanel-refund-" + RefundId, refund.Headers["PayPal-Request-Id"]);
        Assert.Contains("\"currency_code\":\"USD\"", refund.Body, StringComparison.Ordinal);
        Assert.Contains("4.00", refund.Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A capture that PayPal links to another order, or to none, is never refunded: the host's transaction id is only a
    /// claim, so nothing is sent to the refund endpoint.
    /// </summary>
    /// <param name="linkedOrderId">The order id PayPal states for the capture; null when it states none.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("OTHER6ORDER0ID")]
    [InlineData(null)]
    public async Task RefundAsync_WithATransactionIdOfAnotherOrderRefusesAndSendsNoRefund(string? linkedOrderId)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.CaptureReadPath, HttpStatusCode.OK, PayPalSamples.CaptureRead(linkedOrderId));
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, RefundId, AlreadyRefundedMinor: 0)
        {
            TransactionId = PayPalSamples.CaptureId,
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(instruction, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.RefundPath));
    }

    /// <summary>A transaction id of the host that is null, empty or blank counts as none: the order is read and its
    /// capture is found.</summary>
    /// <param name="transactionId">The value the host passed.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RefundAsync_WithoutAUsableTransactionIdReadsTheOrderFirst(string? transactionId)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, RefundDone);
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, RefundId, AlreadyRefundedMinor: 0)
        {
            TransactionId = transactionId,
        };

        await harness.Gateway.RefundAsync(instruction, CancellationToken.None);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, PayPalSamples.RefundPath));
    }
}
