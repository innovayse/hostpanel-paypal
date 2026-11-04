namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class PayPalConfigKeys
{
    /// <summary>The client id of the PayPal REST app.</summary>
    public const string ClientId = "client_id";

    /// <summary>The secret of the PayPal REST app; stored encrypted by the host.</summary>
    public const string ClientSecret = "client_secret";

    /// <summary>The environment, <c>sandbox</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in.</summary>
    public const string Currency = "currency";

    /// <summary>The id of the webhook registered with PayPal, needed to verify a delivery.</summary>
    public const string WebhookId = "webhook_id";

    /// <summary>The brand name shown on the PayPal checkout page.</summary>
    public const string BrandName = "brand_name";
}
