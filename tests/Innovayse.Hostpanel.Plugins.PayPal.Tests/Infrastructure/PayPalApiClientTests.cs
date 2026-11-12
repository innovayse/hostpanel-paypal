using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Infrastructure;

/// <summary>The low-level client: authentication, token reuse, retry on a rejected token and what failures reveal.</summary>
public class PayPalApiClientTests
{
    /// <summary>Builds a client against a fake PayPal.</summary>
    /// <param name="handler">The fake PayPal.</param>
    /// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
    /// <returns>The client.</returns>
    private static PayPalApiClient CreateClient(HttpMessageHandler handler, TimeProvider? time = null)
    {
        var options = new PayPalClientOptions(PayPalMode.Sandbox, GatewayHarness.ClientId, GatewayHarness.ClientSecret);
        return new PayPalApiClient(new HttpClient(handler), options, NullLogger.Instance, time);
    }

    /// <summary>The token request authenticates with the client id and secret as HTTP Basic and asks for client credentials.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_AuthenticatesWithBasicCredentials()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("CREATED"));

        await CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None);

        var token = handler.Requests.First();
        var expected = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{GatewayHarness.ClientId}:{GatewayHarness.ClientSecret}"));
        Assert.Equal("Basic " + expected, token.Headers["Authorization"]);
        Assert.Equal("grant_type=client_credentials", token.Body);
        Assert.Equal("Bearer tok-1", handler.Requests.Last().Headers["Authorization"]);
    }

    /// <summary>One token serves several calls until it is close to expiry, then a new one is requested.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_ReusesTheTokenUntilItExpires()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("CREATED"));
        var time = new ManualTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var client = CreateClient(handler, time);

        await client.GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None);
        await client.GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None);
        Assert.Equal(1, handler.Count(HttpMethod.Post, "/v1/oauth2/token"));

        // The sample token lives 32400 seconds; the client replaces it a minute early.
        time.Advance(TimeSpan.FromSeconds(32400 - 30));
        await client.GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None);
        Assert.Equal(2, handler.Count(HttpMethod.Post, "/v1/oauth2/token"));
    }

    /// <summary>A token PayPal rejects is replaced and the call is tried once more.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RetriesOnceWithAFreshTokenAfter401()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.Unauthorized, PayPalSamples.Error("AUTHENTICATION_FAILURE"));
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, PayPalSamples.Order("CREATED"));

        var order = await CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None);

        Assert.Equal(PayPalSamples.OrderId, order.Id);
        Assert.Equal(2, handler.Count(HttpMethod.Post, "/v1/oauth2/token"));
    }

    /// <summary>A second rejection is raised, not retried forever.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RaisesAfterASecond401()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.Unauthorized, PayPalSamples.Error("AUTHENTICATION_FAILURE"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(401, ex.HttpStatus);
        Assert.Equal(2, handler.Count(HttpMethod.Get, PayPalSamples.OrderPath));
    }

    /// <summary>Wrong credentials fail with the token endpoint's error name and the secret appears nowhere in the failure.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_ReportsRejectedCredentialsWithoutTheSecret()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"Client Authentication failed"}""");

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal("invalid_client", ex.ErrorName);
        Assert.DoesNotContain(GatewayHarness.ClientSecret, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Client Authentication failed", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A token answer without a token is a failure, not an empty bearer header.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RaisesWhenTheTokenAnswerHasNoToken()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, """{"expires_in":100}""");

        await Assert.ThrowsAsync<PayPalApiException>(() => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));
    }

    /// <summary>A success answer that is not JSON is a failure of the call.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RaisesOnAnUnreadableSuccessBody()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, "/v1/oauth2/token", HttpStatusCode.OK, PayPalSamples.Token);
        handler.Reply(HttpMethod.Get, PayPalSamples.OrderPath, HttpStatusCode.OK, "not json");

        var ex = await Assert.ThrowsAsync<PayPalApiException>(() => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(PayPalApiException.TransportFailure, ex.HttpStatus);
    }

    /// <summary>A refused or dropped connection is a transport failure that names no address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_ReportsADroppedConnectionAsATransportFailure()
    {
        var handler = new StubHttpMessageHandler(
            _ => throw new HttpRequestException("connection refused by api-m.paypal.com"));

        var ex = await Assert.ThrowsAsync<PayPalApiException>(
            () => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(PayPalApiException.TransportFailure, ex.HttpStatus);
        Assert.DoesNotContain("api-m.paypal.com", ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An answer larger than the limit is refused instead of being read into memory.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RefusesAnOversizedBody()
    {
        var handler = new StubHttpMessageHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = request,
            Content = new StringContent(new string('x', 2 * 1024 * 1024)),
        });

        var ex = await Assert.ThrowsAsync<PayPalApiException>(
            () => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(PayPalApiException.TransportFailure, ex.HttpStatus);
        Assert.IsType<PluginHttpException>(ex.InnerException);
        Assert.Equal(PluginHttpFault.TooLarge, ((PluginHttpException)ex.InnerException!).Fault);
    }

    /// <summary>An answer that came from another host than the one asked is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrderAsync_RefusesAnAnswerFromAnotherHost()
    {
        var handler = new StubHttpMessageHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://elsewhere.example/v1/oauth2/token"),
            Content = new StringContent(PayPalSamples.Token),
        });

        var ex = await Assert.ThrowsAsync<PayPalApiException>(
            () => CreateClient(handler).GetOrderAsync(PayPalSamples.OrderId, CancellationToken.None));

        Assert.Equal(PluginHttpFault.UnexpectedHost, ((PluginHttpException)ex.InnerException!).Fault);
    }

    /// <summary>A client that does not follow redirects, as the host gives it, passes the redirect contract.</summary>
    /// <returns>A task that completes when the check has run.</returns>
    [Fact]
    public async Task HostClient_DoesNotFollowRedirects()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }));
    }

    /// <summary>The options describe themselves without the secret, so a log line cannot leak it.</summary>
    [Fact]
    public void ClientOptions_ToStringHidesTheSecret()
    {
        var options = new PayPalClientOptions(PayPalMode.Live, "id-1", "super-secret");

        var text = options.ToString();

        Assert.DoesNotContain("super-secret", text, StringComparison.Ordinal);
        Assert.Contains("id-1", text, StringComparison.Ordinal);
    }

    /// <summary>The options refuse empty credentials.</summary>
    [Fact]
    public void ClientOptions_RefuseEmptyCredentials()
    {
        Assert.Throws<ArgumentException>(() => new PayPalClientOptions(PayPalMode.Sandbox, " ", "secret"));
        Assert.Throws<ArgumentException>(() => new PayPalClientOptions(PayPalMode.Sandbox, "id", ""));
    }
}
