using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>An order as the Orders v2 API returns it (create, show and capture).</summary>
/// <param name="Id">The PayPal order id; the gateway order id of this plugin.</param>
/// <param name="Status">The order status word, for example <c>APPROVED</c>.</param>
/// <param name="Links">The links of the order, including the page the payer is sent to.</param>
/// <param name="PurchaseUnits">The purchase units, with their captures once captured.</param>
/// <param name="PaymentSource">The funding source the payer used, which carries the vault entry when the method was saved.</param>
internal sealed record PayPalOrderWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("links")] IReadOnlyList<PayPalLinkWire>? Links = null,
    [property: JsonPropertyName("purchase_units")] IReadOnlyList<PayPalPurchaseUnitWire>? PurchaseUnits = null,
    [property: JsonPropertyName("payment_source")] PayPalPaymentSourceWire? PaymentSource = null)
{
    /// <summary>
    /// Converts the wire order into the plugin's own order. The payer is sent to the <c>payer-action</c> link, else the
    /// <c>approve</c> link; only the captures of the first purchase unit count, as this plugin creates exactly one.
    /// </summary>
    /// <returns>The order.</returns>
    public PayPalOrder ToDomain()
    {
        var approval = Links?.FirstOrDefault(l => l.Rel is "payer-action")
            ?? Links?.FirstOrDefault(l => l.Rel is "approve");
        var captures = PurchaseUnits?.FirstOrDefault()?.Payments?.Captures ?? [];
        return new PayPalOrder(
            Id,
            Status,
            approval?.Href,
            captures.Select(c => c.ToDomain()).ToList(),
            PaymentSource?.Paypal?.Attributes?.Vault?.ToDomain());
    }
}
