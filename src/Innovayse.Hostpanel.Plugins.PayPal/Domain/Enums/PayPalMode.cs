namespace Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;

/// <summary>
/// Which PayPal environment the plugin talks to, the <c>mode</c> setting. Values start at 1; 0 is not a mode.
/// </summary>
internal enum PayPalMode
{
    /// <summary>PayPal's test environment: sandbox accounts, no real money.</summary>
    Sandbox = 1,

    /// <summary>PayPal's production environment: live accounts and real money.</summary>
    Live = 2,
}
