using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;
using Innovayse.Hostpanel.Plugins.PayPal.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.PayPal.Application;

/// <summary>
/// Saving a PayPal account and charging it later without the payer, on PayPal's Vault v3 API. The host keeps consent and
/// the renewal policy; this class holds the PayPal part: a vault customer id made from the host's client reference, a
/// setup token the payer approves on PayPal's page, a payment token that stands for the saved account, and an order that
/// names the payment token and captures at once.
/// </summary>
/// <remarks>
/// PayPal has no lookup of an order by the key it was created with, so the order of every charge is remembered in the
/// plugin store under the host's idempotency key. The key is also the <c>PayPal-Request-Id</c> of the charge, so a retry
/// after a crash that lost the memory still gets the first order back from PayPal and never charges twice.
/// </remarks>
internal sealed class PayPalStoredCredentials
{
    /// <summary>The prefix of the store key that remembers the order of a charge.</summary>
    private const string ChargeKeyPrefix = "paypal:charge:";

    /// <summary>The prefix of the store key that remembers the payment token a save-method session produced.</summary>
    private const string SessionKeyPrefix = "paypal:session:";

    /// <summary>The prefix of the store key that holds the default saved account of a customer.</summary>
    private const string DefaultKeyPrefix = "paypal:default:";

    /// <summary>The display name of a saved PayPal account; the account's address is personal data and is not shown.</summary>
    private const string MethodBrand = "PayPal";

    /// <summary>Reads PayPal's current settings and gives the client that talks to PayPal.</summary>
    private readonly Func<IPayPalApi> _client;

    /// <summary>Reads the currency the plugin charges in.</summary>
    private readonly Func<PayPalCurrency> _currency;

    /// <summary>Reads the brand name shown on PayPal's page, or <see langword="null"/>.</summary>
    private readonly Func<string?> _brandName;

    /// <summary>Reads an order and captures it when the payer approved it; the same step a payment's return runs.</summary>
    private readonly Func<string, CancellationToken, Task<PayPalSettlement>> _settle;

    /// <summary>The memory of charges, sessions and default accounts.</summary>
    private readonly PayPalMarkerStore _markers;

    /// <summary>Structured logger; it never receives a token, an address or a customer reference.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PayPalStoredCredentials"/> class.</summary>
    /// <param name="client">Gives the client for the current settings.</param>
    /// <param name="currency">Reads the currency the plugin charges in.</param>
    /// <param name="brandName">Reads the brand name shown on PayPal's page, or <see langword="null"/>.</param>
    /// <param name="settle">Reads an order and captures it when approved, as a payment's return does.</param>
    /// <param name="markers">The memory of charges, sessions and default accounts.</param>
    /// <param name="logger">Structured logger.</param>
    public PayPalStoredCredentials(
        Func<IPayPalApi> client,
        Func<PayPalCurrency> currency,
        Func<string?> brandName,
        Func<string, CancellationToken, Task<PayPalSettlement>> settle,
        PayPalMarkerStore markers,
        ILogger logger)
    {
        _client = client;
        _currency = currency;
        _brandName = brandName;
        _settle = settle;
        _markers = markers;
        _logger = logger;
    }

