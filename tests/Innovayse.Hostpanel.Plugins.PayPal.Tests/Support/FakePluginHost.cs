using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A stand-in for the host facts a call carries (not sealed, so a test host can add a capability on top): a
/// callback never reads them, so every member refuses, and a test fails loudly if the plugin ever starts to.</summary>
internal class FakePluginHost : IPluginHostApi
{
    /// <inheritdoc/>
    public Task<PluginClientProfile?> GetProfileAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<IReadOnlyList<PluginClientService>> ListServicesAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<IReadOnlyList<PluginClientInvoice>> ListInvoicesAsync(CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<PluginSshAccess> IssueSshAccessAsync(int serviceId, string label, CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task RevokeSshAccessAsync(int serviceId, Guid keyId, CancellationToken ct) => throw new NotSupportedException();
}
