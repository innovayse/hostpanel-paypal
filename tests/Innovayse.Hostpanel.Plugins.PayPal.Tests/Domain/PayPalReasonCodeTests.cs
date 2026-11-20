using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary>The rule that keeps only a plain code of the reason words PayPal sends.</summary>
public class PayPalReasonCodeTests
{
    /// <summary>A plain code is kept as it came.</summary>
    /// <param name="reason">The word PayPal sent.</param>
    [Theory]
    [InlineData("ECHECK")]
    [InlineData("MERCHANDISE_OR_SERVICE_NOT_RECEIVED")]
    [InlineData("X1")]
    public void Clean_KeepsAPlainCode(string reason)
    {
        Assert.Equal(reason, PayPalReasonCode.Clean(reason));
    }

    /// <summary>Anything that is not a plain code, free text included, is dropped.</summary>
    /// <param name="reason">The word PayPal sent.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("lower")]
    [InlineData("HAS SPACE")]
    [InlineData("WITH-DASH")]
    [InlineData("SEE_https://example.com")]
    public void Clean_DropsAnythingThatIsNotAPlainCode(string? reason)
    {
        Assert.Null(PayPalReasonCode.Clean(reason));
    }

    /// <summary>A code of 64 characters is the longest kept.</summary>
    [Fact]
    public void Clean_KeepsAtMostSixtyFourCharacters()
    {
        Assert.NotNull(PayPalReasonCode.Clean(new string('A', 64)));
        Assert.Null(PayPalReasonCode.Clean(new string('A', 65)));
    }
}
