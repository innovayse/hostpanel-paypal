using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Application;

/// <summary>The admin's Test connection: an access token is asked for with the saved credentials and the answer is a fixed sentence.</summary>
public class PayPalConnectionStatusTests
{
    /// <summary>The path of the OAuth token call.</summary>
    private const string TokenPath = "/v1/oauth2/token";

    /// <summary>Runs the check on a gateway.</summary>
    /// <param name="harness">The gateway under test.</param>
    /// <returns>The report.</returns>
    private static Task<PluginStatusReport> CheckAsync(GatewayHarness harness)
    {
        return ((IPluginStatus)harness.Gateway).GetStatusAsync(CancellationToken.None);
    }

    /// <summary>Credentials PayPal accepts, with a webhook id saved, are healthy.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForAcceptedCredentials_IsHealthy()
    {
        var harness = new GatewayHarness();

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, TokenPath));
    }

    /// <summary>The check asks PayPal for a new token even when one is cached, otherwise it would prove nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AsksForAFreshTokenEachTime()
    {
        var harness = new GatewayHarness();

        await CheckAsync(harness);
        await CheckAsync(harness);

        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, TokenPath));
    }

    /// <summary>Without a webhook id the plugin works but cannot verify events, which is worth a warning.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WithoutAWebhookId_IsDegraded()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [PayPalConfigKeys.WebhookId] = null });

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Degraded, report.Health);
        Assert.Contains("webhook_id", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>Credentials PayPal refuses make the plugin unavailable, and the report repeats neither PayPal's text nor a secret.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ForRefusedCredentials_IsUnavailableWithoutLeakingAnything()
    {
        var harness = new GatewayHarness();
        harness.Handler.ReplaceReplies(HttpMethod.Post, TokenPath, HttpStatusCode.Unauthorized, PayPalSamples.Error("invalid_client"));

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.DoesNotContain(GatewayHarness.ClientSecret, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-DETAIL-THAT-MUST-NOT-LEAK", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>A PayPal outage makes the plugin unavailable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WhenPayPalFails_IsUnavailable()
    {
        var harness = new GatewayHarness();
        harness.Handler.ReplaceReplies(HttpMethod.Post, TokenPath, HttpStatusCode.InternalServerError, PayPalSamples.Error("INTERNAL_SERVER_ERROR"));

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
    }

    /// <summary>A missing credential, or a blank mode, is reported without any call to PayPal.</summary>
    /// <param name="key">The setting to remove.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("client_id")]
    [InlineData("client_secret")]
    [InlineData("mode")]
    public async Task GetStatusAsync_ForAMissingSetting_IsUnavailableWithoutACall(string key)
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [key] = null });

        var report = await CheckAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Empty(harness.Handler.Requests);
    }
}
