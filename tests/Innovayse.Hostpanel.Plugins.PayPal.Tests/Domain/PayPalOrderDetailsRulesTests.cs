using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary><see cref="PayPalPayerName"/>, <see cref="PayPalBillingCountry"/>, <see cref="PayPalOrderItems"/> and <see
/// cref="PayPalCurrencies.CanWrite(long, PayPalCurrency)"/>: what PayPal may be sent.</summary>
public class PayPalOrderDetailsRulesTests
{
    /// <summary>The last word of a name is the surname and the words before it the given name.</summary>
    /// <param name="value">The full name.</param>
    /// <param name="given">The expected given name.</param>
    /// <param name="surname">The expected surname.</param>
    [Theory]
    [InlineData("Anna Petrosyan", "Anna", "Petrosyan")]
    [InlineData("  Anna   Maria  Petrosyan ", "Anna Maria", "Petrosyan")]
    [InlineData("Acme", null, "Acme")]
    public void PayerName_SplitsOffTheLastWord(string value, string? given, string surname)
    {
        Assert.Equal(new PayPalPayerName(given, surname), PayPalPayerName.Parse(value));
    }

    /// <summary>A blank name, or a part over PayPal's limit, is dropped.</summary>
    /// <param name="value">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PayerName_DropsABlankName(string? value)
    {
        Assert.Null(PayPalPayerName.Parse(value));
    }

    /// <summary>A surname over 140 characters is dropped instead of making PayPal refuse the order.</summary>
    [Fact]
    public void PayerName_DropsAPartOverTheLimit()
    {
        Assert.Null(PayPalPayerName.Parse("Anna " + new string('x', 141)));
        Assert.Null(PayPalPayerName.Parse(new string('x', 141) + " Petrosyan"));
    }

    /// <summary>A country is two ASCII letters in upper case; anything else is dropped.</summary>
    /// <param name="value">The country the host sent.</param>
    /// <param name="expected">The cleaned code.</param>
    [Theory]
    [InlineData("am", "AM")]
    [InlineData(" De ", "DE")]
    [InlineData("ARM", null)]
    [InlineData("A1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void BillingCountry_KeepsOnlyATwoLetterCode(string? value, string? expected)
    {
        Assert.Equal(expected, PayPalBillingCountry.Clean(value));
    }

    /// <summary>Lines that add up to the amount become items.</summary>
    [Fact]
    public void OrderItems_BuildsItemsForLinesThatAddUp()
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        var items = PayPalOrderItems.TryBuild([new("Hosting", 2, 400), new("Domain", 1, 250)], 1050, usd);

        Assert.Equal(new[] { new PayPalOrderItem("Hosting", 2, 400), new PayPalOrderItem("Domain", 1, 250) }, items);
    }

    /// <summary>A name over 127 characters is cut to PayPal's limit.</summary>
    [Fact]
    public void OrderItems_CutsALongName()
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        var items = PayPalOrderItems.TryBuild([new(new string('n', 200), 1, 1050)], 1050, usd);

        Assert.Equal(127, items!.Single().Name.Length);
    }

    /// <summary>Anything that would make PayPal refuse the order, or hide tax or a credit, sends no items.</summary>
    /// <param name="description">The line description.</param>
    /// <param name="quantity">The quantity.</param>
    /// <param name="unitAmountMinor">The unit price.</param>
    [Theory]
    [InlineData("Hosting", 1, 1000)]
    [InlineData("Hosting", 1, 1100)]
    [InlineData("Hosting", 0.5, 2100)]
    [InlineData("Hosting", 0, 1050)]
    [InlineData("Hosting", -1, -1050)]
    [InlineData("Hosting", 1, 0)]
    [InlineData("  ", 1, 1050)]
    public void OrderItems_RefusesLinesThatDoNotQualify(string description, double quantity, long unitAmountMinor)
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        Assert.Null(PayPalOrderItems.TryBuild([new(description, (decimal)quantity, unitAmountMinor)], 1050, usd));
    }

    /// <summary>No lines, or none given, send no items.</summary>
    [Fact]
    public void OrderItems_RefusesNoLines()
    {
        var usd = PayPalCurrencies.FromAlpha("USD")!;

        Assert.Null(PayPalOrderItems.TryBuild(null, 1050, usd));
        Assert.Null(PayPalOrderItems.TryBuild([], 1050, usd));
    }

    /// <summary>A unit price with a fraction the currency cannot carry sends no items, so no exception reaches the
    /// order.</summary>
    [Fact]
    public void OrderItems_RefusesAUnitPriceThePayPalCurrencyCannotCarry()
    {
        var huf = PayPalCurrencies.FromAlpha("HUF")!;

        Assert.Null(PayPalOrderItems.TryBuild([new("Hosting", 2, 150), new("Domain", 1, 200)], 500, huf));
    }

    /// <summary><c>CanWrite</c> accepts exactly the amounts <c>ToValueText</c> writes.</summary>
    /// <param name="alpha">The currency.</param>
    /// <param name="minor">The amount.</param>
    /// <param name="expected">Whether it can be written.</param>
    [Theory]
    [InlineData("USD", 1050L, true)]
    [InlineData("USD", 0L, false)]
    [InlineData("USD", -5L, false)]
    [InlineData("HUF", 250000L, true)]
    [InlineData("HUF", 1050L, false)]
    public void CanWrite_MatchesWhatToValueTextAccepts(string alpha, long minor, bool expected)
    {
        Assert.Equal(expected, PayPalCurrencies.CanWrite(minor, PayPalCurrencies.FromAlpha(alpha)!));
    }
}
