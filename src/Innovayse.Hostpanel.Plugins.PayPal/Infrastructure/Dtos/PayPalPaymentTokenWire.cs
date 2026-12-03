using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>A payment token as the Vault v3 API returns it.</summary>
/// <param name="Id">The payment token id.</param>
/// <param name="Customer">The vault customer the token belongs to.</param>
/// <param name="PaymentSource">The funding source of the token; only a PayPal account is chargeable by this plugin.</param>
internal sealed record PayPalPaymentTokenWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("customer")] PayPalCustomerWire? Customer = null,
    [property: JsonPropertyName("payment_source")] PayPalPaymentSourceWire? PaymentSource = null)
{
    /// <summary>Tells whether the token is a saved PayPal account, the only kind this plugin charges.</summary>
    public bool IsPayPalAccount => PaymentSource?.Paypal is not null;

    /// <summary>Converts the wire payment token into the plugin's own.</summary>
    /// <returns>The payment token.</returns>
    public PayPalPaymentToken ToDomain()
    {
        return new PayPalPaymentToken(Id, Customer?.Id);
    }
}
