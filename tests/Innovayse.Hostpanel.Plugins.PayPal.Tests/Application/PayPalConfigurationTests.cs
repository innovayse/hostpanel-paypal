using System.Net;
using Innovayse.Hostpanel.Plugins.PayPal.Application;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>How the settings of the plugin choose the environment, the currency and what is required.</summary>
public class PayPalConfigurationTests
{
    /// <summary>Sandbox mode calls the sandbox host, live mode the live host.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <param name="host">The host the plugin must call.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("sandbox", "api-m.sandbox.paypal.com")]
    [InlineData("live", "api-m.paypal.com")]
    [InlineData("LIVE", "api-m.paypal.com")]
    public async Task Mode_ChoosesTheEnvironment(string? mode, string host)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Mode] = mode });
        harness.Handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("CREATED"));

        await harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.All(harness.Handler.Requests, r => Assert.Equal(host, r.Host));
    }

    /// <summary>A mode that is blank, or neither sandbox nor live, is refused instead of guessed, so live money is never reached by a typo and a blank setting never quietly means the test environment.</summary>
    /// <param name="mode">The mode setting.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("production")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Mode_RefusesABlankOrUnknownValue(string? mode)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Mode] = mode });

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The credentials are required before anything is sent.</summary>
    /// <param name="key">The setting to remove.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(PayPalConfigKeys.ClientId)]
    [InlineData(PayPalConfigKeys.ClientSecret)]
    public async Task Credentials_AreRequired(string key)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [key] = null });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.GetStatusAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Contains(key, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The currency setting decides the numeric code the host compares invoices against.</summary>
    /// <param name="alpha">The currency setting.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData("USD", "840")]
    [InlineData("eur", "978")]
    [InlineData(null, "840")]
    public void CurrencyCode_FollowsTheSetting(string? alpha, string numeric)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Currency] = alpha });

        Assert.Equal(numeric, harness.Gateway.CurrencyCode);
    }

    /// <summary>The plugin charges only in its own currency; an invoice in another one is not offered PayPal.</summary>
    [Fact]
    public void AcceptsCurrency_IsTrueOnlyForTheConfiguredCurrency()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Currency] = "EUR" });
        global::Hostpanel.Sdk.Plugins.Payment.IPaymentPlugin plugin = harness.Gateway;

        Assert.True(plugin.AcceptsCurrency("978"));
        Assert.False(plugin.AcceptsCurrency("840"));
    }

    /// <summary>A currency PayPal does not settle in is refused when the plugin is used.</summary>
    [Fact]
    public void CurrencyCode_RefusesAnUnsupportedCurrency()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.Currency] = "AMD" });

        Assert.Throws<InvalidOperationException>(() => harness.Gateway.CurrencyCode);
    }

    /// <summary>The plugin id matches the manifest id, which is also the middle segment of every setting key.</summary>
    [Fact]
    public void PluginId_IsPaypal()
    {
        Assert.Equal("paypal", PayPalPaymentGateway.PluginId);
    }
}
