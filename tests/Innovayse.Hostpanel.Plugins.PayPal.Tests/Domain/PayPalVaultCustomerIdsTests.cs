using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary>The customer ids the vault keeps saved accounts under.</summary>
public class PayPalVaultCustomerIdsTests
{
    /// <summary>The id is made from the client reference alone, is the same on every call and fits what PayPal accepts.</summary>
    [Fact]
    public void For_IsStableAndWithinWhatPayPalAccepts()
    {
        var id = PayPalVaultCustomerIds.For("client-1");

        Assert.Equal(id, PayPalVaultCustomerIds.For("client-1"));
        Assert.NotEqual(id, PayPalVaultCustomerIds.For("client-2"));
        Assert.Equal(22, id.Length);
        Assert.Matches("^hp[0-9a-f]{20}$", id);
        Assert.True(PayPalVaultCustomerIds.IsValid(id));
    }

    /// <summary>A blank reference makes no id.</summary>
    /// <param name="reference">The reference.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void For_RefusesABlankReference(string reference)
    {
        Assert.Throws<ArgumentException>(() => PayPalVaultCustomerIds.For(reference));
    }

    /// <summary>Only 1 to 22 letters, digits, underscores and hyphens are customer ids, so the text can never change a path or a query.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether it is a valid id.</param>
    [Theory]
    [InlineData("hp0123456789abcdef0123", true)]
    [InlineData("a", true)]
    [InlineData("a_b-c", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("hp0123456789abcdef01234", false)]
    [InlineData("a b", false)]
    [InlineData("a&page=2", false)]
    [InlineData("a/b", false)]
    public void IsValid_AcceptsOnlyWhatPayPalTakes(string? text, bool expected)
    {
        Assert.Equal(expected, PayPalVaultCustomerIds.IsValid(text));
    }
}
