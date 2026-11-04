namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>One currency PayPal can settle in, with the two different decimal counts that matter.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code PayPal uses, for example <c>USD</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>840</c>.</param>
/// <param name="MinorExponent">
/// How many decimals the host's minor unit has (ISO 4217): 2 for cents, 0 for the yen. The host's
/// <c>amountMinor</c> is the value times ten to this power.
/// </param>
/// <param name="WireDecimals">
/// How many decimals PayPal accepts in a value. Three currencies (HUF, JPY, TWD) take whole units only even though
/// ISO 4217 gives HUF and TWD two decimals.
/// </param>
internal sealed record PayPalCurrency(string Alpha, string Numeric, int MinorExponent, int WireDecimals);
