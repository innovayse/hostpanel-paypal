using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>Saving a PayPal account in PayPal's vault and charging it later without the payer.</summary>
public class PayPalStoredCredentialsTests
{
    /// <summary>The address the payer comes back to after approving.</summary>
    private const string ReturnUrl = "https://panel.example.com/methods/return";

    /// <summary>The vault customer id of the sample client.</summary>
    private static readonly string Customer = PayPalSamples.CustomerId;

    /// <summary>Gets the gateway as the stored credential contract.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The gateway.</returns>
    private static IStoredCredentialPlugin Stored(GatewayHarness harness)
    {
        return harness.Gateway;
    }

    /// <summary>Builds the charge of the sample account.</summary>
    /// <param name="customer">The customer reference.</param>
    /// <param name="currency">The numeric currency code.</param>
    /// <param name="key">The host's idempotency key.</param>
    /// <returns>The instruction.</returns>
    private static StoredChargeInstruction Charge(string? customer = null, string currency = "840", string key = "attempt-1")
    {
        return new StoredChargeInstruction(customer ?? Customer, PayPalSamples.PaymentTokenId, 1050, currency, "INV-9", key, ReturnUrl);
    }

    /// <summary>The same client reference always gives the same vault customer, and two clients never share one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task EnsureCustomerAsync_IsStableForOneClientAndDistinctPerClient()
    {
        var gateway = Stored(new GatewayHarness());

        var first = await gateway.EnsureCustomerAsync(new CredentialCustomerContext("client-1", "a@example.test", "A"), CancellationToken.None);
        var again = await gateway.EnsureCustomerAsync(new CredentialCustomerContext("client-1", null, null), CancellationToken.None);
        var other = await gateway.EnsureCustomerAsync(new CredentialCustomerContext("client-2", null, null), CancellationToken.None);

        Assert.Equal(first.CustomerRef, again.CustomerRef);
        Assert.NotEqual(first.CustomerRef, other.CustomerRef);
        Assert.Equal(Customer, first.CustomerRef);
        Assert.True(PayPalVaultCustomerIds.IsValid(first.CustomerRef));
    }

    /// <summary>A session is a setup token for the customer with the return address, and the payer is sent to PayPal's page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task BeginSaveMethodAsync_OpensASetupTokenAndRedirectsThePayer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.SetupTokensPath, HttpStatusCode.Created, PayPalSamples.SetupToken());

        var session = await Stored(harness).BeginSaveMethodAsync(new SaveMethodContext(Customer, ReturnUrl), CancellationToken.None);

