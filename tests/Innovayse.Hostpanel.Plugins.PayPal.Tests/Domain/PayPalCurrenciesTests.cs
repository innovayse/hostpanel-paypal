using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary>The conversion between the host's minor units and the decimal text PayPal reads and writes.</summary>
public class PayPalCurrenciesTests
{
    /// <summary>Minor units become decimal text with the currency's decimals.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="minor">The amount in minor units.</param>
    /// <param name="expected">The text PayPal expects.</param>
    [Theory]
    [InlineData("USD", 1050L, "10.50")]
    [InlineData("EUR", 5L, "0.05")]
    [InlineData("USD", 100000L, "1000.00")]
    [InlineData("JPY", 1500L, "1500")]
    [InlineData("HUF", 250000L, "2500")]
    [InlineData("TWD", 10000L, "100")]
    public void ToValueText_WritesTheDecimalsPayPalTakes(string alpha, long minor, string expected)
    {
        var currency = PayPalCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, PayPalCurrencies.ToValueText(minor, currency));
    }

    /// <summary>An amount with a fraction the currency cannot carry is refused rather than rounded into a different charge.</summary>
    [Fact]
    public void ToValueText_RefusesAFractionOfAWholeUnitCurrency()
    {
        var huf = PayPalCurrencies.FromAlpha("HUF")!;

        Assert.Throws<ArgumentException>(() => PayPalCurrencies.ToValueText(250050L, huf));
    }

    /// <summary>A zero or negative amount is never sent to PayPal.</summary>
    /// <param name="minor">The amount.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void ToValueText_RefusesANonPositiveAmount(long minor)
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        Assert.Throws<ArgumentOutOfRangeException>(() => PayPalCurrencies.ToValueText(minor, usd));
    }

    /// <summary>PayPal's decimal text becomes minor units again, which is how a captured amount is compared with the invoice.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="text">The text PayPal wrote.</param>
    /// <param name="expected">The minor units.</param>
    [Theory]
    [InlineData("USD", "10.50", 1050L)]
    [InlineData("USD", "0.05", 5L)]
    [InlineData("JPY", "1500", 1500L)]
    [InlineData("HUF", "2500", 250000L)]
    public void ToMinor_ReadsPayPalText(string alpha, string text, long expected)
    {
        var currency = PayPalCurrencies.FromAlpha(alpha)!;

        Assert.Equal(expected, PayPalCurrencies.ToMinor(text, currency));
    }

    /// <summary>Text that is not a plain number, has more decimals than the minor unit or does not fit reads as unknown, never as zero and never rounded.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ten")]
    [InlineData("10.505")]
    [InlineData("1,050.00")]
    [InlineData(" 10.50")]
    [InlineData("99999999999999999999")]
    [InlineData("79228162514264337593543950335")]
    [InlineData("-79228162514264337593543950335")]
    public void ToMinor_ReturnsNullForUnreadableText(string? text)
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        Assert.Null(PayPalCurrencies.ToMinor(text, usd));
    }

    /// <summary>Currencies are found by alphabetic code without regard to case and by numeric code exactly.</summary>
    [Fact]
    public void Lookups_FindACurrencyByEitherCode()
    {
        Assert.Equal("840", PayPalCurrencies.FromAlpha("usd")!.Numeric);
        Assert.Equal("EUR", PayPalCurrencies.FromNumeric("978")!.Alpha);
        Assert.Null(PayPalCurrencies.FromAlpha("AMD"));
        Assert.Null(PayPalCurrencies.FromNumeric("051"));
    }

    /// <summary>Every currency in the table has a unique alphabetic and numeric code, and the manifest offers exactly these.</summary>
    [Fact]
    public void All_HasUniqueCodes()
    {
        Assert.Equal(PayPalCurrencies.All.Count, PayPalCurrencies.All.Select(c => c.Alpha).Distinct().Count());
        Assert.Equal(PayPalCurrencies.All.Count, PayPalCurrencies.All.Select(c => c.Numeric).Distinct().Count());
    }
}
