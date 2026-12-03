using Hostpanel.Sdk.Plugins.Store;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>
/// Keeps the few facts PayPal cannot be asked for in the plugin's own store: which order a stored charge made, which
/// payment token a save-method session produced, and which saved account a customer made the default. Every marker that
/// is only a memory of a past call expires, so the store's key quota never fills with them.
/// </summary>
internal sealed class PayPalMarkerStore
{
    /// <summary>How long a marker of a charge or a save-method session is kept: the longest the store allows, well past any retry of the host.</summary>
    private static readonly TimeSpan MarkerRetention = PluginStoreLimits.MaxTimeToLive;

    /// <summary>The host's plugin store, scoped to the plugin alone.</summary>
    private readonly IPluginStore _store;

    /// <summary>Structured logger; it never receives a key or a value.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PayPalMarkerStore"/> class.</summary>
    /// <param name="store">The host's plugin store, scoped to the plugin alone.</param>
    /// <param name="logger">Structured logger.</param>
    public PayPalMarkerStore(IPluginStore store, ILogger logger)
    {
        _store = store;
        _logger = logger;
    }

    /// <summary>Reads a marker.</summary>
    /// <param name="key">The store key; it is checked against the store's key rules.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The value, or <see langword="null"/> when there is no marker.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid store key.</exception>
    public async Task<string?> GetAsync(string key, CancellationToken ct)
    {
        EnsureValid(key);
        return await _store.GetAsync(key, ct);
    }

    /// <summary>
    /// Writes a marker that expires, replacing an earlier one. A full store, or a host whose store cannot expire a key,
    /// never fails the call that is being remembered: the money has moved already, so the worst case is a lookup that finds
    /// nothing, which the idempotency key of PayPal's own call still covers.
    /// </summary>
    /// <param name="key">The store key; it is checked against the store's key rules.</param>
    /// <param name="value">The text to keep.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the marker was written.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid store key.</exception>
    public async Task<bool> RememberAsync(string key, string value, CancellationToken ct)
    {
        EnsureValid(key);
        try
        {
            if (_store is IPluginStoreAdvanced advanced)
            {
                await advanced.SetAsync(key, value, MarkerRetention, ct);
            }
            else
            {
                await _store.SetAsync(key, value, ct);
            }

            return true;
        }
        catch (PluginStoreQuotaException)
        {
            _logger.LogWarning("The plugin store is full, so a PayPal marker was not recorded");
            return false;
        }
    }

    /// <summary>Writes a marker that stays until it is replaced or removed, such as the default account of a customer. A full store is raised, since the caller asked for the change.</summary>
    /// <param name="key">The store key; it is checked against the store's key rules.</param>
    /// <param name="value">The text to keep.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the value is saved.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid store key.</exception>
    /// <exception cref="PluginStoreQuotaException">The store holds the most keys it may.</exception>
    public async Task SetAsync(string key, string value, CancellationToken ct)
    {
        EnsureValid(key);
        await _store.SetAsync(key, value, ct);
    }

    /// <summary>Removes a marker.</summary>
    /// <param name="key">The store key; it is checked against the store's key rules.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the marker is gone.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid store key.</exception>
    public async Task RemoveAsync(string key, CancellationToken ct)
    {
        EnsureValid(key);
        await _store.RemoveAsync(key, ct);
    }

    /// <summary>Refuses a key the host's store would refuse, so a mistake shows in a test and not as a failure in production.</summary>
    /// <param name="key">The key.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is not a valid store key.</exception>
    private static void EnsureValid(string key)
    {
        if (!PluginStoreKeys.IsValidKey(key))
        {
            throw new ArgumentException("The marker key is not a valid plugin store key.", nameof(key));
        }
    }
}