        Assert.Equal(PayPalSamples.SetupTokenId, session.SessionId);
        Assert.Equal(SaveMethodMode.Redirect, session.Mode);
        Assert.Null(session.ClientToken);
        Assert.StartsWith("https://www.sandbox.paypal.com/", session.RedirectUrl, StringComparison.Ordinal);
        var request = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.SetupTokensPath);
        Assert.Matches("^hostpanel-vault-setup-[0-9a-f]{32}$", request.Headers["PayPal-Request-Id"]);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(Customer, body.RootElement.GetProperty("customer").GetProperty("id").GetString());
        var paypal = body.RootElement.GetProperty("payment_source").GetProperty("paypal");
        Assert.Equal("MERCHANT", paypal.GetProperty("usage_type").GetString());
        Assert.Equal(ReturnUrl, paypal.GetProperty("experience_context").GetProperty("return_url").GetString());
        Assert.Equal(ReturnUrl, paypal.GetProperty("experience_context").GetProperty("cancel_url").GetString());
    }

    /// <summary>A page that is not PayPal's is never handed to the host, so the payer is never sent to a foreign address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task BeginSaveMethodAsync_RefusesAPageThatIsNotPayPals()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.SetupTokensPath, HttpStatusCode.Created, PayPalSamples.SetupToken(href: "https://evil.example.com/approve"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Stored(harness).BeginSaveMethodAsync(new SaveMethodContext(Customer, ReturnUrl), CancellationToken.None));
    }

    /// <summary>A return address that is not https, and a customer reference this plugin did not make, are refused before PayPal is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task BeginSaveMethodAsync_RefusesAnInsecureReturnAddressAndAForeignCustomer()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(
            () => Stored(harness).BeginSaveMethodAsync(new SaveMethodContext(Customer, "http://panel.example.com/return"), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Stored(harness).BeginSaveMethodAsync(new SaveMethodContext("../other?x=1", ReturnUrl), CancellationToken.None));

        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == PayPalSamples.SetupTokensPath);
    }

    /// <summary>An approved setup token becomes a payment token, once, and the saved account is a wallet that does not expire.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_ExchangesAnApprovedSetupToken()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.SetupTokenPath, HttpStatusCode.OK, PayPalSamples.SetupToken("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.PaymentTokensPath, HttpStatusCode.Created, PayPalSamples.PaymentToken());

        var result = await Stored(harness).CompleteSaveMethodAsync(PayPalSamples.SetupTokenId, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(PayPalSamples.PaymentTokenId, result.Method!.MethodRef);
        Assert.Equal(SavedMethodKind.Wallet, result.Method.Kind);
        Assert.False(result.Method.HasExpiry);
        Assert.Null(result.Method.Last4);
        var request = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.PaymentTokensPath);
        Assert.Matches("^hostpanel-vault-token-[0-9a-f]{64}$", request.Headers["PayPal-Request-Id"]);
        using var body = JsonDocument.Parse(request.Body);
        var token = body.RootElement.GetProperty("payment_source").GetProperty("token");
        Assert.Equal(PayPalSamples.SetupTokenId, token.GetProperty("id").GetString());
        Assert.Equal("SETUP_TOKEN", token.GetProperty("type").GetString());
    }

    /// <summary>A session finished twice answers the same account and stores nothing twice.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CompleteSaveMethodAsync_IsIdempotentPerSession()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.SetupTokenPath, HttpStatusCode.OK, PayPalSamples.SetupToken("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.PaymentTokensPath, HttpStatusCode.Created, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());

        var first = await Stored(harness).CompleteSaveMethodAsync(PayPalSamples.SetupTokenId, CancellationToken.None);
        var second = await Stored(harness).CompleteSaveMethodAsync(PayPalSamples.SetupTokenId, CancellationToken.None);

        Assert.Equal(first.Method, second.Method);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, PayPalSamples.PaymentTokensPath));
    }

    /// <summary>A session the payer abandoned, or PayPal no longer knows, saves nothing and does not throw.</summary>
    /// <param name="status">The status of the setup token; <see langword="null"/> for one PayPal does not know.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PAYER_ACTION_REQUIRED")]
    [InlineData("CREATED")]
    [InlineData(null)]
    public async Task CompleteSaveMethodAsync_SavesNothingForASessionNeverApproved(string? status)
    {
        var harness = new GatewayHarness();
        if (status is null)
        {
            harness.Handler.Reply(
                HttpMethod.Get, PayPalSamples.SetupTokenPath, HttpStatusCode.NotFound, PayPalSamples.Error("RESOURCE_NOT_FOUND"));
        }
        else
        {
            harness.Handler.Reply(HttpMethod.Get, PayPalSamples.SetupTokenPath, HttpStatusCode.OK, PayPalSamples.SetupToken(status));
        }

        var result = await Stored(harness).CompleteSaveMethodAsync(PayPalSamples.SetupTokenId, CancellationToken.None);

        Assert.False(result.Saved);
        Assert.Null(result.Method);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.PaymentTokensPath));
    }

    /// <summary>The saved accounts are read for the customer across every page, only PayPal accounts are listed, and the first is the default until the host chooses.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ListMethodsAsync_ReadsEveryPageAndKeepsOnlyPayPalAccounts()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            PayPalSamples.PaymentTokensPath,
            HttpStatusCode.OK,
            PayPalSamples.PaymentTokenPage(2, PayPalSamples.PaymentToken("tok-a"), PayPalSamples.PaymentToken("tok-card", source: "card")));
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.PaymentTokensPath, HttpStatusCode.OK, PayPalSamples.PaymentTokenPage(2, PayPalSamples.PaymentToken("tok-b")));

        var methods = await Stored(harness).ListMethodsAsync(Customer, CancellationToken.None);

        Assert.Equal(new[] { "tok-a", "tok-b" }, methods.Select(m => m.MethodRef).ToArray());
        Assert.Equal(new[] { true, false }, methods.Select(m => m.IsDefault).ToArray());
        var queries = harness.Handler.Requests.Where(r => r.Path == PayPalSamples.PaymentTokensPath).Select(r => r.Query).ToArray();
        Assert.Equal(2, queries.Length);
        Assert.Contains("customer_id=" + Customer, queries[0], StringComparison.Ordinal);
        Assert.Contains("page=1", queries[0], StringComparison.Ordinal);
        Assert.Contains("page=2", queries[1], StringComparison.Ordinal);
    }

    /// <summary>The default is the account the host chose, kept in the plugin store, and only an account of the customer can be chosen.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task SetDefaultMethodAsync_MakesTheChosenAccountTheDefault()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            PayPalSamples.PaymentTokensPath,
            HttpStatusCode.OK,
            PayPalSamples.PaymentTokenPage(1, PayPalSamples.PaymentToken("tok-a"), PayPalSamples.PaymentToken("tok-b")));

        await Stored(harness).SetDefaultMethodAsync(Customer, "tok-b", CancellationToken.None);
        var methods = await Stored(harness).ListMethodsAsync(Customer, CancellationToken.None);
        var foreign = Assert.ThrowsAsync<InvalidOperationException>(
            () => Stored(harness).SetDefaultMethodAsync(Customer, "tok-other", CancellationToken.None));

        Assert.Equal(new[] { false, true }, methods.Select(m => m.IsDefault).ToArray());
        await foreign;
    }

    /// <summary>A saved account is deleted at PayPal when it is the customer's, and an account PayPal no longer knows is already gone.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_DeletesTheCustomersAccountAtPayPal()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Delete, PayPalSamples.PaymentTokenPath, HttpStatusCode.NoContent, string.Empty);

        await Stored(harness).RemoveMethodAsync(Customer, PayPalSamples.PaymentTokenId, CancellationToken.None);

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Delete, PayPalSamples.PaymentTokenPath));
    }

    /// <summary>An account of another customer is never deleted.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_RefusesAnAccountOfAnotherCustomer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken(customerId: "someone-else"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Stored(harness).RemoveMethodAsync(Customer, PayPalSamples.PaymentTokenId, CancellationToken.None));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, PayPalSamples.PaymentTokenPath));
    }

    /// <summary>A token PayPal does not know needs no deletion.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RemoveMethodAsync_IsDoneWhenPayPalDoesNotKnowTheAccount()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.NotFound, PayPalSamples.Error("RESOURCE_NOT_FOUND"));

        await Stored(harness).RemoveMethodAsync(Customer, PayPalSamples.PaymentTokenId, CancellationToken.None);

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Delete, PayPalSamples.PaymentTokenPath));
    }

    /// <summary>A charge names the saved account, captures at once, uses the host's key as a stable request id and reports what PayPal took.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_CapturesAtOnceAndReportsTheAmountTaken()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.Created, PayPalSamples.Captured());

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
        Assert.Equal(PayPalSamples.CaptureId, result.TransactionId);
        Assert.Equal(1050L, result.AmountMinor);
        Assert.Equal("840", result.Currency);
        var request = harness.Handler.Requests.Single(r => r.Path == PayPalSamples.OrdersPath);
        Assert.Matches("^hostpanel-vault-charge-[0-9a-f]{64}$", request.Headers["PayPal-Request-Id"]);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("CAPTURE", body.RootElement.GetProperty("intent").GetString());
        Assert.Equal(PayPalSamples.PaymentTokenId, body.RootElement.GetProperty("payment_source").GetProperty("paypal").GetProperty("vault_id").GetString());
        var unit = body.RootElement.GetProperty("purchase_units")[0];
        Assert.Equal("INV-9", unit.GetProperty("invoice_id").GetString());
        Assert.Equal("10.50", unit.GetProperty("amount").GetProperty("value").GetString());
    }

    /// <summary>The same key is the same PayPal request id, so a retry returns the first order; another key is another request.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_UsesTheHostKeyAsTheRequestId()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.Created, PayPalSamples.Captured());

        await Stored(harness).ChargeAsync(Charge(key: "attempt-1"), CancellationToken.None);
        await Stored(harness).ChargeAsync(Charge(key: "attempt-1"), CancellationToken.None);
        await Stored(harness).ChargeAsync(Charge(key: "attempt-2"), CancellationToken.None);

        var ids = harness.Handler.Requests.Where(r => r.Path == PayPalSamples.OrdersPath).Select(r => r.Headers["PayPal-Request-Id"]).ToArray();
        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[2]);
    }

    /// <summary>An account that PayPal says belongs to another customer is never charged.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_DeclinesAnAccountOfAnotherCustomer()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken(customerId: "someone-else"));

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, PayPalSamples.OrdersPath));
    }

    /// <summary>A currency other than the configured one is declined before PayPal is called.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_DeclinesACurrencyThePluginDoesNotChargeIn()
    {
        var harness = new GatewayHarness();

        var result = await Stored(harness).ChargeAsync(Charge(currency: "978"), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == PayPalSamples.OrdersPath);
    }

    /// <summary>A charge PayPal refuses (HTTP 422) is a declined outcome, never an exception.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_ReportsARefusalAsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.UnprocessableEntity, PayPalSamples.Error("INSTRUMENT_DECLINED"));

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Declined, result.Outcome);
        Assert.DoesNotContain(harness.Log.Messages, m => m.Contains("SECRET-DETAIL", StringComparison.Ordinal));
    }

    /// <summary>A PayPal outage leaves the outcome unknown, so the charge raises and the host retries with the same key.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_RaisesWhenPayPalFailsInAnUnknownWay()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVER_ERROR"));

        await Assert.ThrowsAsync<global::Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions.PayPalApiException>(() => Stored(harness).ChargeAsync(Charge(), CancellationToken.None));
    }

    /// <summary>A charge PayPal asks the payer to confirm needs the payer: the outcome carries the PayPal page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_AsksThePayerToConfirmWhenPayPalRequiresIt()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.OK, PayPalSamples.Created());

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.ActionRequired, result.Outcome);
        Assert.StartsWith("https://www.sandbox.paypal.com/", result.ActionUrl, StringComparison.Ordinal);
    }

    /// <summary>A charge PayPal holds is pending, never paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_IsPendingWhileTheCaptureIsHeld()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(
            HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.Created, PayPalSamples.Captured("PENDING", pendingReason: "ECHECK"));

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Pending, result.Outcome);
        Assert.Null(result.TransactionId);
    }

    /// <summary>A key that charged is found again from the order the plugin remembered, and its settled outcome is reported.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_FindsAChargeByItsKey()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.OK, PayPalSamples.Created());
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("APPROVED"));
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.CapturePath, HttpStatusCode.Created, PayPalSamples.Captured());
        await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        var lookup = await Stored(harness).FindChargeAsync(Customer, "attempt-1", CancellationToken.None);

        Assert.True(lookup.Found);
        Assert.Equal(StoredChargeOutcome.Succeeded, lookup.Outcome);
        Assert.Equal(PayPalSamples.CaptureId, lookup.TransactionId);
        Assert.Equal(1050L, lookup.AmountMinor);
        Assert.Equal("840", lookup.Currency);
    }

    /// <summary>A key nothing was charged under is not found, and another customer cannot find a charge of this one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task FindChargeAsync_DoesNotFindAKeyThatNeverCharged()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.Created, PayPalSamples.Captured());
        await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        var unknownKey = await Stored(harness).FindChargeAsync(Customer, "attempt-never", CancellationToken.None);
        var otherCustomer = await Stored(harness).FindChargeAsync(PayPalVaultCustomerIds.For("client-2"), "attempt-1", CancellationToken.None);

        Assert.False(unknownKey.Found);
        Assert.Null(unknownKey.Outcome);
        Assert.False(otherCustomer.Found);
    }

    /// <summary>A full plugin store never fails a charge that already moved the money.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChargeAsync_StillSucceedsWhenThePluginStoreIsFull()
    {
        var harness = new GatewayHarness();
        harness.Store.QuotaFull = true;
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.PaymentTokenPath, HttpStatusCode.OK, PayPalSamples.PaymentToken());
        harness.Handler.Reply(HttpMethod.Post, PayPalSamples.OrdersPath, HttpStatusCode.Created, PayPalSamples.Captured());

        var result = await Stored(harness).ChargeAsync(Charge(), CancellationToken.None);

        Assert.Equal(StoredChargeOutcome.Succeeded, result.Outcome);
    }
}
