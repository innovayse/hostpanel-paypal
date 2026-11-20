using Innovayse.Hostpanel.Plugins.PayPal.Domain;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Domain;

/// <summary><see cref="PayPalRequestIds"/>: the keys PayPal deduplicates a refund by.</summary>
public class PayPalRequestIdsTests
{
    /// <summary>A refund key is derived from the host's refund id alone, so a retry repeats it and another refund differs.</summary>
    [Fact]
    public void ForRefund_IsStablePerRefundIdAndDiffersBetweenRefunds()
    {
        Assert.Equal("hostpanel-refund-abc123", PayPalRequestIds.ForRefund("abc123"));
        Assert.Equal(PayPalRequestIds.ForRefund("abc123"), PayPalRequestIds.ForRefund("abc123"));
        Assert.NotEqual(PayPalRequestIds.ForRefund("abc123"), PayPalRequestIds.ForRefund("abc124"));
    }

    /// <summary>A refund key for the longest id the host issues stays inside PayPal's 108 character limit.</summary>
    [Fact]
    public void ForRefund_FitsPayPalsLimitForTheLongestRefundId()
    {
        Assert.True(PayPalRequestIds.ForRefund(new string('r', 64)).Length <= 108);
    }

    /// <summary>A key built from nothing would protect nothing, so a blank refund id is refused.</summary>
    /// <param name="refundId">A refund id that is null, empty or white space.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ForRefund_RefusesABlankRefundId(string? refundId)
    {
        Assert.ThrowsAny<ArgumentException>(() => PayPalRequestIds.ForRefund(refundId!));
    }

    /// <summary>The key without a refund id is new on every call, since two refunds of one amount are both legitimate there.</summary>
    [Fact]
    public void ForRefund_WithoutAnIdIsNewOnEveryCall()
    {
        Assert.NotEqual(PayPalRequestIds.ForRefund(), PayPalRequestIds.ForRefund());
    }

    /// <summary>The key hashes the address as it is sent, so spelling the same address with spaces is the same request.</summary>
    [Fact]
    public void ForOrder_HashesTheCleanedPayerEmail()
    {
        var clean = PayPalRequestIds.ForOrder("INV-1", 1050, "USD", "https://panel.example.com/r", "payer@example.com");

        Assert.Equal(clean, PayPalRequestIds.ForOrder("INV-1", 1050, "USD", "https://panel.example.com/r", "  payer@example.com "));
        Assert.NotEqual(clean, PayPalRequestIds.ForOrder("INV-1", 1050, "USD", "https://panel.example.com/r", "other@example.com"));
    }

    /// <summary>An address the body would drop leaves the key of an order without one.</summary>
    /// <param name="payerEmail">An address that cannot be sent.</param>
    [Theory]
    [InlineData("not an address")]
    [InlineData("   ")]
    public void ForOrder_AnUnusableEmailChangesNothing(string payerEmail)
    {
        Assert.Equal(
            PayPalRequestIds.ForOrder("INV-1", 1050, "USD", "https://panel.example.com/r"),
            PayPalRequestIds.ForOrder("INV-1", 1050, "USD", "https://panel.example.com/r", payerEmail));
    }
}
