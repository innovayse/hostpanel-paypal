using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;

/// <summary>The PayPal REST endpoints this plugin calls, from the Orders v2, Payments v2 and Webhooks documentation.</summary>
internal static class PayPalEndpoints
{
    /// <summary>The host of the sandbox environment.</summary>
    public const string SandboxBaseAddress = "https://api-m.sandbox.paypal.com";

    /// <summary>The host of the live environment.</summary>
    public const string LiveBaseAddress = "https://api-m.paypal.com";

    /// <summary>OAuth 2.0 token endpoint (client credentials grant).</summary>
    public const string Token = "/v1/oauth2/token";

    /// <summary>Create-order endpoint.</summary>
    public const string Orders = "/v2/checkout/orders";

    /// <summary>Webhook signature verification endpoint.</summary>
    public const string VerifyWebhookSignature = "/v1/notifications/verify-webhook-signature";

    /// <summary>Gets the host of an environment.</summary>
    /// <param name="mode">The environment.</param>
    /// <returns>The base address, without a trailing slash.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string BaseAddress(PayPalMode mode)
    {
        return mode switch
        {
            PayPalMode.Sandbox => SandboxBaseAddress,
            PayPalMode.Live => LiveBaseAddress,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown PayPal mode."),
        };
    }

    /// <summary>Gets the path of one order.</summary>
    /// <param name="orderId">The PayPal order id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Order(string orderId)
    {
        return $"{Orders}/{Uri.EscapeDataString(orderId)}";
    }

    /// <summary>Gets the path that captures an approved order.</summary>
    /// <param name="orderId">The PayPal order id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string CaptureOrder(string orderId)
    {
        return $"{Order(orderId)}/capture";
    }

    /// <summary>Gets the path of one capture.</summary>
    /// <param name="captureId">The PayPal capture id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Capture(string captureId)
    {
        return $"/v2/payments/captures/{Uri.EscapeDataString(captureId)}";
    }

    /// <summary>Gets the path that refunds a capture.</summary>
    /// <param name="captureId">The PayPal capture id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string RefundCapture(string captureId)
    {
        return $"{Capture(captureId)}/refund";
    }
}
