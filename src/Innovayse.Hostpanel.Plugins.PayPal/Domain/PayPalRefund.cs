namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>The outcome of a refund request.</summary>
/// <param name="Id">The refund id; the reference this plugin hands back to the host.</param>
/// <param name="Status">The refund status word exactly as PayPal wrote it, for example <c>COMPLETED</c>.</param>
internal sealed record PayPalRefund(string? Id, string? Status);
