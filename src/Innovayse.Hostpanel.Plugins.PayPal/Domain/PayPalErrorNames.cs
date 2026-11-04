namespace Innovayse.Hostpanel.Plugins.PayPal.Domain;

/// <summary>The PayPal error names this plugin reacts to; every other error is raised as it is.</summary>
internal static class PayPalErrorNames
{
    /// <summary>The order was captured already; its current state is read instead.</summary>
    public const string OrderAlreadyCaptured = "ORDER_ALREADY_CAPTURED";

    /// <summary>The payer's funding source was declined at capture; the payment cannot succeed as it stands.</summary>
    public const string InstrumentDeclined = "INSTRUMENT_DECLINED";

    /// <summary>The order id is not known to PayPal.</summary>
    public const string ResourceNotFound = "RESOURCE_NOT_FOUND";

    /// <summary>The order id is malformed or unknown.</summary>
    public const string InvalidResourceId = "INVALID_RESOURCE_ID";
}
