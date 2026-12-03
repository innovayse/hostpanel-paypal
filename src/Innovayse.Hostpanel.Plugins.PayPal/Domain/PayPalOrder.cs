namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>An order as the plugin understands it, free of any wire format.</summary>
/// <param name="Id">The PayPal order id; the gateway order id of this plugin.</param>
/// <param name="Status">The order status word exactly as PayPal wrote it, for example <c>APPROVED</c>.</param>
/// <param name="ApprovalUrl">The page the payer is sent to, or <see langword="null"/> when PayPal named none.</param>
/// <param name="Captures">The captures of the first purchase unit, oldest first; empty before the first capture.</param>
/// <param name="Vault">The vault entry PayPal reports when the payer let the method be saved, or <see langword="null"/>.</param>
internal sealed record PayPalOrder(
    string? Id,
    string? Status,
    string? ApprovalUrl,
    IReadOnlyList<PayPalCapture> Captures,
    PayPalVault? Vault = null);
