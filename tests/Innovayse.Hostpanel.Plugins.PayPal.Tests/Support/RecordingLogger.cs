using Innovayse.Hostpanel.Plugins.PayPal.Application;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A logger for the gateway that keeps every formatted line, so a test can assert what was and was not logged.</summary>
internal sealed class RecordingLogger : ILogger<PayPalPaymentGateway>
{
    /// <summary>The formatted log lines, oldest first.</summary>
    private readonly List<string> _messages = [];

    /// <summary>Gets the formatted log lines written so far, oldest first.</summary>
    public IReadOnlyList<string> Messages => _messages;

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _messages.Add(formatter(state, exception));
    }
}
