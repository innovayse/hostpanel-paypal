namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>JSON documents shaped like PayPal's answers, built from the field names of its Orders v2 and Payments v2 APIs.</summary>
internal static class PayPalSamples
{
    /// <summary>The order id used by the samples.</summary>
    public const string OrderId = "5O190127TN364715T";

    /// <summary>The capture id used by the samples.</summary>
    public const string CaptureId = "3C679366HH908993F";

    /// <summary>The path of the sample order.</summary>
    public const string OrderPath = "/v2/checkout/orders/" + OrderId;

    /// <summary>The path that captures the sample order.</summary>
    public const string CapturePath = OrderPath + "/capture";

    /// <summary>The path that reads the sample capture on its own.</summary>
    public const string CaptureReadPath = "/v2/payments/captures/" + CaptureId;

    /// <summary>The path that refunds the sample capture.</summary>
    public const string RefundPath = "/v2/payments/captures/" + CaptureId + "/refund";

    /// <summary>An access token answer.</summary>
    public const string Token = """{"scope":"https://uri.paypal.com/services/payments/payment","access_token":"tok-1","token_type":"Bearer","app_id":"APP-1","expires_in":32400,"nonce":"n"}""";

    /// <summary>Builds the answer to creating an order that waits for the payer.</summary>
    /// <param name="relation">The relation of the link that carries the PayPal page, <c>payer-action</c> or <c>approve</c>.</param>
    /// <param name="href">The address of that link.</param>
    /// <returns>The JSON.</returns>
    public static string Created(string relation = "payer-action", string href = "https://www.sandbox.paypal.com/checkoutnow?token=" + OrderId)
    {
        return $$$"""
            {"id":"{{{OrderId}}}","status":"PAYER_ACTION_REQUIRED","links":[
              {"href":"https://api-m.sandbox.paypal.com/v2/checkout/orders/{{{OrderId}}}","rel":"self","method":"GET"},
              {"href":"{{{href}}}","rel":"{{{relation}}}","method":"GET"}]}
            """;
    }

    /// <summary>Builds an order that has no capture yet.</summary>
    /// <param name="status">The order status word.</param>
    /// <returns>The JSON.</returns>
    public static string Order(string status)
    {
        return $$$"""{"id":"{{{OrderId}}}","status":"{{{status}}}","purchase_units":[{"reference_id":"default"}]}""";
    }

    /// <summary>Builds a captured order.</summary>
    /// <param name="captureStatus">The capture status word.</param>
    /// <param name="value">
    /// The captured value as decimal text. <see langword="null"/> leaves out the whole <c>amount</c> object, as does a null
    /// <paramref name="currency"/>; an empty text keeps the object with an empty <c>value</c>.
    /// </param>
    /// <param name="currency">The alphabetic currency code; <see langword="null"/> leaves out the whole <c>amount</c> object.</param>
    /// <param name="orderStatus">The order status word.</param>
    /// <param name="orderId">The order id PayPal answers with.</param>
    /// <param name="captureId">The capture id PayPal answers with; <see langword="null"/> leaves the <c>id</c> out of the capture.</param>
    /// <param name="pendingReason">The reason word PayPal gives for a held capture; <see langword="null"/> sends no status details.</param>
    /// <returns>The JSON.</returns>
    public static string Captured(
        string captureStatus = "COMPLETED",
        string? value = "10.50",
        string? currency = "USD",
        string orderStatus = "COMPLETED",
        string orderId = OrderId,
        string? captureId = CaptureId,
        string? pendingReason = null)
    {
        var members = new List<string>();
        if (captureId is not null)
        {
            members.Add($"\"id\":\"{captureId}\"");
        }

        members.Add($"\"status\":\"{captureStatus}\"");
        if (pendingReason is not null)
        {
            members.Add($"\"status_details\":{{\"reason\":\"{pendingReason}\"}}");
        }

        if (value is not null && currency is not null)
        {
            members.Add($"\"amount\":{{\"currency_code\":\"{currency}\",\"value\":\"{value}\"}}");
        }

        var capture = "{" + string.Join(",", members) + "}";
        return $$$"""
            {"id":"{{{orderId}}}","status":"{{{orderStatus}}}","purchase_units":[{"reference_id":"default","payments":{"captures":[{{{capture}}}]}}]}
            """;
    }

    /// <summary>Builds the answer to reading the sample capture on its own, with the ids PayPal links to it.</summary>
    /// <param name="orderId">
    /// The order id PayPal states in <c>supplementary_data.related_ids</c>; <see langword="null"/> leaves the
    /// supplementary data out.
    /// </param>
    /// <returns>The JSON.</returns>
    public static string CaptureRead(string? orderId = OrderId)
    {
        var supplementary = orderId is null
            ? string.Empty
            : $",\"supplementary_data\":{{\"related_ids\":{{\"order_id\":\"{orderId}\"}}}}";
        return "{\"id\":\"" + CaptureId + "\",\"status\":\"COMPLETED\","
            + "\"amount\":{\"currency_code\":\"USD\",\"value\":\"10.50\"}" + supplementary + "}";
    }

    /// <summary>Builds a PayPal error body.</summary>
    /// <param name="name">The error name.</param>
    /// <param name="debugId">The debug id.</param>
    /// <returns>The JSON, including a message the plugin must not repeat.</returns>
    public static string Error(string name, string debugId = "dbg-123")
    {
        return $$$"""{"name":"{{{name}}}","message":"SECRET-DETAIL-THAT-MUST-NOT-LEAK","debug_id":"{{{debugId}}}","details":[]}""";
    }
}
