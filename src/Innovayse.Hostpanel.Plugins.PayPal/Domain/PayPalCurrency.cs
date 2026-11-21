namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>One currency PayPal can settle in, with the decimal count PayPal takes in a value.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code PayPal uses, for example <c>USD</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>840</c>.</param>
/// <param name="WireDecimals">
/// How many decimals PayPal accepts in a value. Three currencies (HUF, JPY, TWD) take whole units only even though
/// ISO 4217 gives HUF and TWD two decimals. The decimals of the host's minor unit come from
/// <c>PluginMoney.GetMinorUnitDigits</c> for the numeric code.
/// </param>
internal sealed record PayPalCurrency(string Alpha, string Numeric, int WireDecimals);