    /// <summary>Makes the vault customer id of a client. PayPal has no call that creates a customer: the id is the one the saved accounts are kept under.</summary>
    /// <param name="context">The host's client reference.</param>
    /// <returns>The same customer for the same client reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public CredentialCustomerResult EnsureCustomer(CredentialCustomerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The client's e-mail address and name are not sent: the vault customer record holds neither.
        return new CredentialCustomerResult(PayPalVaultCustomerIds.For(context.ClientReference));
    }

    /// <summary>Opens the session in which the payer approves saving a PayPal account.</summary>
    /// <param name="context">The customer and the address the payer returns to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A redirect session; the payer is sent to a PayPal page.</returns>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made, or the return address is not an absolute https address.</exception>
    /// <exception cref="InvalidOperationException">PayPal named no PayPal page to send the payer to.</exception>
    public async Task<SaveMethodSession> BeginSaveMethodAsync(SaveMethodContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireCustomer(context.CustomerRef);
        if (!IsHttpsAddress(context.ReturnUrl))
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(context));
        }

        var setup = await _client().CreateSetupTokenAsync(
            context.CustomerRef, context.ReturnUrl, _brandName(), PayPalRequestIds.ForSetupToken(), ct);

        // The payer is sent to whatever address PayPal names; only a PayPal address may be handed to the host.
        if (string.IsNullOrEmpty(setup.Id) || !PayPalHosts.IsPayPalHttpsUrl(setup.ApprovalUrl))
        {
            throw new InvalidOperationException("PayPal: the save-method session has no PayPal page to send the payer to.");
        }

        return new SaveMethodSession(setup.Id, SaveMethodMode.Redirect, null, setup.ApprovalUrl);
    }

    /// <summary>
    /// Finishes a session: an approved setup token is exchanged for a payment token, once. A session called again answers
    /// the same account, from the memory of the first call or from PayPal's own idempotent exchange.
    /// </summary>
    /// <param name="sessionId">The setup token id the session carries.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The saved account; <c>Saved = false</c> for a session the payer abandoned, one PayPal no longer knows or one never approved.</returns>
    /// <exception cref="ArgumentException"><paramref name="sessionId"/> is empty.</exception>
    public async Task<SavedMethodResult> CompleteSaveMethodAsync(string sessionId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var client = _client();
        var memoryKey = SessionKeyPrefix + Digest(sessionId);

        if (await _markers.GetAsync(memoryKey, ct) is { Length: > 0 } rememberedTokenId)
        {
            var remembered = await client.GetPaymentTokenAsync(rememberedTokenId, ct);
            return remembered?.Id is null ? NotSaved() : Saved(remembered.Id);
        }

        var setup = await client.GetSetupTokenAsync(sessionId, ct);
        if (setup is null || PayPalWire.Parse(setup.Status, PayPalSetupTokenStatus.Unknown) != PayPalSetupTokenStatus.Approved)
        {
            return NotSaved();
        }

        var token = await client.CreatePaymentTokenAsync(sessionId, PayPalRequestIds.ForPaymentToken(sessionId), ct);
        if (string.IsNullOrEmpty(token.Id))
        {
            throw new InvalidOperationException("PayPal: the saved account has no id.");
        }

        await _markers.RememberAsync(memoryKey, token.Id, ct);
        return Saved(token.Id);
    }

    /// <summary>Charges a saved PayPal account. A refusal is an outcome; only a charge whose result is unknown raises.</summary>
    /// <param name="instruction">The customer, the saved account, the amount and the idempotency key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>How the charge ended.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not above zero.</exception>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made.</exception>
    public async Task<StoredChargeResult> ChargeAsync(StoredChargeInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        if (instruction.AmountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(instruction), instruction.AmountMinor, "A charge amount must be positive.");
        }

        RequireCustomer(instruction.CustomerRef);
        var currency = PayPalCurrencies.FromNumeric(instruction.Currency);
        if (currency is null || !string.Equals(currency.Alpha, _currency().Alpha, StringComparison.Ordinal))
        {
            _logger.LogWarning("A stored charge was refused: its currency is not the one the plugin charges in");
            return Declined();
        }

        var client = _client();

        // The account is charged only when PayPal says it belongs to this customer, so a method reference of another
        // client, mistaken or forged, never moves that client's money.
        var token = await client.GetPaymentTokenAsync(instruction.MethodRef, ct);
        if (token is null || !string.Equals(token.CustomerId, instruction.CustomerRef, StringComparison.Ordinal))
        {
            _logger.LogWarning("A stored charge was refused: the saved account is unknown or belongs to another customer");
            return Declined();
        }

        var returnUrl = IsHttpsAddress(instruction.ReturnUrl) ? instruction.ReturnUrl : null;
        var order = await client.ChargePaymentTokenAsync(
            instruction.MethodRef,
            currency,
            instruction.AmountMinor,
            instruction.InvoiceReference,
            returnUrl,
            PayPalRequestIds.ForVaultCharge(instruction.IdempotencyKey),
            ct);
        if (order is null)
        {
            return Declined();
        }

        if (string.IsNullOrEmpty(order.Id))
        {
            throw new InvalidOperationException("PayPal: the charge has no order id.");
        }

        await _markers.RememberAsync(ChargeKey(instruction.CustomerRef, instruction.IdempotencyKey), order.Id, ct);
        return ToResult(PayPalOrderStatusMapper.Map(order, order.Id, _logger), ActionUrlOf(order));
    }

    /// <summary>Answers whether a key ever charged and how that charge stands; an order the payer approved meanwhile is captured here.</summary>
    /// <param name="customerRef">The customer the charge was made for.</param>
    /// <param name="idempotencyKey">The key the charge was made with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The lookup; <c>Found = false</c> when the plugin has no memory of a charge under the key.</returns>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made, or the key is empty.</exception>
    public async Task<StoredChargeLookup> FindChargeAsync(string customerRef, string idempotencyKey, CancellationToken ct)
    {
        RequireCustomer(customerRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        if (await _markers.GetAsync(ChargeKey(customerRef, idempotencyKey), ct) is not { Length: > 0 } orderId)
        {
            return new StoredChargeLookup(false, null, null, null, null, null);
        }

        var settlement = await _settle(orderId, ct);
        var result = ToResult(settlement.Status, settlement.ActionUrl);
        return new StoredChargeLookup(true, result.Outcome, result.TransactionId, result.AmountMinor, result.Currency, result.ActionUrl);
    }

    /// <summary>Lists the customer's saved PayPal accounts, live from PayPal.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accounts; the default one flagged. PayPal has no default of its own, so it is the one the host chose, else the first.</returns>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made.</exception>
    public async Task<IReadOnlyList<SavedMethod>> ListMethodsAsync(string customerRef, CancellationToken ct)
    {
        RequireCustomer(customerRef);
        var tokens = await _client().ListPaymentTokensAsync(customerRef, ct);
        var chosen = await _markers.GetAsync(DefaultKeyPrefix + customerRef, ct);
        var defaultId = tokens.Any(t => t.Id == chosen) ? chosen : tokens.FirstOrDefault()?.Id;
        return tokens.Select(t => Method(t.Id!, t.Id == defaultId)).ToList();
    }

    /// <summary>Makes a saved account the customer's default. PayPal has no such setting, so the choice is kept in the plugin store.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="methodRef">The saved account to make the default.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the default is set.</returns>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made, or the method is empty.</exception>
    /// <exception cref="InvalidOperationException">The account is not one of the customer's.</exception>
    public async Task SetDefaultMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireCustomer(customerRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodRef);
        var tokens = await _client().ListPaymentTokensAsync(customerRef, ct);
        if (!tokens.Any(t => t.Id == methodRef))
        {
            throw new InvalidOperationException("PayPal: the saved account does not belong to the customer.");
        }

        await _markers.SetAsync(DefaultKeyPrefix + customerRef, methodRef, ct);
    }

    /// <summary>Deletes a saved account at PayPal; an account PayPal no longer knows is already removed.</summary>
    /// <param name="customerRef">The customer reference.</param>
    /// <param name="methodRef">The saved account to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the account is gone.</returns>
    /// <exception cref="ArgumentException">The customer reference is not one this plugin made, or the method is empty.</exception>
    /// <exception cref="InvalidOperationException">The account belongs to another customer.</exception>
    public async Task RemoveMethodAsync(string customerRef, string methodRef, CancellationToken ct)
    {
        RequireCustomer(customerRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodRef);
        var client = _client();
        var token = await client.GetPaymentTokenAsync(methodRef, ct);
        if (token is null)
        {
            return;
        }

        if (!string.Equals(token.CustomerId, customerRef, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("PayPal: the saved account does not belong to the customer.");
        }

        await client.DeletePaymentTokenAsync(methodRef, ct);
        if (await _markers.GetAsync(DefaultKeyPrefix + customerRef, ct) == methodRef)
        {
            await _markers.RemoveAsync(DefaultKeyPrefix + customerRef, ct);
        }
    }

    /// <summary>
    /// Describes a saved PayPal account to the host. It has no card brand, digits or expiry, and its address is personal data
    /// the host does not need, so it is a wallet that never expires.
    /// </summary>
    /// <param name="paymentTokenId">The payment token id, the method reference.</param>
    /// <param name="isDefault">Whether the account is the customer's default.</param>
    /// <returns>The saved method.</returns>
    public static SavedMethod Method(string paymentTokenId, bool isDefault)
    {
        return new SavedMethod(paymentTokenId, MethodBrand, null, 0, 0, isDefault) { Kind = SavedMethodKind.Wallet };
    }

    /// <summary>Turns the state of a charge's order into the outcome the host understands.</summary>
    /// <param name="status">The order's status as the plugin reads it.</param>
    /// <param name="actionUrl">The PayPal page the payer has to open, or <see langword="null"/>.</param>
    /// <returns>The outcome. A reversed charge is declined: the money did not stay.</returns>
    private static StoredChargeResult ToResult(GatewayPaymentStatus status, string? actionUrl)
    {
        return status.State switch
        {
            GatewayPaymentState.Paid => new StoredChargeResult(
                StoredChargeOutcome.Succeeded, status.TransactionId, status.AmountMinor, status.Currency, null),
            GatewayPaymentState.Declined or GatewayPaymentState.Reversed => Declined(),
            GatewayPaymentState.Pending when actionUrl is not null =>
                new StoredChargeResult(StoredChargeOutcome.ActionRequired, null, null, null, actionUrl),
            GatewayPaymentState.Pending => new StoredChargeResult(StoredChargeOutcome.Pending, null, null, null, null),
            _ => throw new InvalidOperationException("PayPal: the charge is in a state this plugin does not know."),
        };
    }

    /// <summary>Finds the PayPal page a payer has to open before an order can go on.</summary>
    /// <param name="order">The order PayPal answered with.</param>
    /// <returns>The page, only when the order waits for the payer and the address is PayPal's; otherwise <see langword="null"/>.</returns>
    private static string? ActionUrlOf(PayPalOrder order)
    {
        return PayPalWire.Parse(order.Status, PayPalOrderStatus.Unknown) == PayPalOrderStatus.PayerActionRequired
            && PayPalHosts.IsPayPalHttpsUrl(order.ApprovalUrl)
                ? order.ApprovalUrl
                : null;
    }

    /// <summary>Builds the answer of a charge PayPal did not take.</summary>
    /// <returns>A declined outcome.</returns>
    private static StoredChargeResult Declined()
    {
        return new StoredChargeResult(StoredChargeOutcome.Declined, null, null, null, null);
    }

    /// <summary>Builds the answer for a session that stored nothing.</summary>
    /// <returns>An unsaved result.</returns>
    private static SavedMethodResult NotSaved()
    {
        return new SavedMethodResult(false, null);
    }

    /// <summary>Builds the answer for a session that stored an account.</summary>
    /// <param name="paymentTokenId">The payment token id.</param>
    /// <returns>The saved result.</returns>
    private static SavedMethodResult Saved(string paymentTokenId)
    {
        return new SavedMethodResult(true, Method(paymentTokenId, false));
    }

    /// <summary>Builds the store key that remembers the order of a charge; it holds a digest, so it is always a valid key.</summary>
    /// <param name="customerRef">The customer the charge was made for.</param>
    /// <param name="idempotencyKey">The host's key.</param>
    /// <returns>The key. It includes the customer, so one customer can never read the charge of another.</returns>
    private static string ChargeKey(string customerRef, string idempotencyKey)
    {
        return ChargeKeyPrefix + Digest(customerRef + "\n" + idempotencyKey);
    }

    /// <summary>Refuses a customer reference this plugin did not make, so it can never change what a PayPal call asks for.</summary>
    /// <param name="customerRef">The reference.</param>
    /// <exception cref="ArgumentException">The reference is not a valid vault customer id.</exception>
    private static void RequireCustomer(string customerRef)
    {
        if (!PayPalVaultCustomerIds.IsValid(customerRef))
        {
            throw new ArgumentException("The customer reference is not a PayPal vault customer id.", nameof(customerRef));
        }
    }

    /// <summary>Tells whether a text is an absolute https address.</summary>
    /// <param name="url">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an absolute https address.</returns>
    private static bool IsHttpsAddress(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    /// <summary>Hashes a text to lower-case hexadecimal, for a store key made of text the store would not accept.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The 64 character SHA-256 digest.</returns>
    private static string Digest(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
