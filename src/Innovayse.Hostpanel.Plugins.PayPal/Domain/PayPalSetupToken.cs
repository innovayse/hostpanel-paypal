namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>A vault setup token: the session in which a payer approves saving a PayPal account.</summary>
/// <param name="Id">The setup token id; the session id the host keeps.</param>
/// <param name="Status">The status word exactly as PayPal wrote it, for example <c>APPROVED</c>.</param>
/// <param name="ApprovalUrl">The PayPal page the payer is sent to, or <see langword="null"/> when PayPal named none.</param>
internal sealed record PayPalSetupToken(string? Id, string? Status, string? ApprovalUrl);
