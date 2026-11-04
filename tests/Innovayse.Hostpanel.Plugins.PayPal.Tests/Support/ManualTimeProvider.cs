namespace Innovayse.Hostpanel.Plugins.PayPal.Tests.Support;

/// <summary>A clock a test moves by hand, so token expiry can be tested without waiting.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    /// <summary>The moment the clock shows now.</summary>
    private DateTimeOffset _now;

    /// <summary>Initializes the clock.</summary>
    /// <param name="start">The moment it starts at.</param>
    public ManualTimeProvider(DateTimeOffset start)
    {
        _now = start;
    }

    /// <summary>Moves the clock forward.</summary>
    /// <param name="by">How far to move it.</param>
    public void Advance(TimeSpan by)
    {
        _now += by;
    }

    /// <summary>Gets the moment the clock shows.</summary>
    /// <returns>The current moment.</returns>
    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }
}
