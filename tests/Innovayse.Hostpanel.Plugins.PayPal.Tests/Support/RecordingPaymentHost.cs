using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A host that also offers <see cref="IPluginHostPaymentApi"/>: it records the orders the plugin asked it to
/// read, or fails the request when told to.</summary>
internal sealed class RecordingPaymentHost : FakePluginHost, IPluginHostPaymentApi
{
    /// <summary>Gets the gateway order ids the plugin asked the host to read, in order.</summary>
    public List<string> RequestedOrders { get; } = new();

    /// <summary>Gets or sets whether the request fails with an exception, as a host that is down would.</summary>
    public bool Fails { get; set; }

    /// <inheritdoc/>
    public Task RequestOrderReadAsync(string gatewayOrderId, CancellationToken ct)
    {
        if (Fails)
        {
            throw new InvalidOperationException("The host is not available.");
        }

        RequestedOrders.Add(gatewayOrderId);
        return Task.CompletedTask;
    }
}
