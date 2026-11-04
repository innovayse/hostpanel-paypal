namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

/// <summary>The outcome of handling one webhook delivery.</summary>
/// <param name="Verified">Whether PayPal confirmed the signature. When <see langword="false"/>, nothing in the delivery may be trusted.</param>
/// <param name="Event">The parsed event; <see langword="null"/> when the delivery was not verified or its body was not a readable event.</param>
public sealed record PayPalWebhookResult(bool Verified, PayPalWebhookEvent? Event);
