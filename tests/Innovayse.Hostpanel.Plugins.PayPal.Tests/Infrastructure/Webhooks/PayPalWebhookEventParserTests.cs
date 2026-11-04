using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Webhooks;
using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Infrastructure.Webhooks;

/// <summary>Reading the fields the plugin needs out of a webhook event.</summary>
public class PayPalWebhookEventParserTests
{
    /// <summary>Each capture event type implies the state the host should see.</summary>
    /// <param name="eventType">The event type.</param>
    /// <param name="expected">The state it implies.</param>
    [Theory]
    [InlineData("PAYMENT.CAPTURE.COMPLETED", GatewayPaymentState.Paid)]
    [InlineData("PAYMENT.CAPTURE.PENDING", GatewayPaymentState.Pending)]
    [InlineData("PAYMENT.CAPTURE.DENIED", GatewayPaymentState.Declined)]
    public void Parse_MapsTheEventTypeToAState(string eventType, GatewayPaymentState expected)
    {
        var parsed = PayPalWebhookEventParser.Parse($$$"""{"id":"WH-1","event_type":"{{{eventType}}}","resource":{"id":"CAP-1"}}""");

        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed.State);
        Assert.Equal("CAP-1", parsed.CaptureId);
    }

    /// <summary>A refund and a reversal imply no state: money moved back, and declined would say the payment never happened.</summary>
    /// <param name="eventType">The event type.</param>
    [Theory]
    [InlineData("PAYMENT.CAPTURE.REFUNDED")]
    [InlineData("PAYMENT.CAPTURE.REVERSED")]
    public void Parse_ImpliesNoStateForARefundOrReversal(string eventType)
    {
        var parsed = PayPalWebhookEventParser.Parse($$$"""{"id":"WH-1","event_type":"{{{eventType}}}","resource":{"id":"CAP-1"}}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.State);
        Assert.Equal("CAP-1", parsed.CaptureId);
    }

    /// <summary>An event type the plugin does not act on is still returned, with no state, so the caller can acknowledge it.</summary>
    [Fact]
    public void Parse_ReturnsNoStateForAnUnrelatedEvent()
    {
        var parsed = PayPalWebhookEventParser.Parse("""{"id":"WH-2","event_type":"BILLING.PLAN.CREATED","resource":{}}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.State);
        Assert.Null(parsed.GatewayOrderId);
    }

    /// <summary>The order id is read from the supplementary data of the resource.</summary>
    [Fact]
    public void Parse_ReadsTheOrderId()
    {
        var parsed = PayPalWebhookEventParser.Parse(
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
        Assert.Null(PayPalWebhookEventParser.Parse(body));
    }

    /// <summary>An event with a resource that is not an object still yields the type without throwing.</summary>
    [Fact]
    public void Parse_ToleratesAResourceThatIsNotAnObject()
    {
        var parsed = PayPalWebhookEventParser.Parse("""{"id":"WH-4","event_type":"PAYMENT.CAPTURE.COMPLETED","resource":"x"}""");

        Assert.NotNull(parsed);
        Assert.Null(parsed.CaptureId);
        Assert.Null(parsed.GatewayOrderId);
    }
}
