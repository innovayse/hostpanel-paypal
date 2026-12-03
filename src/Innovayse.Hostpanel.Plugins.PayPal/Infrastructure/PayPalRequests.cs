using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Innovayse.Hostpanel.Plugins.PayPal.Domain;
using Innovayse.Hostpanel.Plugins.PayPal.Domain.Webhooks;
using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.PayPal.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to PayPal.</summary>
internal static class PayPalRequests
{
    /// <summary>The order intent: the money is captured as soon as the payer approves.</summary>
    private const string CaptureIntent = "CAPTURE";

    /// <summary>The shipping preference of a digital service: no address is asked for.</summary>
    private const string NoShipping = "NO_SHIPPING";

    /// <summary>The button label on PayPal's page that takes the payer straight to paying.</summary>
    private const string PayNow = "PAY_NOW";

    /// <summary>The vault instruction that stores the method only when the payment succeeded.</summary>
    private const string StoreOnSuccess = "ON_SUCCESS";

    /// <summary>The vault usage of a method the merchant charges later.</summary>
    private const string MerchantUsage = "MERCHANT";

    /// <summary>The vault customer type of a consumer, as opposed to a business.</summary>
    private const string ConsumerCustomer = "CONSUMER";

    /// <summary>The type of the token an approved setup token is exchanged from.</summary>
    private const string SetupTokenType = "SETUP_TOKEN";

    /// <summary>The reference id of the one purchase unit.</summary>
    private const string DefaultReferenceId = "default";

    /// <summary>The longest <c>invoice_id</c> PayPal accepts.</summary>
    private const int MaxInvoiceIdLength = 127;

    /// <summary>The longest <c>custom_id</c> PayPal accepts.</summary>
    private const int MaxCustomIdLength = 255;

    /// <summary>The longest purchase unit <c>description</c> PayPal accepts.</summary>
    private const int MaxDescriptionLength = 127;

    /// <summary>The longest <c>brand_name</c> PayPal accepts.</summary>
    private const int MaxBrandNameLength = 127;

    /// <summary>
    /// Builds the create-order body: an immediate capture of one purchase unit, paid on PayPal's own page, with the payer
    /// returned to the host's URL whether they approve or cancel (the host reads the outcome from the status, not from the URL).
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="brandName">The name to show on the checkout page; <see langword="null"/> for PayPal's default.</param>
    /// <returns>The JSON body.</returns>
    public static string CreateOrder(PaymentInstruction instruction, PayPalCurrency currency, string? brandName)
    {
        var experience = new JsonObject
        {
            ["shipping_preference"] = NoShipping,
            ["user_action"] = PayNow,
            ["return_url"] = instruction.ReturnUrl,
            ["cancel_url"] = instruction.ReturnUrl,
        };
        if (!string.IsNullOrWhiteSpace(brandName))
        {
            experience["brand_name"] = Truncate(brandName, MaxBrandNameLength);
        }

        if (PayPalLocales.Resolve(instruction.Language) is { } locale)
        {
            experience["locale"] = locale;
        }

        var unit = new JsonObject
        {
            ["reference_id"] = DefaultReferenceId,
            ["invoice_id"] = Truncate(instruction.OrderNumber, MaxInvoiceIdLength),
            ["custom_id"] = Truncate(instruction.OrderNumber, MaxCustomIdLength),
            ["amount"] = Money(currency, instruction.AmountMinor),
        };
        if (!string.IsNullOrWhiteSpace(instruction.Description))
        {
            unit["description"] = Truncate(instruction.Description, MaxDescriptionLength);
        }

        var paypal = new JsonObject { ["experience_context"] = experience };
        if (PayPalPayerEmail.Clean(instruction.PayerEmail) is { } email)
        {
            // Prefills the PayPal sign-in, so the payer does not type an address the host already has.
            paypal["email_address"] = email;
        }

        if (PayPalPayerName.Parse(instruction.PayerName) is { } name)
        {
            var wireName = new JsonObject { ["surname"] = name.Surname };
            if (name.GivenName is not null)
            {
                wireName["given_name"] = name.GivenName;
            }

            paypal["name"] = wireName;
        }

        if (PayPalBillingCountry.Clean(instruction.BillingCountry) is { } country)
        {
            // The country alone is a valid address for PayPal; it prefills the guest checkout.
            paypal["address"] = new JsonObject { ["country_code"] = country };
        }

        if (PayPalOrderItems.TryBuild(instruction.Lines, instruction.AmountMinor, currency) is { } items)
        {
            // PayPal requires the item total to equal the sum of the items, which TryBuild has already checked.
            unit["items"] = new JsonArray(items.Select(item => (JsonNode)Item(currency, item)).ToArray());
            unit["amount"] = new JsonObject
            {
                ["currency_code"] = currency.Alpha,
                ["value"] = PayPalCurrencies.ToValueText(instruction.AmountMinor, currency),
                ["breakdown"] = new JsonObject { ["item_total"] = Money(currency, instruction.AmountMinor) },
            };
        }

        if (instruction.SavePaymentMethod && PayPalVaultCustomerIds.IsValid(instruction.CustomerRef))
        {
            // Saved only when the payment succeeds, and only under the customer id the host got from EnsureCustomerAsync:
            // a token under a customer id the plugin could not list later would be a method nobody can charge.
            paypal["attributes"] = new JsonObject
            {
                ["customer"] = new JsonObject { ["id"] = instruction.CustomerRef },
                ["vault"] = new JsonObject
                {
                    ["store_in_vault"] = StoreOnSuccess,
                    ["usage_type"] = MerchantUsage,
                    ["customer_type"] = ConsumerCustomer,
                },
            };
        }

        var body = new JsonObject
        {
            ["intent"] = CaptureIntent,
            ["purchase_units"] = new JsonArray(unit),
            ["payment_source"] = new JsonObject { ["paypal"] = paypal },
        };
        return body.ToJsonString();
    }

