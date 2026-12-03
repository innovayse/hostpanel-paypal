# Hostpanel PayPal plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[PayPal on the plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/paypal) |
[Discord](https://discord.gg/NfqTkyTgD)

**Where to get it.** This plugin has its own page on the [plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/paypal). **Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), published by Innovayse. Clients pay an invoice on PayPal's own
checkout page; the plugin captures the payment, reports its state to the host and refunds it on request. It is an
external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `paypal`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | PayPal API | Notes |
|---|---|---|
| Start a payment | `POST /v2/checkout/orders` | Intent `CAPTURE`, one purchase unit, `PAY_NOW`. The payer is redirected to the `payer-action` link (or `approve` for older answers). Only a `paypal.com` address is ever returned to the host. The return address must be an absolute `https` address. The idempotency key is a digest of the order number, amount, currency and return address, so a retry cannot create a second order and a changed request never gets an earlier order back. The OAuth access token is requested once and reused until it expires. |
| Read the status | `GET /v2/checkout/orders/{id}` | Only reads, so it never moves money: pending until the payer approves, and an approved order stays pending until the return step captures it. A completed capture is `Paid` with the capture id as transaction id and the captured amount and currency, which the host compares with the invoice. A capture without a positive amount, a currency PayPal settles in or an id, and an order whose id is not the one asked for, stay pending with a warning. |
| Capture on return | `GET` order, then `POST /v2/checkout/orders/{id}/capture` | `CompleteAsync` (`IPaymentReturnPlugin`, the `paymentReturn` capability) is the step that takes the money, called by the host when the payer comes back. An approved order is captured with a stable `PayPal-Request-Id`; one captured earlier, or captured meanwhile, is read and not captured twice; a funding source PayPal declines is `Declined`. The `token` and `PayerID` the payer's browser brings back are not read: the order captured is the one the host stored. |
| Connection check | `POST /v1/oauth2/token` | `IPluginStatus` asks PayPal for a fresh access token with the saved credentials for the admin's Test connection: healthy when accepted and a webhook id is saved, degraded without a webhook id, unavailable when the credentials, the mode or PayPal fail. The report is a fixed sentence. |
| Refund | `POST /v2/payments/captures/{id}/refund`, after a `GET` of the order when the host passes no transaction id | Full or partial, in the capture's currency (the configured currency when the host passes the capture id). The host's refund id is the `PayPal-Request-Id`, so a retry cannot refund twice (see "Refunds and cancelling"). A `FAILED` or `CANCELLED` refund is raised, never reported as done. A `PENDING` refund is accepted. |
| Receive a webhook | `POST /v1/notifications/verify-webhook-signature` | Delivered by the host to the plugin's callback route; see "Webhooks" below. |

Status mapping: order `COMPLETED` with capture `COMPLETED` or `PARTIALLY_REFUNDED` is paid; capture `PENDING` and every
unfinished or unknown status is pending; `VOIDED` orders and `DECLINED` or `FAILED` captures are declined.
A fully `REFUNDED` capture is pending, not declined: the SDK has no refunded state, and declined would tell the host the session is dead so another payment may open against money that was taken and returned. An unknown status can never count as paid. An order id PayPal does not know is declined; a PayPal outage is raised so
the host asks again.

Amounts: the host's minor units are converted with the currency's ISO 4217 exponent. HUF and TWD take whole units only
on PayPal, so an amount with a fraction there is refused instead of rounded into a different charge.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `client_id` | text | yes | Client id of the REST app from the PayPal developer dashboard. |
| `client_secret` | secret | yes | Secret of the same app. Stored encrypted by the host and never logged. |
| `mode` | select: `sandbox`, `live` | yes | Environment. An empty value is refused, and so is any other value: the plugin fails closed, so a blank setting never quietly means the test environment and a typo cannot reach live money. |
| `currency` | select (24 PayPal currencies) | yes | The one currency the plugin charges in. The host offers PayPal only for invoices in this currency. |
| `webhook_id` | text | no | Id of the webhook registered with PayPal; needed only to verify webhook deliveries. |
| `brand_name` | text | no | Name shown on the PayPal checkout page. |

