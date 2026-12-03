using System.Net;
using Innovayse.Hostpanel.Plugins.PayPal.Application;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A gateway wired to the fake PayPal with sandbox settings, ready for one test.</summary>
internal sealed class GatewayHarness
{
    /// <summary>The client id every harness is configured with.</summary>
    public const string ClientId = "test-client-id";

    /// <summary>The client secret every harness is configured with; tests assert it never leaks.</summary>
    public const string ClientSecret = "test-client-secret-VALUE";

    /// <summary>The webhook id every harness is configured with.</summary>
    public const string WebhookId = "WH-TEST-1";

    /// <summary>Initializes the harness.</summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(PayPalConfigKeys.ClientId)] = ClientId,
            [Key(PayPalConfigKeys.ClientSecret)] = ClientSecret,
            [Key(PayPalConfigKeys.Mode)] = "sandbox",
            [Key(PayPalConfigKeys.Currency)] = "USD",
            [Key(PayPalConfigKeys.WebhookId)] = WebhookId,
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        Handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Gateway = new PayPalPaymentGateway(configuration, Log, new HttpClient(Handler), Store);
    }

    /// <summary>Gets the plugin-wide store the gateway keeps its markers in.</summary>
    public FakePluginStore Store { get; } = new();

    /// <summary>Gets the logger the gateway writes to; it keeps every line.</summary>
    public RecordingLogger Log { get; } = new();

    /// <summary>Gets the fake PayPal the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the gateway under test.</summary>
    public PayPalPaymentGateway Gateway { get; }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{PayPalPaymentGateway.PluginId}:{name}";
    }
}
