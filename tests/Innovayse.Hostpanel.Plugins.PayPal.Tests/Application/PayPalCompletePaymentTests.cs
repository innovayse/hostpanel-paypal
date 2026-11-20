using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>The return step: an order the payer approved is captured here, and nowhere else.</summary>
public class PayPalCompletePaymentTests
{
    /// <summary>The return parameters a payer's browser brings back.</summary>
    private static readonly IReadOnlyDictionary<string, string> ReturnParameters =
        new Dictionary<string, string> { ["token"] = PayPalSamples.OrderId, ["PayerID"] = "PAYER-1" };

    /// <summary>Completes the payment of the sample order through the return step.</summary>
    /// <param name="harness">The gateway under test.</param>
    /// <param name="parameters">The return parameters; those of a normal return when <see langword="null"/>.</param>
    /// <returns>The status after the attempt.</returns>
    private static Task<GatewayPaymentStatus> CompleteAsync(GatewayHarness harness, IReadOnlyDictionary<string, string>? parameters = null)
    {
        return ((IPaymentReturnPlugin)harness.Gateway).CompleteAsync(PayPalSamples.OrderId, parameters ?? ReturnParameters, CancellationToken.None);
    }

    /// <summary>An approved order is captured, and the completed capture makes the payment paid with the amount PayPal took.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_CapturesAnApprovedOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured());

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(PayPalSamples.CaptureId, result.TransactionId);
        Assert.Equal(1050L, result.AmountMinor);
        Assert.Equal("840", result.Currency);
        var capture = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.CapturePath);
        Assert.Equal("hostpanel-capture-" + PayPalSamples.OrderId, capture.Headers["PayPal-Request-Id"]);
        Assert.Equal("return=representation", capture.Headers["Prefer"]);
    }

    /// <summary>An order that is not approved is not captured: the payer may have come back without approving.</summary>
    /// <param name="status">The order status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("CREATED")]
    [InlineData("PAYER_ACTION_REQUIRED")]
    public async Task CompleteAsync_DoesNotCaptureAnOrderThePayerHasNotApproved(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order(status));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.CapturePath));
    }

    /// <summary>A payer who returns twice changes nothing: an order captured earlier is read and not captured again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_DoesNotCaptureACompletedOrderAgain()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.CapturePath));
    }

    /// <summary>When PayPal says the order was captured meanwhile, the current order is read and reported.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_ReadsTheOrderAgainWhenItWasAlreadyCaptured()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("ORDER_ALREADY_CAPTURED"));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
    }

    /// <summary>A funding source PayPal declines at capture ends the payment as declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_IsDeclinedWhenTheInstrumentIsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("INSTRUMENT_DECLINED"));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal("INSTRUMENT_DECLINED", result.RawStatus);
    }

    /// <summary>Any other capture failure is raised so the host retries instead of concluding the payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_RaisesAnUnexpectedCaptureFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVER_ERROR"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => CompleteAsync(harness));

        Assert.Equal(500, ex.HttpStatus);
    }

    /// <summary>An order PayPal does not know is declined, as in a status read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_IsDeclinedForAnUnknownOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.NotFound, PayPalSamples.Error("RESOURCE_NOT_FOUND"));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
    }

    /// <summary>The values from the payer's browser decide nothing: forged ones capture the order the host stored and no other.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_IgnoresTheReturnParameters()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured());
        var forged = new Dictionary<string, string> { ["token"] = "OTHER-ORDER", ["PayerID"] = "x" };

        await CompleteAsync(harness, forged);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, PayPalSamples.CapturePath));
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Path.Contains("OTHER-ORDER", StringComparison.Ordinal));
    }

    /// <summary>A capture PayPal holds, for example an eCheck, stays pending and says why in the raw status.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_ReportsThePendingReasonOfAHeldCapture()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("PENDING", pendingReason: "ECHECK"));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Equal("COMPLETED/PENDING/ECHECK", result.RawStatus);
    }

    /// <summary>A reason that is not a plain code is left out of the raw status.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_LeavesOutAReasonThatIsNotAPlainCode()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("PENDING", pendingReason: "see the dashboard"));

        var result = await CompleteAsync(harness);

        Assert.Equal("COMPLETED/PENDING", result.RawStatus);
    }

    /// <summary>The answer to capturing an approved order is held to the same rule as a read: no amount means pending.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteAsync_IsPendingWhenTheCaptureAnswerHasNoAmount()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured(value: null, currency: null));

        var result = await CompleteAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.AmountMinor);
        Assert.Single(harness.Log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }
}
