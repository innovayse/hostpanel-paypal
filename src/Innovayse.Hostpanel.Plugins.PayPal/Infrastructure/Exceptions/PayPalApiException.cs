namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;

/// <summary>
/// A call to PayPal failed: PayPal refused it, answered with something unreadable, or did not answer. The message names
/// the operation, the HTTP status, PayPal's error name and its debug id, and nothing else: no response body, no
/// credential and no payer data.
/// </summary>
public sealed class PayPalApiException : Exception
{
    /// <summary>The <see cref="HttpStatus"/> of a failure that produced no HTTP status (a timeout or a broken connection).</summary>
    public const int TransportFailure = 0;

    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done, for example <c>create order</c>.</param>
    /// <param name="httpStatus">The HTTP status, or <see cref="TransportFailure"/>.</param>
    /// <param name="errorName">PayPal's error name, or <see langword="null"/> when it gave none.</param>
    /// <param name="debugId">PayPal's debug id, or <see langword="null"/> when it gave none.</param>
    /// <param name="innerException">The exception that caused the failure, if any.</param>
    public PayPalApiException(
        string operation,
        int httpStatus,
        string? errorName,
        string? debugId,
        Exception? innerException = null)
        : base(BuildMessage(operation, httpStatus, errorName, debugId), innerException)
    {
        Operation = operation;
        HttpStatus = httpStatus;
        ErrorName = errorName;
        DebugId = debugId;
    }

    /// <summary>Gets what was being done when the call failed.</summary>
    public string Operation { get; }

    /// <summary>Gets the HTTP status, or <see cref="TransportFailure"/> when there was none.</summary>
    public int HttpStatus { get; }

    /// <summary>Gets PayPal's error name (for example <c>INSTRUMENT_DECLINED</c>), or <see langword="null"/>.</summary>
    public string? ErrorName { get; }

    /// <summary>Gets PayPal's debug id, which PayPal support can look up, or <see langword="null"/>.</summary>
    public string? DebugId { get; }

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status, or <see cref="TransportFailure"/>.</param>
    /// <param name="errorName">PayPal's error name, or <see langword="null"/>.</param>
    /// <param name="debugId">PayPal's debug id, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    private static string BuildMessage(string operation, int httpStatus, string? errorName, string? debugId)
    {
        var status = httpStatus == TransportFailure ? "no usable response" : $"HTTP {httpStatus}";
        var name = string.IsNullOrEmpty(errorName) ? string.Empty : $" {errorName}";
        var debug = string.IsNullOrEmpty(debugId) ? string.Empty : $" (debug id {debugId})";
        return $"PayPal {operation} failed: {status}{name}{debug}.";
    }
}
