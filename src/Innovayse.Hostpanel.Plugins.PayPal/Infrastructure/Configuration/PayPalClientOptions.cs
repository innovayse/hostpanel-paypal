using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure.Configuration;

/// <summary>The environment and the REST app credentials a <see cref="PayPalApiClient"/> calls PayPal with.</summary>
internal sealed class PayPalClientOptions
{
    /// <summary>Initializes the options.</summary>
    /// <param name="mode">Which PayPal environment to call.</param>
    /// <param name="clientId">The client id of the REST app.</param>
    /// <param name="clientSecret">The secret of the REST app.</param>
    /// <exception cref="ArgumentException"><paramref name="clientId"/> or <paramref name="clientSecret"/> is empty.</exception>
    public PayPalClientOptions(PayPalMode mode, string clientId, string clientSecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientSecret);

        Mode = mode;
        ClientId = clientId;
        ClientSecret = clientSecret;
    }

    /// <summary>Tells whether another set of options would call PayPal the same way, so a client built for it can be reused.</summary>
    /// <param name="other">The other options.</param>
    /// <returns><see langword="true"/> when the environment, client id and secret are all equal.</returns>
    public bool SameAs(PayPalClientOptions other)
    {
        return Mode == other.Mode
            && string.Equals(ClientId, other.ClientId, StringComparison.Ordinal)
            && string.Equals(ClientSecret, other.ClientSecret, StringComparison.Ordinal);
    }

    /// <summary>Gets which PayPal environment to call.</summary>
    public PayPalMode Mode { get; }

    /// <summary>Gets the client id of the REST app.</summary>
    public string ClientId { get; }

    /// <summary>Gets the secret of the REST app; never written to a log or an exception message.</summary>
    public string ClientSecret { get; }

    /// <summary>Describes the options without the secret, so a log line or a failed assertion cannot leak it.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"PayPalClientOptions {{ Mode = {Mode}, ClientId = {ClientId}, ClientSecret = *** }}";
    }
}