    /// <summary>Builds the body that opens a vault session in which the payer approves saving a PayPal account.</summary>
    /// <param name="customerId">The vault customer id the saved account is kept under.</param>
    /// <param name="returnUrl">The address the payer is returned to, whether they approve or cancel.</param>
    /// <param name="brandName">The name to show on PayPal's page; <see langword="null"/> for PayPal's default.</param>
    /// <returns>The JSON body.</returns>
    public static string SetupToken(string customerId, string returnUrl, string? brandName)
    {
        var experience = new JsonObject
        {
            ["shipping_preference"] = NoShipping,
            ["return_url"] = returnUrl,
            ["cancel_url"] = returnUrl,
        };
        if (!string.IsNullOrWhiteSpace(brandName))
        {
            experience["brand_name"] = Truncate(brandName, MaxBrandNameLength);
        }

        return new JsonObject
        {
            ["customer"] = new JsonObject { ["id"] = customerId },
            ["payment_source"] = new JsonObject
            {
                ["paypal"] = new JsonObject
                {
                    ["usage_type"] = MerchantUsage,
                    ["customer_type"] = ConsumerCustomer,
                    ["experience_context"] = experience,
                },
            },
        }.ToJsonString();
    }

    /// <summary>Builds the body that turns an approved setup token into a payment token.</summary>
    /// <param name="setupTokenId">The approved setup token id.</param>
    /// <returns>The JSON body.</returns>
    public static string PaymentTokenFromSetup(string setupTokenId)
    {
        return new JsonObject
        {
            ["payment_source"] = new JsonObject
            {
                ["token"] = new JsonObject { ["id"] = setupTokenId, ["type"] = SetupTokenType },
            },
        }.ToJsonString();
    }

