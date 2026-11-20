using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Infrastructure.Webhooks;

/// <summary>Reading the fields the plugin needs out of a webhook event.</summary>
public class PayPalWebhookEventParserTests
{
    /// <summary>The parser under test; it holds no state.</summary>
    private static readonly PayPalWebhookEventParser Parser = new();

    /// <summary>Each capture event type implies the state the host should see.</summary>
    /// <param name="eventType">The event type.</param>
    /// <param name="expected">The state it implies.</param>
    [Theory]
    [InlineData("PAYMENT.CAPTURE.COMPLETED", GatewayPaymentState.Paid)]
    [InlineData("PAYMENT.CAPTURE.PENDING", GatewayPaymentState.Pending)]
    [InlineData("PAYMENT.CAPTURE.DENIED", GatewayPaymentState.Declined)]
    public void Parse_MapsTheEventTypeToAState(string eventType, GatewayPaymentState expected)
    {
        var parsed = Parser.Parse($$$"""{"id":"WH-1","event_type":"{{{eventType}}}","resource":{"id":"CAP-1"}}""");

        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed.State);
    }

    /// <summary>A refund and a reversal imply no state: money moved back, and declined would say the payment never happened.</summary>
    /// <param name="eventType">The event type.</param>
    [Theory]
    [InlineData("PAYMENT.CAPTURE.REFUNDED")]
    [InlineData("PAYMENT.CAPTURE.REVERSED")]
    public void Parse_ImpliesNoStateForARefundOrReversal(string eventType)
    {
        var parsed = Parser.Parse($$$"""{"id":"WH-1","event_type":"{{{eventType}}}","resource":{"id":"CAP-1"}}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.State);
    }

    /// <summary>An event type the plugin does not act on is still returned, with no state, so the caller can acknowledge it.</summary>
    [Fact]
    public void Parse_ReturnsNoStateForAnUnrelatedEvent()
    {
        var parsed = Parser.Parse("""{"id":"WH-2","event_type":"BILLING.PLAN.CREATED","resource":{}}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.State);
        Assert.Null(parsed.GatewayOrderId);
    }

    /// <summary>The order id is read from the supplementary data of the resource.</summary>
    [Fact]
    public void Parse_ReadsTheOrderId()
    {
        var parsed = Parser.Parse(
            """{"id":"WH-3","event_type":"PAYMENT.CAPTURE.COMPLETED","resource":{"id":"CAP-3","supplementary_data":{"related_ids":{"order_id":"ORD-3"}}}}""");

        Assert.Equal("ORD-3", parsed!.GatewayOrderId);
    }

    /// <summary>A body that is not an event object reads as no event.</summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"event_type":""}""")]
    [InlineData("""{"event_type":5}""")]
    public void Parse_ReturnsNullForABodyThatIsNotAnEvent(string body)
    {
        Assert.Null(Parser.Parse(body));
    }

    /// <summary>An event with a resource that is not an object still yields the type without throwing.</summary>
    [Fact]
    public void Parse_ToleratesAResourceThatIsNotAnObject()
    {
        var parsed = Parser.Parse("""{"id":"WH-4","event_type":"PAYMENT.CAPTURE.COMPLETED","resource":"x"}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.GatewayOrderId);
    }

    /// <summary>The three dispute events are read, imply no payment state and carry the dispute's reason code.</summary>
    /// <param name="eventType">The event type.</param>
    [Theory]
    [InlineData("CUSTOMER.DISPUTE.CREATED")]
    [InlineData("CUSTOMER.DISPUTE.UPDATED")]
    [InlineData("CUSTOMER.DISPUTE.RESOLVED")]
    public void Parse_ReadsTheReasonOfADispute(string eventType)
    {
        var parsed = Parser.Parse("{\"id\":\"WH-5\",\"event_type\":\"" + eventType + "\",\"resource\":{\"dispute_id\":\"PP-D-1\",\"reason\":\"MERCHANDISE_OR_SERVICE_NOT_RECEIVED\"}}");

        Assert.NotNull(parsed);
        Assert.Null(parsed.State);
        Assert.Equal("MERCHANDISE_OR_SERVICE_NOT_RECEIVED", parsed.Reason);
    }

    /// <summary>A pending capture carries the reason PayPal holds it for.</summary>
    [Fact]
    public void Parse_ReadsThePendingReasonOfACapture()
    {
        var parsed = Parser.Parse(
            """{"id":"WH-6","event_type":"PAYMENT.CAPTURE.PENDING","resource":{"id":"CAP-6","status_details":{"reason":"ECHECK"}}}""");

        Assert.Equal(GatewayPaymentState.Pending, parsed!.State);
        Assert.Equal("ECHECK", parsed.Reason);
    }

    /// <summary>A reason that is not a plain code is dropped, since the word reaches a log.</summary>
    /// <param name="reason">The reason PayPal sent.</param>
    [Theory]
    [InlineData("echeck pending, see https://example.com")]
    [InlineData("lower_case")]
    [InlineData("")]
    public void Parse_DropsAReasonThatIsNotAPlainCode(string reason)
    {
        var parsed = Parser.Parse(
            "{\"id\":\"WH-7\",\"event_type\":\"PAYMENT.CAPTURE.PENDING\",\"resource\":{\"status_details\":{\"reason\":\"" + reason + "\"}}}");

        Assert.NotNull(parsed);
        Assert.Null(parsed.Reason);
    }

    /// <summary>An event type that carries no reason has none, even when its resource has a field of that name.</summary>
    [Fact]
    public void Parse_ReadsNoReasonForACompletedCapture()
    {
        var parsed = Parser.Parse("""{"id":"WH-8","event_type":"PAYMENT.CAPTURE.COMPLETED","resource":{"reason":"ECHECK"}}""");

        Assert.Null(parsed!.Reason);
    }
}
