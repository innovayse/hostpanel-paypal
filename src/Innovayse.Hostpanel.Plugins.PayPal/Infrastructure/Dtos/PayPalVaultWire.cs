using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>vault</c> object of an order's PayPal payment source.</summary>
/// <param name="Id">The payment token id.</param>
/// <param name="Status">The vault status word, for example <c>VAULTED</c>.</param>
/// <param name="Customer">The vault customer the token belongs to.</param>
internal sealed record PayPalVaultWire(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("customer")] PayPalCustomerWire? Customer = null)
{
    /// <summary>Converts the wire vault entry into the plugin's own.</summary>
    /// <returns>The vault entry.</returns>
    public PayPalVault ToDomain()
    {
        return new PayPalVault(Id, Status, Customer?.Id);
    }
}
