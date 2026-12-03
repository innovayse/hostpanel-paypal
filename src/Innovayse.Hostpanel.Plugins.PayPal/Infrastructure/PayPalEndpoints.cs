using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;

/// <summary>The PayPal REST endpoints this plugin calls, from the Orders v2, Payments v2, Vault v3, Customer Disputes and Webhooks documentation.</summary>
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

    /// <summary>Vault v3 setup token endpoint: the session in which a payer approves saving a PayPal account.</summary>
    public const string SetupTokens = "/v3/vault/setup-tokens";

    /// <summary>Vault v3 payment token endpoint: the saved PayPal accounts.</summary>
    public const string PaymentTokens = "/v3/vault/payment-tokens";

    /// <summary>How many tokens one page of a customer's tokens holds; PayPal allows at most this many.</summary>
    public const int PaymentTokenPageSize = 5;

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

    /// <summary>Gets the path of one setup token.</summary>
    /// <param name="setupTokenId">The setup token id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string SetupToken(string setupTokenId)
    {
        return $"{SetupTokens}/{Uri.EscapeDataString(setupTokenId)}";
    }

    /// <summary>Gets the path of one payment token.</summary>
    /// <param name="paymentTokenId">The payment token id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string PaymentToken(string paymentTokenId)
    {
        return $"{PaymentTokens}/{Uri.EscapeDataString(paymentTokenId)}";
    }

    /// <summary>Gets the path and query that list one page of a customer's payment tokens.</summary>
    /// <param name="customerId">The vault customer id; escaped so it can never change the query.</param>
    /// <param name="page">The page number, from 1.</param>
    /// <returns>The path with its query.</returns>
    public static string PaymentTokensOf(string customerId, int page)
    {
        return $"{PaymentTokens}?customer_id={Uri.EscapeDataString(customerId)}&page_size={PaymentTokenPageSize}&page={page}";
    }

    /// <summary>Gets the path and query that list the disputes about one transaction.</summary>
    /// <param name="captureId">The capture id; escaped so it can never change the query.</param>
    /// <returns>The path with its query.</returns>
    public static string DisputesAbout(string captureId)
    {
        return $"/v1/customer/disputes?disputed_transaction_id={Uri.EscapeDataString(captureId)}";
    }

    /// <summary>Gets the path of one dispute.</summary>
    /// <param name="disputeId">The dispute id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Dispute(string disputeId)
    {
        return $"/v1/customer/disputes/{Uri.EscapeDataString(disputeId)}";
    }

    /// <summary>Gets the path of one refund.</summary>
    /// <param name="refundId">The PayPal refund id; escaped so it can never change the path.</param>
    /// <returns>The path.</returns>
    public static string Refund(string refundId)
    {
        return $"/v2/payments/refunds/{Uri.EscapeDataString(refundId)}";
    }
}
