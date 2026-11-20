using System.Text;

namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;

/// <summary>
/// One webhook delivery exactly as PayPal sent it: the five signature headers and the raw body. The body must stay
/// byte for byte as received, because PayPal verifies the signature against it.
/// </summary>
/// <param name="AuthAlgo">The <c>PAYPAL-AUTH-ALGO</c> header.</param>
/// <param name="CertUrl">The <c>PAYPAL-CERT-URL</c> header.</param>
/// <param name="TransmissionId">The <c>PAYPAL-TRANSMISSION-ID</c> header.</param>
/// <param name="TransmissionSig">The <c>PAYPAL-TRANSMISSION-SIG</c> header.</param>
/// <param name="TransmissionTime">The <c>PAYPAL-TRANSMISSION-TIME</c> header.</param>
/// <param name="Body">The request body, unmodified.</param>
internal sealed record PayPalWebhookDelivery(
    string? AuthAlgo,
    string? CertUrl,
    string? TransmissionId,
    string? TransmissionSig,
    string? TransmissionTime,
    string Body)
{
    /// <summary>
    /// Prints the members a log line may carry. The headers (a signature, a certificate address) and the body (a payer's
    /// payment details) are left out; only whether the headers are complete and how long the body is are written.
    /// </summary>
    /// <param name="builder">The builder the record's <c>ToString</c> fills.</param>
    /// <returns>Always true, since members were written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("HasSignatureHeaders = ").Append(HasSignatureHeaders).Append(", BodyLength = ").Append(Body.Length);
        return true;
    }

    /// <summary>Gets a value indicating whether all five signature headers are present.</summary>
    public bool HasSignatureHeaders =>
        !string.IsNullOrWhiteSpace(AuthAlgo)
        && !string.IsNullOrWhiteSpace(CertUrl)
        && !string.IsNullOrWhiteSpace(TransmissionId)
        && !string.IsNullOrWhiteSpace(TransmissionSig)
        && !string.IsNullOrWhiteSpace(TransmissionTime);

    /// <summary>Builds a delivery from a header map and the raw body.</summary>
    /// <param name="headers">The request headers; names are matched without regard to case.</param>
    /// <param name="body">The raw request body.</param>
    /// <returns>The delivery; a missing header is <see langword="null"/> and makes verification fail.</returns>
    public static PayPalWebhookDelivery FromHeaders(IReadOnlyDictionary<string, string> headers, string body)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(body);

        var byName = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);
        return new PayPalWebhookDelivery(
            byName.GetValueOrDefault("PAYPAL-AUTH-ALGO"),
            byName.GetValueOrDefault("PAYPAL-CERT-URL"),
            byName.GetValueOrDefault("PAYPAL-TRANSMISSION-ID"),
            byName.GetValueOrDefault("PAYPAL-TRANSMISSION-SIG"),
            byName.GetValueOrDefault("PAYPAL-TRANSMISSION-TIME"),
            body);
    }
}