    /// <summary>
    /// Builds the body of an immediate capture charged to a saved PayPal account. The payer is not present: the order
    /// names the payment token and completes without an approval, unless PayPal asks the payer to confirm, in which case
    /// the return address is where the payer comes back to.
    /// </summary>
    /// <param name="paymentTokenId">The payment token id (the vault id).</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="invoiceReference">The host's invoice reference, kept on the order for the merchant's records.</param>
    /// <param name="returnUrl">The address the payer returns to after confirming, or <see langword="null"/> when the host sent none.</param>
    /// <returns>The JSON body.</returns>
    public static string VaultedOrder(
        string paymentTokenId, PayPalCurrency currency, long amountMinor, string invoiceReference, string? returnUrl)
    {
        var paypal = new JsonObject { ["vault_id"] = paymentTokenId };
        if (!string.IsNullOrWhiteSpace(returnUrl))
        {
            paypal["experience_context"] = new JsonObject
            {
                ["shipping_preference"] = NoShipping,
                ["return_url"] = returnUrl,
                ["cancel_url"] = returnUrl,
            };
        }

        return new JsonObject
        {
            ["intent"] = CaptureIntent,
            ["purchase_units"] = new JsonArray(new JsonObject
            {
                ["reference_id"] = DefaultReferenceId,
                ["invoice_id"] = Truncate(invoiceReference, MaxInvoiceIdLength),
                ["custom_id"] = Truncate(invoiceReference, MaxCustomIdLength),
                ["amount"] = Money(currency, amountMinor),
            }),
            ["payment_source"] = new JsonObject { ["paypal"] = paypal },
        }.ToJsonString();
    }

    /// <summary>Builds the refund body for a capture.</summary>
    /// <param name="currency">The currency of the capture.</param>
    /// <param name="amountMinor">The amount to refund, in minor units.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(PayPalCurrency currency, long amountMinor)
    {
        return new JsonObject { ["amount"] = Money(currency, amountMinor) }.ToJsonString();
    }

    /// <summary>
    /// Builds the signature verification body. The webhook event is written into it as the exact text that was received:
    /// PayPal checks the signature against those bytes, so parsing and re-serialising the event would break it.
    /// </summary>
    /// <param name="webhookId">The id of the webhook the delivery came from.</param>
    /// <param name="delivery">The delivery as received.</param>
    /// <returns>The JSON body.</returns>
    /// <exception cref="ArgumentException">The delivery body is not valid JSON.</exception>
    /// <exception cref="JsonException">The delivery body is not valid JSON.</exception>
    public static string VerifyWebhook(string webhookId, PayPalWebhookDelivery delivery)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("auth_algo", delivery.AuthAlgo);
            writer.WriteString("cert_url", delivery.CertUrl);
            writer.WriteString("transmission_id", delivery.TransmissionId);
            writer.WriteString("transmission_sig", delivery.TransmissionSig);
            writer.WriteString("transmission_time", delivery.TransmissionTime);
            writer.WriteString("webhook_id", webhookId);
            writer.WritePropertyName("webhook_event");
            writer.WriteRawValue(delivery.Body);
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Builds one order item.</summary>
    /// <param name="currency">The currency of the order.</param>
    /// <param name="item">The item.</param>
    /// <returns>The JSON object, with the quantity as the string PayPal takes.</returns>
    private static JsonObject Item(PayPalCurrency currency, PayPalOrderItem item)
    {
        return new JsonObject
        {
            ["name"] = item.Name,
            ["quantity"] = item.Quantity.ToString(CultureInfo.InvariantCulture),
            ["unit_amount"] = Money(currency, item.UnitAmountMinor),
        };
    }

    /// <summary>Builds a PayPal money object.</summary>
    /// <param name="currency">The currency.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The JSON object.</returns>
    private static JsonObject Money(PayPalCurrency currency, long amountMinor)
    {
        return new JsonObject
        {
            ["currency_code"] = currency.Alpha,
            ["value"] = PayPalCurrencies.ToValueText(amountMinor, currency),
        };
    }

    /// <summary>Cuts a text to a length limit; PayPal rejects an over-long field instead of cutting it.</summary>
    /// <param name="value">The text.</param>
    /// <param name="maxLength">The longest allowed length.</param>
    /// <returns>The text, shortened when needed.</returns>
    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