Use sandbox credentials while the mode is `sandbox` and live credentials with `live`; PayPal issues separate apps for each.

## Webhooks

The plugin declares one callback route in `plugin.json` (`api.callbacks`, with the `endpoints` capability) and receives it
through `IPluginEndpoints`. In the PayPal developer dashboard add a webhook to the REST app with this URL, replacing the
host name with your panel's, subscribe it to `PAYMENT.CAPTURE.COMPLETED`, `PAYMENT.CAPTURE.PENDING`,
`PAYMENT.CAPTURE.DENIED`, `PAYMENT.CAPTURE.REFUNDED`, `PAYMENT.CAPTURE.REVERSED`, `CUSTOMER.DISPUTE.CREATED`, `CUSTOMER.DISPUTE.UPDATED` and `CUSTOMER.DISPUTE.RESOLVED`, and paste the webhook id PayPal shows
into the `webhook_id` setting:

```text
https://<your panel>/api/plugins/paypal/callback/webhook
```

(`/api/plugins/{id}/callback/<path>`, with the plugin id `paypal` and the path `/webhook`.)

What the plugin does with a delivery:

- It sends the five `PAYPAL-*` headers (read without regard to case) and the unmodified body to
  `/v1/notifications/verify-webhook-signature` together with the webhook id, and only `verification_status: SUCCESS`
  counts. Missing headers, a certificate URL that is not an `https` PayPal address, a body that is not JSON and every other
  answer are rejections, answered `400` as plain text. The event is written into the verify request byte for byte as
  received, because PayPal checks the signature against those bytes. With no `webhook_id` saved every delivery is answered
  `400`.
- When PayPal cannot be asked (an outage, a credential problem) the delivery is neither confirmed nor rejected, so the
  answer is `500` and PayPal sends it again.
- A confirmed event is recorded once in the plugin store under its event id, with the event type and the payment state it
  implies, through one atomic write with a time to live of seven days, so old markers expire instead of filling the store's
  1000 key quota. A redelivery of the same event is answered `200` and changes nothing. When the host's store cannot expire
  keys, or its quota is full, the event is still answered `200` and logged but not recorded, with a warning.
- Disputes, reversals and denied captures are logged as warnings with the event id and the reason code PayPal gives (kept only
  when it is a plain upper case code), since the SDK gives the plugin no way to hand them to the host. A pending capture
  carries its reason (for example `ECHECK`) in the raw status of the order read.
- An event type the plugin does not act on is answered `200`, so PayPal does not keep retrying it.
- The SDK gives a callback no way to settle a payment, so the webhook never decides a payment's state. Payments settle
  through `GetStatusAsync` (after `CompleteAsync` on return), which the host's reconciliation polls and which always reads PayPal's own state.

The webhook is handled by `PayPalWebhookEndpoint`, an internal type of the plugin; it reads only what it records and logs (event id, type, order id, the state the event implies and a plain reason code).

When a verified capture event names its order, the endpoint also asks the host to read that order now (`IPluginHostPaymentApi.RequestOrderReadAsync`). It is a hint the host may ignore: the plugin never marks a payment paid itself, a host without the capability or one that fails the request changes nothing in the answer to PayPal, a redelivered event does not ask twice, and disputes, which name no order, are only logged.

## Refunds and cancelling

The host calls `RefundAsync(RefundInstruction)`. Its `RefundId` is sent to PayPal as the `PayPal-Request-Id`
(`hostpanel-refund-<RefundId>`), so a retried refund returns the first refund instead of making a second one. A retry of a
refund that already took the whole capture still reaches PayPal with the same id, so it gets the first answer back. The
overload without a refund id keeps a fresh request id on every call.

