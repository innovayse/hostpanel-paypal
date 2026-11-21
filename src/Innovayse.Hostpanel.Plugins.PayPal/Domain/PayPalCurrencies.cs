using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>
/// The currencies PayPal settles in and the conversion between the host's minor units and PayPal's decimal text. The
/// text itself is written and read by <see cref="PluginMoney"/>; this class only adds what is PayPal's own: the list of
/// currencies and the three that take whole units only.
/// </summary>
internal static class PayPalCurrencies
{
    /// <summary>Every currency PayPal accepts for checkout, from its supported currencies list.</summary>
    private static readonly PayPalCurrency[] Supported =
    [
        new("AUD", "036", 2),
        new("BRL", "986", 2),
        new("CAD", "124", 2),
        new("CNY", "156", 2),
        new("CZK", "203", 2),
        new("DKK", "208", 2),
        new("EUR", "978", 2),
        new("GBP", "826", 2),
        new("HKD", "344", 2),
        new("HUF", "348", 0),
        new("ILS", "376", 2),
        new("JPY", "392", 0),
        new("MXN", "484", 2),
        new("MYR", "458", 2),
        new("NOK", "578", 2),
        new("NZD", "554", 2),
        new("PHP", "608", 2),
        new("PLN", "985", 2),
        new("SEK", "752", 2),
        new("SGD", "702", 2),
        new("CHF", "756", 2),
        new("THB", "764", 2),
        new("TWD", "901", 0),
        new("USD", "840", 2),
    ];

    /// <summary>Gets every supported currency.</summary>
    public static IReadOnlyList<PayPalCurrency> All => Supported;

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when PayPal does not settle in it.</returns>
    public static PayPalCurrency? FromAlpha(string? alpha)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Finds a currency by its ISO 4217 numeric code.</summary>
    /// <param name="numeric">The three-digit code; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when PayPal does not settle in it.</returns>
    public static PayPalCurrency? FromNumeric(string? numeric)
    {
        return Supported.FirstOrDefault(c => string.Equals(c.Numeric, numeric, StringComparison.Ordinal));
    }

    /// <summary>Writes an amount in minor units as the decimal text PayPal expects.</summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency the amount is in.</param>
    /// <returns>The value with a dot and exactly the decimals PayPal takes for the currency, for example <c>10.50</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    /// <exception cref="ArgumentException">
    /// The amount has a fraction the currency cannot carry (for example 1050 minor units of HUF, 10.50 forint, when PayPal
    /// takes whole forint only). Rounding it would charge the payer a different amount than the invoice owes.
    /// </exception>
    public static string ToValueText(long amountMinor, PayPalCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "An amount must be positive.");
        }

        // PayPal takes fewer decimals than the minor unit for HUF and TWD, so the dropped digits must all be zero.
        var step = WireStep(currency);
        if (amountMinor % step != 0)
        {
            throw new ArgumentException(
                $"{currency.Alpha} amounts must be whole units for PayPal, but {amountMinor} minor units is not.",
                nameof(amountMinor));
        }

        return PluginMoney.ToDecimalText(amountMinor / step, currency.WireDecimals);
    }

    /// <summary>Tells whether an amount can be written to PayPal as it is, without rounding.</summary>
    /// <param name="amountMinor">The amount in the host's minor units.</param>
    /// <param name="currency">The currency the amount is in.</param>
    /// <returns>
    /// <see langword="true"/> for a positive amount with no fraction the currency cannot carry, the amounts
    /// <see cref="ToValueText(long, PayPalCurrency)"/> accepts.
    /// </returns>
    public static bool CanWrite(long amountMinor, PayPalCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return amountMinor > 0 && amountMinor % WireStep(currency) == 0;
    }

    /// <summary>
    /// Gets the factor between the host's minor unit and the finest unit PayPal takes for a currency.
    /// </summary>
    /// <param name="currency">The currency.</param>
    /// <returns>A power of ten; one for a currency PayPal takes in full.</returns>
    private static long WireStep(PayPalCurrency currency)
    {
        var droppedDigits = PluginMoney.GetMinorUnitDigits(currency.Numeric) - currency.WireDecimals;
        var step = 1L;
        for (var i = 0; i < droppedDigits; i++)
        {
            step *= 10;
        }

        return step;
    }

    /// <summary>Reads PayPal's decimal text back into minor units.</summary>
    /// <param name="value">The value as PayPal wrote it; may be <see langword="null"/>.</param>
    /// <param name="currency">The currency the value is in.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when the text is missing, not a plain decimal number, has more
    /// decimals than the currency's minor unit (it is never rounded, a rounded sum is not the sum PayPal took) or does not
    /// fit a <see cref="long"/>.
    /// </returns>
    public static long? ToMinor(string? value, PayPalCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (value is null)
        {
            return null;
        }

        try
        {
            return PluginMoney.ToMinorUnits(value, PluginMoney.GetMinorUnitDigits(currency.Numeric));
        }
        catch (FormatException)
        {
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
