namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>What came of asking PayPal whether a webhook delivery is genuine.</summary>
internal enum PayPalWebhookVerdict
{
    /// <summary>PayPal confirmed the delivery.</summary>
    Verified = 1,

    /// <summary>PayPal did not confirm the delivery, or it lacks what a check needs.</summary>
    Rejected = 2,

    /// <summary>PayPal could not be asked, so the delivery is neither confirmed nor rejected.</summary>
    Unavailable = 3,
}
