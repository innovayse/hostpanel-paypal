namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>Recognises addresses that belong to PayPal, so a plugin never follows or redirects to a foreign one.</summary>
internal static class PayPalHosts
{
    /// <summary>The registrable domain every PayPal address lives under.</summary>
    private const string Domain = "paypal.com";

    /// <summary>Tells whether an address is an <c>https</c> URL on <c>paypal.com</c> or one of its subdomains.</summary>
    /// <param name="url">The address to check; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is a PayPal https address.</returns>
    public static bool IsPayPalHttpsUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals(Domain, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + Domain, StringComparison.OrdinalIgnoreCase));
    }
}
