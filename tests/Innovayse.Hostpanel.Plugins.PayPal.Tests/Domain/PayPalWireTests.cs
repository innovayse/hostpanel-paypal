using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary>Reading PayPal's status words into enums.</summary>
public class PayPalWireTests
{
    /// <summary>Upper-case words with underscores map to the PascalCase members.</summary>
    /// <param name="raw">The word PayPal sent.</param>
    /// <param name="expectedName">The name of the member it names; a name, because the enum is internal and a public test cannot take it as a parameter.</param>
    [Theory]
    [InlineData("CREATED", nameof(PayPalOrderStatus.Created))]
    [InlineData("PAYER_ACTION_REQUIRED", nameof(PayPalOrderStatus.PayerActionRequired))]
    [InlineData("APPROVED", nameof(PayPalOrderStatus.Approved))]
    [InlineData("completed", nameof(PayPalOrderStatus.Completed))]
    public void Parse_MapsAStatusWord(string raw, string expectedName)
    {
        Assert.Equal(Enum.Parse<PayPalOrderStatus>(expectedName), PayPalWire.Parse(raw, PayPalOrderStatus.Unknown));
    }

    /// <summary>A word that is missing, new, numeric or empty is unknown, so it can never count as success.</summary>
    /// <param name="raw">The word.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SOMETHING_NEW")]
    [InlineData("2")]
    [InlineData("_")]
    [InlineData("CREATED,APPROVED")]
    [InlineData(" COMPLETED")]
    [InlineData("COMPLETED ")]
    public void Parse_ReturnsUnknownForAnythingElse(string? raw)
    {
        Assert.Equal(PayPalOrderStatus.Unknown, PayPalWire.Parse(raw, PayPalOrderStatus.Unknown));
    }

    /// <summary>The capture status words map, including the one with two words.</summary>
    [Fact]
    public void Parse_MapsCaptureStatuses()
    {
        Assert.Equal(PayPalCaptureStatus.PartiallyRefunded, PayPalWire.Parse("PARTIALLY_REFUNDED", PayPalCaptureStatus.Unknown));
        Assert.Equal(PayPalRefundStatus.Cancelled, PayPalWire.Parse("CANCELLED", PayPalRefundStatus.Unknown));
    }
}