When the host passes the transaction id it recorded for the payment (`RefundInstruction.TransactionId`, the capture id this plugin reported when the payment was paid), that capture is refunded directly and the order is not read. For a payment recorded without one, or on a host that does not fill it, the plugin reads the order and finds the capture as before.

The plugin does not implement `IPaymentCancelPlugin`. Orders are created with the `CAPTURE` intent, and PayPal has no void
for an order that was not captured; a void exists only for an authorization, which this plugin never makes. An order the
payer never approves lapses on PayPal's side without a call, and an order that was captured is undone by a refund. The host
therefore never asks this plugin to cancel.

## The payer's e-mail address

When the host passes the payer's e-mail address (`PaymentInstruction.PayerEmail`), it goes to PayPal as `payment_source.paypal.email_address` and prefills the PayPal sign-in. An address without an at sign, with white space, or longer than 254 characters is dropped instead of making PayPal refuse the order. A changed address is a new `PayPal-Request-Id`, since PayPal refuses one id used with another body.

## The payer's name, country and the invoice lines

When the host passes them, `PaymentInstruction.PayerName` and `BillingCountry` go to `payment_source.paypal` as `name` (the last word is the surname, the rest the given name, a single word a surname only) and `address.country_code`, and prefill the PayPal checkout. A value PayPal would refuse (a blank name, a name part over 140 characters, a country that is not two letters) is dropped. Both are part of the create order `PayPal-Request-Id`. The phone number, tax id and due date are not sent (see the changelog).

`PaymentInstruction.Lines` become `purchase_units[0].items` with `amount.breakdown.item_total`, but only when every line has a name, a whole quantity above zero and a price PayPal can write, and the lines add up to the amount charged exactly. Otherwise the order carries its single description, since PayPal refuses an item total that is not the exact sum of the items and the plugin never invents a breakdown.

## Not covered

Waiting for an SDK change: reacting to disputes, reversals and refunds in the host (a refunded, reversed and disputed payment state, or a plugin-raised payment event), a shared header and plain text reply helper for callbacks, and host support for the `Redirect` reply and browser step pages. Not done because they need a live account, a host screen or an owner decision: saving a PayPal account for renewals (Vault v3 mapped to `IStoredCredentialPlugin`), the Disputes API (`/v1/customer/disputes`), settlement reconciliation through `/v1/reporting/transactions`, and `intent=AUTHORIZE` for holds.

## Install

