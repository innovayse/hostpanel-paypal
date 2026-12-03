# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.4.0] - 2026-12-03

### Added

- Saved PayPal accounts (`IStoredCredentialPlugin`, capability `storedCredentials`) on the Vault v3 API. `EnsureCustomerAsync` derives a stable vault customer id from the host's client reference (no PayPal call). `BeginSaveMethodAsync` opens a setup token and sends the payer to PayPal's page; `CompleteSaveMethodAsync` exchanges the approved setup token for a payment token, once per session. `ChargeAsync` creates a `CAPTURE` order with `payment_source.paypal.vault_id`, keyed by the host's idempotency key, after PayPal confirms the account belongs to the customer; a refusal (HTTP 422) is a declined outcome, a charge PayPal asks the payer to confirm is `ActionRequired`. `FindChargeAsync` finds the order the plugin remembered for a key and captures it when the payer approved meanwhile. `ListMethodsAsync`, `SetDefaultMethodAsync` and `RemoveMethodAsync` list, mark and delete saved accounts, always checking they belong to the customer.
- `PaymentInstruction.SavePaymentMethod`: the order asks PayPal to save the account when the payment succeeds (`attributes.vault.store_in_vault = ON_SUCCESS`) under the customer the host passes, and a stored account is reported in `GatewayPaymentStatus.SavedMethod` only once PayPal says it is `VAULTED`.
- `GatewayPaymentState.Reversed`: a fully refunded capture with a resolved dispute decided for the payer (`RESOLVED_BUYER_FAVOUR` on that very capture, read from `/v1/customer/disputes`) is reported as reversed. When the disputes cannot be read the payment stays pending.
- The webhook asks the host to read the order of a resolved dispute, found from the disputed capture, so a charge-back reaches the host without waiting for its schedule.
- `IPaymentRefundStatePlugin`: a refund PayPal accepts as `PENDING` is reported as pending and followed through `GET /v2/payments/refunds/{id}` until completed or failed.
- `PaymentFailureReason` on a declined capture (`Declined`, `ProcessingError`) and on an instrument declined at capture.

### Changed

- Built on `Hostpanel.Sdk` 3.19.0 (`sdkPackageVersion` 3.19.0); `minHostVersion` is now 0.12.0. The gateway takes the host's `IPluginStore` in its constructor.

### Not done

- Settlement reconciliation through `/v1/reporting/transactions`: the SDK has no reconciliation contract to feed, and the report lags by hours.
- `intent=AUTHORIZE` holds: the SDK has no authorize and capture-later contract. The Subscriptions and Invoicing APIs would duplicate the host's invoicing.
- Embedded card fields and the `Redirect` reply: the SDK 3.19.0 stored credential contract offers only the redirect session mode used here.

## [1.3.0] - 2026-11-21

### Added

- A refund uses the transaction id the host passes in `RefundInstruction.TransactionId`, which is the capture id the plugin reported for the payment. The capture is refunded directly and the order is no longer read first. A payment the host holds no id for, or a host that does not fill it, takes the earlier path through the order.
- The webhook asks the host to read the order an event names, through `IPluginHostPaymentApi.RequestOrderReadAsync`, for a capture event that carries an order id. It is only a hint the host may ignore: the plugin still never marks a payment paid itself, and a host without that capability, or one that fails the request, changes nothing in the answer to PayPal. A redelivered event does not ask twice, and disputes, which name no order, are only logged.
- The payer's name (`PaymentInstruction.PayerName`) and billing country (`PaymentInstruction.BillingCountry`) prefill the PayPal sign-in and guest checkout through `payment_source.paypal.name` and `address.country_code`. The last word of the name is the surname and the words before it the given name; a single word is a surname only. A blank name, a part over 140 characters or a country that is not two letters is dropped instead of making PayPal refuse the order, and both values are part of the create order request id.
- The invoice lines (`PaymentInstruction.Lines`) are sent as order items with an item total, so the payer sees them on the PayPal page. They are sent only when every line has a name, a whole quantity above zero and a price PayPal can write, and the lines add up to the amount charged exactly. Otherwise the order carries its single description as before, because the total may include tax or a credit that the lines do not show.

### Not done

