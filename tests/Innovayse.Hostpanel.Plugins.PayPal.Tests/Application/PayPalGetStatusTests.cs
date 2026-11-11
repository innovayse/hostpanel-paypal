using System.Net;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Reading a payment's state, including the capture of an order the payer approved.</summary>
public class PayPalGetStatusTests
{
    /// <summary>An order the payer has not approved yet is pending and nothing is captured.</summary>
    /// <param name="status">The order status word.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("CREATED")]
    [InlineData("PAYER_ACTION_REQUIRED")]
    [InlineData("SAVED")]
    [InlineData("SOMETHING_NEW")]
    public async Task GetStatusAsync_IsPendingBeforeApproval(string status)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order(status));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.CapturePath));
    }

    /// <summary>An approved order is captured, and the completed capture makes the payment paid with the amount PayPal took.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_CapturesAnApprovedOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured());

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(PayPalSamples.CaptureId, result.TransactionId);
        Assert.Equal(1050L, result.AmountMinor);
        Assert.Equal("840", result.Currency);
        var capture = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.CapturePath);
        Assert.Equal("hostpanel-capture-" + PayPalSamples.OrderId, capture.Headers["PayPal-Request-Id"]);
        Assert.Equal("return=representation", capture.Headers["Prefer"]);
    }

    /// <summary>An order captured earlier is read, not captured twice.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_DoesNotCaptureACompletedOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.CapturePath));
    }

    /// <summary>When PayPal says the order was captured meanwhile, the current order is read and reported.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReadsTheOrderAgainWhenItWasAlreadyCaptured()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("ORDER_ALREADY_CAPTURED"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
    }

    /// <summary>A funding source PayPal declines at capture ends the payment as declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsDeclinedWhenTheInstrumentIsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("INSTRUMENT_DECLINED"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.Equal("INSTRUMENT_DECLINED", result.RawStatus);
    }

    /// <summary>Any other capture failure is raised so the host retries instead of concluding the payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnUnexpectedCaptureFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVER_ERROR"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(500, ex.HttpStatus);
    }

    /// <summary>A voided order is declined.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsDeclinedWhenTheOrderIsVoided()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("VOIDED"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
    }

    /// <summary>A capture PayPal holds is still pending; a denied or failed one is declined; a refunded one is never declined.</summary>
    /// <param name="captureStatus">The capture status word.</param>
    /// <param name="expected">The state the host should see.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PENDING", GatewayPaymentState.Pending)]
    [InlineData("DECLINED", GatewayPaymentState.Declined)]
    [InlineData("FAILED", GatewayPaymentState.Declined)]
    [InlineData("REFUNDED", GatewayPaymentState.Pending)]
    [InlineData("PARTIALLY_REFUNDED", GatewayPaymentState.Paid)]
    [InlineData("SOMETHING_NEW", GatewayPaymentState.Pending)]
    public async Task GetStatusAsync_MapsTheCaptureStatus(string captureStatus, GatewayPaymentState expected)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(captureStatus));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(expected, result.State);
        Assert.Equal(expected == GatewayPaymentState.Paid, result.TransactionId is not null);
    }

    /// <summary>A completed order with no capture in it is never reported as paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_NeverCallsACompletedOrderWithoutACapturePaid()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("COMPLETED"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
    }

    /// <summary>The captured amount and currency are reported in the host's units so it can compare them with the invoice.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReportsAWholeUnitCurrencyInMinorUnits()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Currency] = "JPY" });
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(value: "1500", currency: "JPY"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(1500L, result.AmountMinor);
        Assert.Equal("392", result.Currency);
    }

    /// <summary>A completed capture that lacks a known, positive amount is held as pending, never paid, so the host cannot be handed an unchecked sum.</summary>
    /// <param name="value">The captured value, or <see langword="null"/> when PayPal states no amount.</param>
    /// <param name="currency">The captured currency, or <see langword="null"/> when PayPal states no currency; an empty text keeps the amount and blanks only the currency.</param>
    /// <param name="reason">A part of the reason the warning gives.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null, null, "captured currency")]
    [InlineData(null, "USD", "captured currency")]
    [InlineData("10.50", null, "captured currency")]
    [InlineData("not-a-number", "USD", "captured amount")]
    [InlineData("0.00", "USD", "captured amount")]
    [InlineData("-10.50", "USD", "captured amount")]
    [InlineData("10.50", "XXX", "captured currency")]
    [InlineData("", "USD", "captured amount")]
    [InlineData("10.505", "USD", "captured amount")]
    [InlineData("99999999999999999999", "USD", "captured amount")]
    [InlineData("10.50", "", "captured currency")]
    public async Task GetStatusAsync_IsPendingWhenTheAmountOrCurrencyIsMissingOrUnknown(string? value, string? currency, string reason)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(value: value, currency: currency));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Null(result.AmountMinor);
        Assert.Null(result.Currency);
        Assert.Single(
            harness.Log.Messages,
            message => message.Contains("held as pending", StringComparison.Ordinal) && message.Contains(reason, StringComparison.Ordinal));
    }

    /// <summary>A captured order whose capture has no id is held as pending with a warning, never paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsPendingWhenTheCaptureHasNoId()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(captureId: null));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Single(harness.Log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }

    /// <summary>A partly refunded capture without an amount is held as pending, like a completed one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsPendingWhenAPartlyRefundedCaptureHasNoAmount()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("PARTIALLY_REFUNDED", value: null, currency: null));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.AmountMinor);
    }

    /// <summary>The answer to capturing an approved order is held to the same rule: no amount means pending.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsPendingWhenTheCaptureAnswerHasNoAmount()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured(value: null, currency: null));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.AmountMinor);
        Assert.Single(harness.Log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }

    /// <summary>A capture that PayPal reports with everything the host checks logs no warning.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_LogsNoWarningForAValidPaidCapture()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.DoesNotContain(harness.Log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }

    /// <summary>A completed order whose id is not the one the host asked about is held as pending, never paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsPendingWhenTheOrderIdDiffersFromTheRequestedOne()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(orderId: "9Z999999ZZ999999Z"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.Null(result.TransactionId);
        Assert.Single(harness.Log.Messages, message => message.Contains("held as pending", StringComparison.Ordinal));
    }

    /// <summary>An order PayPal does not know is declined, as a session that never completed.</summary>
    /// <param name="status">The HTTP status PayPal answers.</param>
    /// <param name="name">The error name PayPal answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND")]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_RESOURCE_ID")]
    public async Task GetStatusAsync_IsDeclinedForAnUnknownOrder(HttpStatusCode status, string name)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, status, PayPalSamples.Error(name));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
    }

    /// <summary>A PayPal outage is raised, not read as a decline, so the host asks again later.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_RaisesAnOutage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.ServiceUnavailable, "<html>down</html>");

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(503, ex.HttpStatus);
        Assert.Null(ex.ErrorName);
    }

    /// <summary>The access token is requested once and reused by every later call of the same gateway, not fetched per call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReusesTheAccessTokenAcrossCalls()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("CREATED"));

        await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);
        await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);
        await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, "/v1/oauth2/token"));
        Assert.Equal(3, harness.Handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
    }

    /// <summary>An order id with path characters cannot change which resource is read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_EscapesTheOrderIdInThePath()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, "/v2/checkout/orders/..%2F..%2Fv1%2Fsecret", HttpStatusCode.NotFound, PayPalSamples.Error("RESOURCE_NOT_FOUND"));

        var result = await harness.Gateway.GetStatusAsync("../../v1/secret", CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, result.State);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path.Contains("/v1/secret", StringComparison.Ordinal));
    }
}
