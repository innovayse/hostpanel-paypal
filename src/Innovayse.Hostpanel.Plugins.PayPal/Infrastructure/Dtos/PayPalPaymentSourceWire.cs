using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Dtos;

/// <summary>The <c>payment_source</c> object of an order or a payment token.</summary>
/// <param name="Paypal">The PayPal account the payer used; absent for another funding source.</param>
internal sealed record PayPalPaymentSourceWire(
    [property: JsonPropertyName("paypal")] PayPalWalletWire? Paypal);
