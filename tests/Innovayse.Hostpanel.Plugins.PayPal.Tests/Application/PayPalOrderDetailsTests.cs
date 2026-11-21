using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>The optional facts the host knows about the payment (payer name, billing country and invoice lines) and how
/// they reach the PayPal order.</summary>
public class PayPalOrderDetailsTests
{
    /// <summary>Opens an order for a payment and returns the JSON body the plugin sent and the request id it
    /// used.</summary>
    /// <param name="instruction">The payment to open.</param>
    /// <returns>The sent body and the <c>PayPal-Request-Id</c> header.</returns>
    private static async Task<(JsonDocument Body, string RequestId)> OpenAsync(PaymentInstruction instruction)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, "/v2/checkout/orders", HttpStatusCode.OK, PayPalSamples.Created());

        await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var request = harness.Handler.Requests.Single(r => r.Path == "/v2/checkout/orders");
        return (JsonDocument.Parse(request.Body), request.Headers["PayPal-Request-Id"]);
    }

    /// <summary>Builds the instruction every test pays, with the optional members the test sets.</summary>
    /// <param name="payerName">The payer's name.</param>
    /// <param name="billingCountry">The billing country.</param>
    /// <param name="lines">The invoice lines.</param>
    /// <returns>The instruction for 10.50 in US dollars.</returns>
    private static PaymentInstruction Instruction(
        string? payerName = null, string? billingCountry = null, IReadOnlyList<PaymentInvoiceLine>? lines = null)
    {
        return new PaymentInstruction("INV-1001", 1050, "https://panel.example.com/pay/return", "Invoice 1001", "en")
        {
            PayerName = payerName,
            BillingCountry = billingCountry,
            Lines = lines,
        };
    }

    /// <summary>The payer's name and country go to the PayPal payment source, the name split into given name and
    /// surname.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsThePayerNameAndCountry()
    {
        var (body, _) = await OpenAsync(Instruction("Anna Maria Petrosyan", "am"));

        using (body)
        {
            var paypal = body.RootElement.GetProperty("payment_source").GetProperty("paypal");
            Assert.Equal("Anna Maria", paypal.GetProperty("name").GetProperty("given_name").GetString());
            Assert.Equal("Petrosyan", paypal.GetProperty("name").GetProperty("surname").GetString());
            Assert.Equal("AM", paypal.GetProperty("address").GetProperty("country_code").GetString());
        }
    }

    /// <summary>A one word name is a surname only.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsASingleWordNameAsTheSurname()
    {
        var (body, _) = await OpenAsync(Instruction("Acme"));

        using (body)
        {
            var name = body.RootElement.GetProperty("payment_source").GetProperty("paypal").GetProperty("name");
            Assert.Equal("Acme", name.GetProperty("surname").GetString());
            Assert.False(name.TryGetProperty("given_name", out _));
        }
    }

    /// <summary>A blank name and a country that is not two letters leave the members out, and the key of an order
    /// without them.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_LeavesOutUnusableNameAndCountry()
    {
        var (body, requestId) = await OpenAsync(Instruction("   ", "ARM"));
        var (plain, plainRequestId) = await OpenAsync(Instruction());

        using (body)
        using (plain)
        {
            var paypal = body.RootElement.GetProperty("payment_source").GetProperty("paypal");
            Assert.False(paypal.TryGetProperty("name", out _));
            Assert.False(paypal.TryGetProperty("address", out _));
            Assert.Equal(plainRequestId, requestId);
        }
    }

    /// <summary>Lines that add up to the amount are sent as items with an item total.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsLinesThatAddUpAsItems()
    {
        PaymentInvoiceLine[] lines = [new("Hosting", 2, 400), new("Domain", 1, 250)];

        var (body, _) = await OpenAsync(Instruction(lines: lines));

        using (body)
        {
            var unit = body.RootElement.GetProperty("purchase_units")[0];
            var items = unit.GetProperty("items");
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal("Hosting", items[0].GetProperty("name").GetString());
            Assert.Equal("2", items[0].GetProperty("quantity").GetString());
            Assert.Equal("4.00", items[0].GetProperty("unit_amount").GetProperty("value").GetString());
            Assert.Equal("USD", items[0].GetProperty("unit_amount").GetProperty("currency_code").GetString());
            Assert.Equal("10.50", unit.GetProperty("amount").GetProperty("value").GetString());
            var itemTotal = unit.GetProperty("amount").GetProperty("breakdown").GetProperty("item_total");
            Assert.Equal("10.50", itemTotal.GetProperty("value").GetString());
        }
    }

    /// <summary>Lines that do not add up to the amount, or have a fractional quantity, send no items and keep the
    /// description.</summary>
    /// <param name="quantity">The quantity of the one line.</param>
    /// <param name="unitAmountMinor">The unit price of the one line.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(1, 1000)]
    [InlineData(1.5, 700)]
    [InlineData(0, 1050)]
    public async Task CreatePaymentAsync_SendsNoItemsForLinesThatDoNotQualify(double quantity, long unitAmountMinor)
    {
        PaymentInvoiceLine[] lines = [new("Hosting", (decimal)quantity, unitAmountMinor)];

        var (body, _) = await OpenAsync(Instruction(lines: lines));

        using (body)
        {
            var unit = body.RootElement.GetProperty("purchase_units")[0];
            Assert.False(unit.TryGetProperty("items", out _));
            Assert.False(unit.GetProperty("amount").TryGetProperty("breakdown", out _));
            Assert.Equal("Invoice 1001", unit.GetProperty("description").GetString());
        }
    }

    /// <summary>An empty list of lines sends no items.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_SendsNoItemsForAnEmptyList()
    {
        var (body, _) = await OpenAsync(Instruction(lines: []));

        using (body)
        {
            Assert.False(body.RootElement.GetProperty("purchase_units")[0].TryGetProperty("items", out _));
        }
    }

    /// <summary>The items change the request id, since PayPal refuses one id used with another body.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_ChangesTheRequestIdWhenTheBodyChanges()
    {
        PaymentInvoiceLine[] lines = [new("Hosting", 1, 1050)];

        var (withItems, itemsId) = await OpenAsync(Instruction(lines: lines));
        var (named, namedId) = await OpenAsync(Instruction("Anna Petrosyan"));
        var (plain, plainId) = await OpenAsync(Instruction());

        using (withItems)
        using (named)
        using (plain)
        {
            Assert.NotEqual(plainId, itemsId);
            Assert.NotEqual(plainId, namedId);
            Assert.NotEqual(itemsId, namedId);
        }
    }
}
