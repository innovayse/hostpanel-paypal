using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Registering a payment: the order request PayPal receives and the redirect the host gets back.</summary>
public class PayPalCreatePaymentTests
{
    /// <summary>The instruction every test pays.</summary>
    private static readonly PaymentInstruction Instruction =
        new("INV-1001", 1050, "https://panel.example.com/pay/return", "Invoice 1001", "ru");

    /// <summary>The order request carries the amount, the order number and the return address, and the headers PayPal needs.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheOrderPayPalExpects()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        var request = harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders");
        Assert.Equal("api-m.sandbox.paypal.com", request.Host);
        Assert.Equal("Bearer tok-1", request.Headers["Authorization"]);
        Assert.Matches("^hostpanel-order-[0-9a-f]{64}$", request.Headers["PayPal-Request-Id"]);

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal("CAPTURE", root.GetProperty("intent").GetString());
        var unit = root.GetProperty("purchase_units")[0];
        Assert.Equal("INV-1001", unit.GetProperty("invoice_id").GetString());
        Assert.Equal("INV-1001", unit.GetProperty("custom_id").GetString());
        Assert.Equal("Invoice 1001", unit.GetProperty("description").GetString());
        Assert.Equal("USD", unit.GetProperty("amount").GetProperty("currency_code").GetString());
        Assert.Equal("10.50", unit.GetProperty("amount").GetProperty("value").GetString());
        var experience = root.GetProperty("payment_source").GetProperty("paypal").GetProperty("experience_context");
        Assert.Equal("https://panel.example.com/pay/return", experience.GetProperty("return_url").GetString());
        Assert.Equal("https://panel.example.com/pay/return", experience.GetProperty("cancel_url").GetString());
        Assert.Equal("ru-RU", experience.GetProperty("locale").GetString());
        Assert.Equal("PAY_NOW", experience.GetProperty("user_action").GetString());
    }

    /// <summary>The session holds PayPal's order id and the payer-action page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ReturnsTheOrderIdAndRedirect()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        var session = await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(PayPalSamples.OrderId, session.GatewayOrderId);
        Assert.Equal("https://www.sandbox.paypal.com/checkoutnow?token=" + PayPalSamples.OrderId, session.RedirectUrl);
    }

    /// <summary>An older answer that names the page <c>approve</c> works the same.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_FallsBackToTheApproveLink()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created("approve"));

        var session = await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Contains("checkoutnow", session.RedirectUrl, StringComparison.Ordinal);
    }

    /// <summary>A redirect to an address that is not PayPal's is never handed to the host.</summary>
    /// <param name="href">The address the answer names.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example.com/checkoutnow")]
    [InlineData("http://www.paypal.com/checkoutnow")]
    [InlineData("https://paypal.com.evil.example/checkoutnow")]
    public async Task CreatePaymentAsync_RefusesARedirectOutsidePayPal(string href)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created(href: href));

        await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));
    }

    /// <summary>An answer with no approval link cannot start a payment.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_FailsWhenThereIsNoApprovalLink()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Order("CREATED"));

        await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));
    }

    /// <summary>A language PayPal has no locale for, and a missing brand name, leave those fields out instead of sending guesses.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_OmitsLocaleAndBrandWhenUnknown()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(Instruction with { Language = "hy" }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders").Body);
        var experience = body.RootElement.GetProperty("payment_source").GetProperty("paypal").GetProperty("experience_context");
        Assert.False(experience.TryGetProperty("locale", out _));
        Assert.False(experience.TryGetProperty("brand_name", out _));
    }

    /// <summary>A configured brand name is sent to the checkout page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsTheBrandName()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.BrandName] = "Example Hosting" });
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders").Body);
        var experience = body.RootElement.GetProperty("payment_source").GetProperty("paypal").GetProperty("experience_context");
        Assert.Equal("Example Hosting", experience.GetProperty("brand_name").GetString());
    }

    /// <summary>A refusal by PayPal surfaces as the plugin's own exception carrying the error name and debug id, never PayPal's message.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ReportsAPayPalRefusalWithoutItsMessage()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("DUPLICATE_INVOICE_ID", "dbg-77"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Equal(422, ex.HttpStatus);
        Assert.Equal("DUPLICATE_INVOICE_ID", ex.ErrorName);
        Assert.Equal("dbg-77", ex.DebugId);
        Assert.DoesNotContain("SECRET-DETAIL", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The same order number always carries the same idempotency key, so a retry cannot create a second order.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_UsesAStableIdempotencyKey()
    {
        var first = new GatewayHarness();
        first.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());
        var second = new GatewayHarness();
        second.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await first.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);
        await second.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        Assert.Equal(
            first.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders").Headers["PayPal-Request-Id"],
            second.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders").Headers["PayPal-Request-Id"]);
    }

    /// <summary>A changed amount, currency or return address is a different request, so it never gets the earlier order back.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_UsesANewKeyWhenTheRequestChanges()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction with { AmountMinor = 2000 }, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction with { ReturnUrl = "https://panel.example.com/other" }, CancellationToken.None);

        var keys = harness.Handler.Requests.Where(r => r.Path == "/v2/checkout/orders").Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(3, keys.Distinct().Count());
    }

    /// <summary>Two long order numbers that differ only at the end do not share a key, which a cut key would give them.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_DoesNotCollideOnLongOrderNumbers()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());
        var prefix = new string('A', 150);

        await harness.Gateway.CreatePaymentAsync(Instruction with { OrderNumber = prefix + "1" }, CancellationToken.None);
        await harness.Gateway.CreatePaymentAsync(Instruction with { OrderNumber = prefix + "2" }, CancellationToken.None);

        var keys = harness.Handler.Requests.Where(r => r.Path == "/v2/checkout/orders").Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(2, keys.Distinct().Count());
        Assert.All(keys, key => Assert.True(key.Length <= 108));
    }

    /// <summary>An order number longer than PayPal's custom id limit is cut instead of making PayPal refuse the order.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_CutsTheCustomIdToPayPalsLimit()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(Instruction with { OrderNumber = new string('B', 400) }, CancellationToken.None);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders").Body);
        var unit = body.RootElement.GetProperty("purchase_units")[0];
        Assert.Equal(255, unit.GetProperty("custom_id").GetString()!.Length);
        Assert.Equal(127, unit.GetProperty("invoice_id").GetString()!.Length);
    }

    /// <summary>A return address that is not an absolute https address is refused before anything is sent.</summary>
    /// <param name="returnUrl">The return address the host passes.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("http://panel.example.com/pay/return")]
    [InlineData("/pay/return")]
    [InlineData("panel.example.com/pay/return")]
    [InlineData("javascript:alert(1)")]
    public async Task CreatePaymentAsync_RefusesAReturnAddressThatIsNotHttps(string returnUrl)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction with { ReturnUrl = returnUrl }, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An amount the configured currency cannot carry is refused before anything is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_RefusesAnAmountThatWouldBeRounded()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Currency] = "HUF" });

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }
}
