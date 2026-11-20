using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>The payer's e-mail address the host knows is handed to PayPal, so the payer does not type it again.</summary>
public class PayPalPayerEmailTests
{
    /// <summary>Opens an order for a payment and returns the JSON body the plugin sent and the request id it used.</summary>
    /// <param name="payerEmail">The payer's e-mail address, or <see langword="null"/>.</param>
    /// <returns>The sent body and the <c>PayPal-Request-Id</c> header.</returns>
    private static async Task<(JsonDocument Body, string RequestId)> OpenAsync(string? payerEmail)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());
        var instruction = new PaymentInstruction("INV-1001", 1050, "https://panel.example.com/pay/return", "Invoice 1001", "en", PayerEmail: payerEmail);

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var request = harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders");
        return (JsonDocument.Parse(request.Body), request.Headers["PayPal-Request-Id"]);
    }

    /// <summary>The address goes to the PayPal payment source as its e-mail address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsThePayerEmailInThePayPalPaymentSource()
    {
        var (body, _) = await OpenAsync("  payer@example.com ");

        using (body)
        {
            var paypal = body.RootElement.GetProperty("payment_source").GetProperty("paypal");
            Assert.Equal("payer@example.com", paypal.GetProperty("email_address").GetString());
            Assert.True(paypal.TryGetProperty("experience_context", out _));
        }
    }

    /// <summary>With no address, or one that cannot be an address, the order carries no e-mail member.</summary>
    /// <param name="payerEmail">The address the host sent.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("no-at-sign.example.com")]
    public async Task CreatePaymentAsync_WithNoUsableAddress_SendsNoEmail(string? payerEmail)
    {
        var (body, _) = await OpenAsync(payerEmail);

        using (body)
        {
            Assert.False(body.RootElement.GetProperty("payment_source").GetProperty("paypal").TryGetProperty("email_address", out _));
        }
    }

    /// <summary>An address longer than PayPal takes is dropped, since cutting it would leave a different address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_DropsAnAddressBeyondTheLimit()
    {
        var (body, _) = await OpenAsync(new string('a', 300) + "@example.com");

        using (body)
        {
            Assert.False(body.RootElement.GetProperty("payment_source").GetProperty("paypal").TryGetProperty("email_address", out _));
        }
    }

    /// <summary>A changed address is a new request id, because PayPal refuses one id used with another body; no address keeps the id it always had.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_AChangedAddressUsesAnotherRequestId()
    {
        var (plainBody, plain) = await OpenAsync(null);
        var (firstBody, first) = await OpenAsync("a@example.com");
        var (secondBody, second) = await OpenAsync("b@example.com");
        var (againBody, again) = await OpenAsync("a@example.com");
        plainBody.Dispose();
        firstBody.Dispose();
        secondBody.Dispose();
        againBody.Dispose();

        Assert.Equal(3, new[] { plain, first, second }.Distinct().Count());
        Assert.Equal(first, again);
    }
}
