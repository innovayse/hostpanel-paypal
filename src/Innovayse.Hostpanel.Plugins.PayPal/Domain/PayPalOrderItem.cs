namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>One line of the order PayPal shows the payer.</summary>
/// <param name="Name">What the line is for, already within PayPal's length limit.</param>
/// <param name="Quantity">How many units, a whole number above zero.</param>
/// <param name="UnitAmountMinor">The price of one unit in minor units, positive and writable in the currency.</param>
internal sealed record PayPalOrderItem(string Name, int Quantity, long UnitAmountMinor);