- The payer's phone number is not sent: PayPal needs the country calling code and the national number as separate values, and the host gives the number as the client typed it.
- The tax identification number and the due date are not sent: PayPal takes a tax id only for Brazilian taxpayer numbers, and an order has no due date.

## [1.2.0] - 2026-11-21

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.11.0. `minHostVersion` is now 0.8.0, the first host release that ships that SDK, because the plugin uses `PluginMoney`, which an older host does not have.
- The decimal text of an amount is written and read by the SDK's `PluginMoney`, so the plugin no longer carries its own minor unit table and arithmetic. The list of currencies PayPal settles in and the rule that HUF, JPY and TWD take whole units only stay in the plugin. Amounts are written and read as before. A value PayPal sends with white space, a plus sign or a group separator is now read as unknown instead of being parsed.

## [1.1.0] - 2026-11-20

### Added

- `IPaymentReturnPlugin` and the `paymentReturn` capability: the order is captured when the payer comes back (`CompleteAsync`), and an order captured earlier or meanwhile is read and not captured twice.
- `IPluginStatus`: the admin's Test connection asks PayPal for a fresh access token with the saved credentials and reports healthy, degraded or unavailable with a fixed sentence.
- The payer's e-mail address (`PaymentInstruction.PayerEmail`) prefills the PayPal sign-in through `payment_source.paypal.email_address`.
- The webhook reads `CUSTOMER.DISPUTE.CREATED`, `CUSTOMER.DISPUTE.UPDATED` and `CUSTOMER.DISPUTE.RESOLVED`. Disputes, reversals and denied captures are logged as warnings with the event id and a plain reason code.
- A capture PayPal holds says why (for example `ECHECK`) in the raw status of the order read.

### Changed

- A status read no longer captures money: capture now happens only on the return step, and an approved order stays pending until then.
- Webhook event markers are written once and atomically with a time to live of seven days, so they expire instead of filling the plugin store's 1000 key quota. A full store, or a host store that cannot expire keys, no longer fails the endpoint: PayPal still gets its `200` and the event is logged.
- The create order request id hashes the cleaned payer e-mail address, the same value sent in the body, so an address the body drops no longer changes the key.
- The webhook handling moved from the gateway into its own internal type, and the public `HandleWebhookAsync` that existed only for tests is gone. The event reads only what the plugin records and logs, so the capture id is no longer parsed.
- An event id is checked with the SDK's `PluginStoreKeys` instead of a copy of its rule.
- A blank `mode` setting is refused instead of read as the sandbox, so a half configured plugin does not quietly talk to the test environment.

## [1.0.5] - 2026-11-12

### Changed

- Every call to PayPal now goes through `Hostpanel.Sdk` 3.7.0 `PluginHttp`: it sends with a deadline, checks that the answer came from the host the request was built for and reads the body with a size limit of 1 MiB. The hand written deadline and connection fault handling are gone. A refused or dropped connection, a timeout, an answer from another host and an oversized body all reach the caller as the same `PayPalApiException` with no HTTP status, and none of them names an address.
- The `Hostpanel.Sdk` pin is raised from 3.1.0 to 3.7.0.

### Added

- Tests for a dropped connection, an oversized body and an answer from another host, and the `PluginHttpContract` redirect check.

## [1.0.4] - 2026-11-12

### Fixed

- A PayPal status word is matched by exact name only: a word with a comma, a digit, a space or any other non-letter now reads as unknown, so a malformed list of statuses can no longer combine into a member that counts as paid.

## [1.0.3] - 2026-11-12

### Fixed

- A completed order is reported as paid only when PayPal states a positive captured amount in a currency the plugin settles in, the capture has an id and the order is the one the host asked about. Otherwise the payment stays pending and a warning is logged, so the host never settles an invoice on an amount or currency it cannot check.

## [1.0.2] - 2026-11-11

### Added

- Marketplace listing: three screenshots (a branded hero with the official logo, the settings screen and the invoice payment screen) in `screenshots/`, shipped in the package next to the cover. The editable sources are in `design/`. Only generic example data is shown.
- The manifest is complete for the marketplace: `minHostVersion` 0.4.0 (the host range), `permissions` (an empty list: the plugin needs no process, raw socket, reflection emit, native or file system access), `license` (Proprietary), `documentationUrl` and `supportUrl`. `ReleaseMetadataTests` pins these members.
- `CHANGELOG.md` is shipped inside the signed package, so the marketplace reads the release notes of each version from its `## [x.y.z]` section. The release workflow stops when the tagged version has no such section of at least 10 characters, and `ReleaseMetadataTests` checks the same in the tests.

