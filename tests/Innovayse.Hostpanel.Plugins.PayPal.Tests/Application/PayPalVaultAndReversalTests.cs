using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Saving the method with a payment, reversals decided by a dispute, and refunds that settle later.</summary>
public class PayPalVaultAndReversalTests
{
    /// <summary>A payment that asks to save the method sends the vault attributes under the customer the host passed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AsksPayPalToSaveTheMethodOnSuccess()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.OK, PayPalSamples.Created());
        var instruction = new PaymentInstruction("INV-1", 1050, "https://panel.example.com/return", null, null, true, PayPalSamples.CustomerId);

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Path == PayPalSamples.OrdersPath).Body);
        var attributes = body.RootElement.GetProperty("payment_source").GetProperty("paypal").GetProperty("attributes");
        Assert.Equal(PayPalSamples.CustomerId, attributes.GetProperty("customer").GetProperty("id").GetString());
        Assert.Equal("ON_SUCCESS", attributes.GetProperty("vault").GetProperty("store_in_vault").GetString());
        Assert.Equal("MERCHANT", attributes.GetProperty("vault").GetProperty("usage_type").GetString());
    }

    /// <summary>A payment that does not ask to save the method, or has no valid customer, sends no vault attributes.</summary>
    /// <param name="save">Whether saving is asked.</param>
    /// <param name="customer">The customer reference.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(false, "hp0123456789abcdef0123")]
    [InlineData(true, null)]
    [InlineData(true, "bad id&x")]
    public async Task CreatePaymentAsync_SendsNoVaultAttributesWithoutAValidRequest(bool save, string? customer)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.OK, PayPalSamples.Created());
        var instruction = new PaymentInstruction("INV-1", 1050, "https://panel.example.com/return", null, null, save, customer);

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Path == PayPalSamples.OrdersPath).Body);
        Assert.False(body.RootElement.GetProperty("payment_source").GetProperty("paypal").TryGetProperty("attributes", out _));
    }

    /// <summary>A paid order whose account PayPal stored reports the saved method; one PayPal only created an id for does not.</summary>
    /// <param name="vaultStatus">The vault status word.</param>
    /// <param name="saved">Whether a method is reported.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("VAULTED", true)]
    [InlineData("CREATED", false)]
    [InlineData("APPROVED", false)]
    public async Task GetStatusAsync_ReportsTheSavedMethodOnlyOnceStored(string vaultStatus, bool saved)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(vaultId: "tok-1", vaultStatus: vaultStatus));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, result.State);
        Assert.Equal(saved, result.SavedMethod is not null);
        Assert.Equal(saved ? "tok-1" : null, result.SavedMethod?.MethodRef);
    }

    /// <summary>A fully refunded capture is reversed when a resolved dispute was decided for the payer.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_IsReversedWhenTheDisputeWentToThePayer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("REFUNDED"));
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.DisputesPath, HttpStatusCode.OK, PayPalSamples.DisputeList("PP-D-1"));
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.DisputesPath + "/PP-D-1", HttpStatusCode.OK, PayPalSamples.Dispute("PP-D-1", "RESOLVED_BUYER_FAVOUR"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Reversed, result.State);
        Assert.Contains("disputed_transaction_id=" + PayPalSamples.CaptureId, harness.Handler.Requests.Single(r => r.Path == PayPalSamples.DisputesPath).Query, StringComparison.Ordinal);
    }

    /// <summary>A dispute decided for the merchant, one about another capture, or none at all leaves the refunded payment pending.</summary>
    /// <param name="outcome">The outcome word.</param>
    /// <param name="captureId">The capture the dispute is about.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("RESOLVED_SELLER_FAVOUR", PayPalSamples.CaptureId)]
    [InlineData("RESOLVED_BUYER_FAVOUR", "OTHER-CAPTURE")]
    public async Task GetStatusAsync_StaysPendingWhenTheDisputeDidNotTakeThisPaymentBack(string outcome, string captureId)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("REFUNDED"));
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.DisputesPath, HttpStatusCode.OK, PayPalSamples.DisputeList("PP-D-1"));
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.DisputesPath + "/PP-D-1", HttpStatusCode.OK, PayPalSamples.Dispute("PP-D-1", outcome, captureId));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
    }

    /// <summary>When the disputes cannot be read the payment is never called reversed on a guess.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_StaysPendingWhenTheDisputesCannotBeRead()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured("REFUNDED"));
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.DisputesPath, HttpStatusCode.Forbidden, PayPalSamples.Error("NOT_AUTHORIZED"));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, result.State);
        Assert.DoesNotContain(harness.Log.Messages, m => m.Contains("SECRET-DETAIL", StringComparison.Ordinal));
    }

    /// <summary>A declined capture tells the host why in the SDK's own vocabulary.</summary>
    /// <param name="captureStatus">The capture status word.</param>
    /// <param name="expected">The reason.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("DECLINED", PaymentFailureReason.Declined)]
    [InlineData("FAILED", PaymentFailureReason.ProcessingError)]
    public async Task GetStatusAsync_MapsADeclinedCaptureToAFailureReason(string captureStatus, PaymentFailureReason expected)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured(captureStatus));

        var result = await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(expected, result.FailureReason);
    }

    /// <summary>A refund PayPal has not settled is started as pending, and a completed one as completed.</summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="expected">The state.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("COMPLETED", PaymentRefundState.Completed)]
    [InlineData("PENDING", PaymentRefundState.Pending)]
    public async Task StartRefundAsync_ReportsWhereTheRefundStands(string status, PaymentRefundState expected)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Captured());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.RefundPath, HttpStatusCode.Created, PayPalSamples.RefundBody(status));
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, "refund-1", 0);

        var result = await ((IPaymentRefundStatePlugin)harness.Gateway).StartRefundAsync(instruction, CancellationToken.None);

        Assert.Equal(expected, result.State);
        Assert.Equal("1JU08902781691411", result.GatewayReference);
    }

    /// <summary>A started refund is followed by its id: pending until PayPal finishes it, failed when PayPal cancels it, raised when unknown.</summary>
    /// <param name="status">The refund status word.</param>
    /// <param name="expected">The state; <see langword="null"/> when the read must raise.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("COMPLETED", PaymentRefundState.Completed)]
    [InlineData("PENDING", PaymentRefundState.Pending)]
    [InlineData("CANCELLED", PaymentRefundState.Failed)]
    [InlineData("FAILED", PaymentRefundState.Failed)]
    [InlineData("SOMETHING_NEW", null)]
    public async Task GetRefundStateAsync_ReadsTheRefund(string status, PaymentRefundState? expected)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, "/v2/payments/refunds/R-1", HttpStatusCode.OK, PayPalSamples.RefundBody(status, "R-1"));
        var gateway = (IPaymentRefundStatePlugin)harness.Gateway;
        var instruction = new RefundInstruction(PayPalSamples.OrderId, 400, "refund-1", 0);

        if (expected is null)
        {
            await Assert.ThrowsAsync<global::Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions.PayPalApiException>(
                () => gateway.GetRefundStateAsync(instruction, "R-1", CancellationToken.None));
            return;
        }

        var result = await gateway.GetRefundStateAsync(instruction, "R-1", CancellationToken.None);

        Assert.Equal(expected, result.State);
        Assert.Equal("R-1", result.GatewayReference);
    }
}
