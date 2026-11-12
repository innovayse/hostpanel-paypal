namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A handler that answers every request with one function, so a test can fail or shape an answer by hand.</summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    /// <summary>Builds the answer to a request, or throws to simulate a failed connection.</summary>
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

    /// <summary>Initializes the handler.</summary>
    /// <param name="answer">Builds the answer to a request, or throws to simulate a failed connection.</param>
    public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _answer = answer;
    }

    /// <summary>Answers a request with the function the handler was built with.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return Task.FromResult(_answer(request));
    }
}
