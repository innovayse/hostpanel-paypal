using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>
/// Decides whether the invoice lines can go to PayPal as order items. PayPal requires the item total of an order to be
/// the exact sum of its items, and the invoice total may include tax or a credit the lines do not show, so the plugin
/// never invents a breakdown: the lines are sent only when they add up to the amount charged.
/// </summary>
internal static class PayPalOrderItems
{
    /// <summary>The longest item name PayPal accepts.</summary>
    private const int MaxNameLength = 127;

    /// <summary>Builds the order items from the invoice lines.</summary>
    /// <param name="lines">The lines the host sent, or <see langword="null"/>.</param>
    /// <param name="amountMinor">The amount charged, in minor units.</param>
    /// <param name="currency">The currency of the payment.</param>
    /// <returns>
    /// The items when every line has a name, a whole quantity above zero and a positive price PayPal can write, and
    /// the lines add up to <paramref name="amountMinor"/> exactly; otherwise <see langword="null"/>, and the order
    /// carries its single description as before.
    /// </returns>
    public static IReadOnlyList<PayPalOrderItem>? TryBuild(
        IReadOnlyList<PaymentInvoiceLine>? lines, long amountMinor, PayPalCurrency currency)
    {
        if (lines is not { Count: > 0 })
        {
            return null;
        }

        var items = new List<PayPalOrderItem>(lines.Count);
        decimal total = 0;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description)
                || line.Quantity < 1
                || line.Quantity != decimal.Truncate(line.Quantity)
                || line.Quantity > int.MaxValue
                || !PayPalCurrencies.CanWrite(line.UnitAmountMinor, currency))
            {
                return null;
            }

            var name = line.Description.Trim();
            var shortName = name.Length <= MaxNameLength ? name : name[..MaxNameLength];
            items.Add(new PayPalOrderItem(shortName, (int)line.Quantity, line.UnitAmountMinor));
            total += line.Quantity * line.UnitAmountMinor;
        }

        return total == amountMinor ? items : null;
    }
}
