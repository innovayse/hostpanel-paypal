namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>One capture of an order: the money PayPal took, and the reference a refund is made against.</summary>
/// <param name="Id">The capture id.</param>
/// <param name="Status">The capture status word exactly as PayPal wrote it, for example <c>COMPLETED</c>.</param>
/// <param name="CurrencyCode">The alphabetic ISO 4217 currency code of the captured amount, when PayPal stated it.</param>
/// <param name="Value">The captured amount as decimal text with a dot, when PayPal stated it.</param>
/// <param name="PendingReason">The reason word PayPal gives when it holds the capture (for example <c>ECHECK</c>), or <see langword="null"/>.</param>
internal sealed record PayPalCapture(string? Id, string? Status, string? CurrencyCode, string? Value, string? PendingReason = null);