1. Download the signed ZIP from the plugin page on the [plugin marketplace](https://plugins-hostpanel.innovayse.com/plugins/paypal) and check it against the `.sha256` file.
2. Add the public key of the release to the host: `PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey` (the key id and public key are published with the download). A package
   signed with an unknown key is refused with `PLUGIN_SIGNATURE_KEY_UNKNOWN`.
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the PayPal card, enter the credentials, choose sandbox first, save and enable.

## Testing against the sandbox

Needs a PayPal developer account with a sandbox REST app and a sandbox personal (buyer) account. Set `mode` to `sandbox`,
create an invoice in the configured currency, pay it with the sandbox buyer, return to the panel, and check that the invoice
is paid and the Gateway Transaction Log shows the capture id. Then refund from the admin invoice and check the refund in the
sandbox dashboard.

## Development

```bash
dotnet restore Innovayse.Hostpanel.Plugins.PayPal.sln
dotnet build Innovayse.Hostpanel.Plugins.PayPal.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.PayPal.sln -c Release
```

The tests run against a fake HTTP handler that answers canned PayPal JSON, so they need no network and no credentials.
They cover the request bodies and headers, the redirect, the status mapping, capture, refunds, authentication and token
reuse, configuration, webhook verification, the layer rules, and that `plugin.json` reads as the SDK manifest, names the
entry point and declares exactly the settings the code reads.

Layout:

```
src/Innovayse.Hostpanel.Plugins.PayPal/
  Domain/            currencies, locales, status words, order and webhook value types, enums
  Application/       PayPalPaymentGateway (the entry point), status mapping, Interfaces/IPayPalApi (the port)
  Infrastructure/    PayPalApiClient, request bodies, endpoints, Dtos/ (PayPal JSON), Configuration/, Exceptions/, Webhooks/
  plugin.json        the manifest shipped in the package
  assets/icon.svg    the plugin icon named by "icon" in plugin.json (plain SVG, no script or external reference)
screenshots/paypal-cover.webp   the cover image the marketplace shows (WebP, at most 2 MiB), shipped in the package
design/paypal-cover.svg         the editable source of the cover image (not packaged)
tests/Innovayse.Hostpanel.Plugins.PayPal.Tests/   mirrors src/, plus Architecture/ and Support/
rules/                                            the house rules for this repository (start with rules/README.md)
.github/workflows/                                ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`. In short: XML documentation on every type and member including private ones and tests,
braces on every block, one type per file, closed value sets are enums, and a secret is never logged or put in an exception
message.

## Signing and release

The package is signed with an Ed25519 key that belongs to Innovayse. The private key exists only as a secret of the
protected `release` environment of this repository; it is never in the repository, in a log or on a branch workflow.

1. Raise `<Version>` in `src/Innovayse.Hostpanel.Plugins.PayPal/Innovayse.Hostpanel.Plugins.PayPal.csproj` and `version` in
   `plugin.json` to the same number, and add a `CHANGELOG.md` section headed `## [X.Y.Z]` with at least 10 characters of notes: the file ships inside the package, the marketplace shows that section as the release notes, and the release stops without it.
2. Merge to `main` once `ci.yml` (build with warnings as errors, tests, package check) is green.
3. Create the tag `vX.Y.Z` on the merged commit and push the tag. `release.yml` checks that the tag, the project version
   and the manifest version agree, builds and tests, then waits for a reviewer to approve the `release` environment.
4. After approval it stages exactly `Innovayse.Hostpanel.Plugins.PayPal.dll`, `plugin.json`, `CHANGELOG.md`, `assets/icon.svg` and the `screenshots/` images (no SDK or host assembly), signs the folder with the Hostpanel
   `PluginSigner`, zips it as `hostpanel-paypal-X.Y.Z.zip` and publishes a GitHub release with the zip and its SHA-256.
5. The `publish` job then uploads that same zip, downloaded from the GitHub release, to the plugin marketplace
   (`POST /v1/plugins/paypal/versions`).

One-time setup by the repository owner:

1. Generate a key outside any git working tree and keep it offline: in a Hostpanel checkout run
   `dotnet run --project backend/tools/Innovayse.Hostpanel.PluginSigner -- keygen paypal.key`. Publish the printed public key
   and choose a key id.
2. Create the environment `release` (Settings, Environments) with required reviewers and deployment tags limited to `v*`.
   Add the environment secrets `PLUGIN_SIGNING_KEY` (the content of the key file) and `PLUGIN_SIGNING_KEY_ID`.
3. Add the repository variable `HOSTPANEL_SIGNER_REF`: the full commit SHA of the public Hostpanel repository the signer is
   built from. A commit, never a branch, so the tool that touches the key cannot change under a release.

**Marketplace.** Required configuration, by name only:

| Name | Kind | Where | Meaning |
|---|---|---|---|
| `HOSTPANEL_PLUGINS_API_KEY` | secret | `release` environment | Upload-only organization API key (`hpk_` prefix) of the official publisher. |
| `HOSTPANEL_PLUGINS_API_URL` | variable | organization or repository | The https origin of the marketplace API: an `innovayse.com` subdomain (`https://<name>.innovayse.com`), without a path, port or user info. |

The `release` job refuses to start when either is missing or the URL is not an `innovayse.com` https origin, before
anything is signed or released, so publishing is never skipped silently. The key is read from the environment only and is
never printed. A re-run is safe: when the GitHub release for the tag already exists, the `plan` job makes the build and
sign jobs skip, and the `publish` job uploads the signed zip downloaded from that release, so the marketplace always gets
the same bytes. A `409 VERSION_ALREADY_PUBLISHED` counts as success only when the sha256 the marketplace reports for that
version equals the release asset's; a different package under the same version fails the job. A `201` whose version
status is `InReview` is reported as a warning and in the job summary: the version is stored but is not offered until a
marketplace administrator publishes it. Any other answer fails the job with the API's error type and detail, printed
inside a stop-commands block so server text cannot start a workflow command.

To retry only the upload for an existing release, run the `Release` workflow by hand (workflow_dispatch) from the tag ref
itself and enter the same tag as the `tag` input. It runs the `publish` job alone, in the `release` environment. The plugin
id `paypal` must already exist under the official publisher before the first upload.

A signature does not block a downgrade: to revoke a bad release, remove its public key from `PluginSigning:OperatorKeys`.

## Assumptions to verify in the sandbox

The behaviour below follows PayPal's published REST documentation and has been tested only against canned answers. Confirm it
with a sandbox REST app and a sandbox buyer account before going live:

- The create-order answer carries a `payer-action` link (or `approve`) on a `paypal.com` host.
- An approved order is captured by the capture call with `Prefer: return=representation`, and the order's `purchase_units`
  then carry the capture with status `COMPLETED`.
- A repeated capture of an already captured order answers `ORDER_ALREADY_CAPTURED` and a read then returns the capture.
- `INSTRUMENT_DECLINED` on capture means the payer's funding source was declined.
- A refund is accepted in the capture's own currency, including a partial one.
- The webhook verification request accepts the event body byte for byte and answers `SUCCESS` for a genuine delivery.

## Security

- The client secret is a `Secret` setting, kept out of logs, exception messages and `ToString`.
- Responses from PayPal are never copied into errors: a failure carries the operation, the HTTP status, PayPal's error name
  and its debug id only.
- PayPal order and capture ids are escaped before they are put in a path.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.

## Brand assets

The PayPal monogram in `assets/icon.svg` and on the marketplace cover is the official mark published by PayPal, the PayPal Monogram download at https://newsroom.paypal-corp.com/download/PayPal-Monogram-Logo-2024.zip (from https://newsroom.paypal-corp.com/media-resources). The download holds PNG files only, so the icon is the same mark as a vector, in the three colours of the published monogram (#002991, #008CFF and #60CDFF). The name and logo belong to their owner. They are used here only to identify the integration, and they do not mean the owner endorses this plugin. The plugin's licence does not cover the logo.

## Saved accounts, reversals and refund states (1.4.0)

- **Saved accounts.** The plugin implements the SDK's stored credential contract on PayPal's Vault v3 API: setup token (`/v3/vault/setup-tokens`), payment token (`/v3/vault/payment-tokens`), and a charge as an order with `payment_source.paypal.vault_id`. The vault customer id is `hp` plus 20 hex characters of the SHA-256 of the host's client reference. The order of each charge, the session-to-token link and a customer's default account are kept in the plugin store (charge and session markers expire after 30 days).
- **Reversals.** A fully refunded capture is reported as `Reversed` only when `/v1/customer/disputes` shows a resolved dispute for that capture with outcome `RESOLVED_BUYER_FAVOUR`. The REST app needs the disputes permission; without it the payment stays pending.
- **Refunds.** A `PENDING` refund is followed with `GET /v2/payments/refunds/{id}`.
- **Not supported:** reconciliation reports, `AUTHORIZE` holds (the SDK has no contract for them).

### Assumptions to verify in the sandbox

- A saved account is charged with `vault_id` alone (no `stored_credential` block), and the order completes without payer approval.
- `customer.id` chosen by the plugin is accepted by the vault and by `GET /v3/vault/payment-tokens?customer_id=`.
- The list of disputes can be filtered by `disputed_transaction_id` with the capture id, and a resolved dispute carries `dispute_outcome.outcome_code`.
