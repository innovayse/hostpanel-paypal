using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>Where an order stands after the plugin read it, and captured it when asked to.</summary>
/// <param name="Status">The status the host understands.</param>
/// <param name="ActionUrl">
/// The PayPal page the payer has to open before the order can go on, or <see langword="null"/> when the order does not wait
/// for the payer. It is always a PayPal address.
/// </param>
internal sealed record PayPalSettlement(GatewayPaymentStatus Status, string? ActionUrl);