## [1.0.1] - 2026-11-08

### Changed

- The plugin icon is now the official PayPal mark from the PayPal logo center instead of a single colour glyph.
- Built on `Hostpanel.Sdk` 3.0.0 (the package was `Innovayse.SDK`): the package pin, the usings and the docs follow the rename. A plugin built on this does not load on a host that ships SDK 2.x.

### Added

- The release workflow uploads the signed package to the plugin marketplace after the GitHub release. It needs the `HOSTPANEL_PLUGINS_API_KEY` environment secret and the `HOSTPANEL_PLUGINS_API_URL` variable (organization or repository level, an `innovayse.com` https origin with no path, port or user info) and refuses to run without them. A re-run reuses the existing release and uploads its signed zip, treats an already published version as success only when the sha256 matches, and a manual run with a tag input retries just the upload.
- Marketplace listing: `tags` in `plugin.json` (payments, wallet, checkout, paypal) and a cover image. The cover is `screenshots/paypal-cover.webp`, which the package carries in its `screenshots` folder so the marketplace shows it; its editable source is `design/paypal-cover.svg`. The package check and the release staging now include it, and `PluginListingTests` pins the tags and the image.
- `RefundAsync(RefundInstruction)`: the host's `RefundId` is sent to PayPal as the `PayPal-Request-Id`, so a retried refund cannot refund twice. A capture already refunded in full is still found on this overload, so the retry reaches PayPal with the same id.
- The webhook is received through `IPluginEndpoints` on the callback route `/api/plugins/paypal/callback/webhook` (`api.callbacks` and the `endpoints` capability in `plugin.json`): PayPal's signature verification over the raw body, redelivery dropped, plain text `200`, `400` or `500`.
- A commented local source line in `nuget.config` for development against an unreleased SDK build.
- Documented that the plugin has no `IPaymentCancelPlugin`: PayPal cannot void an order that was not captured.

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- PayPal payment gateway plugin built against `Innovayse.SDK` 2.0.0, manifest version 2.
- Payments through PayPal Orders v2 with immediate capture, idempotent order creation, and capture of an approved order when
  the host reads the status.
- Full and partial refunds of the captured payment.
- Typed settings: client id, client secret (secret), mode (sandbox or live), currency, webhook id, brand name, with English,
  Russian and Armenian texts and the PayPal origins in `externalOrigins`.
- Webhook delivery verification through PayPal's verify-webhook-signature API, and a parser for the capture events.
  The SDK offers no public inbound route yet, so the host cannot deliver webhooks to the plugin; see the README.
- Unit tests over a fake HTTP handler, signed release workflow.

### Changed

- The code is organised in three layers (Domain, Application, Infrastructure) under the namespace
  `Innovayse.Hostpanel.Plugins.PayPal`, and the manifest entry point names the new type. The plugin is published by Innovayse,
  the manifest author is Innovayse and the repository is proprietary.
- Central package versions with the SDK pinned to exactly `[2.0.0]`, the shared `.editorconfig`, a layer architecture test,
  the house rules in `rules/`, `ci.yml` and a `release.yml` that signs with a signer pinned by `HOSTPANEL_SIGNER_REF`.
- The release builds and stages the plugin in the job that has no secret, builds the signer before the key exists, gives the
  key to the signing step only, refuses a signer ref that is not a full commit SHA before it checks anything out, signs only a
  commit that is an ancestor of `main`, and prints the public key in the release notes and the run summary.
- The OAuth access token is requested once per gateway and reused until it expires, not once per call.
- The create-order idempotency key is a digest of the order number, amount, currency and return address, so a long order
  number is never cut into a collision and a changed request never gets an earlier order back.
- The return address must be an absolute `https` address.
- A fully refunded capture is reported as pending, and a refund or reversal webhook implies no state, instead of declined.
- `custom_id` is cut to PayPal's 255 character limit; a delivery's text form hides its headers and body; vendor types that
  the host does not need are internal.
