# Proposal

## Why

The accounting service now opens wallet accounts in more than one currency and prices a service in several of them.
The portal took USD, the first currency of its setting, for the currency of every wallet, so a portal with an account
in another one would be shown, topped up and renewed in a currency its money is not in.

## What Changes

- The wallet pays, renews and tops up in the currency of its account. A portal without an account gets the currency of
  the request region when the accounting service opens accounts in it, and the default currency otherwise.
- Prices of wallet services are shown in that currency when the service has a price in it.
- `getCheckoutSetupUrl` and `applyPromoCode` tell the billing service the currency of the wallet.
- Usage totals carry `accountAmount` and `accountCurrency`; `getAccountingServicePrices` carries `currencyId` and
  `currency`; `getCustomerServiceUsage` carries `priceCurrency`.
- **BREAKING** `topUpDeposit` accepts only the currency of the account once there is one.
- **BREAKING** `getCheckoutSetupUrl`, `applyPromoCode`, `topUpDeposit` and `moveSubscriptionToWallet` answer 502 when the
  accounting service gives no answer or a server error for the account or its currencies; the last one also when it does
  so for a price or a rate, or has none now.
- **BREAKING** `setTenantWalletSettings` refuses a currency that is not the account's.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `billing`: found by the operations named above and the routes `api/2.0/portal/payment/*` and
  `api/2.0/portal/tariff/upcoming`. Requirements modified: "Prices are resolved per region and cached", "Upcoming
  payments", "Wallet top-up", "Accounting price list of a wallet service", "Moving the subscription balance to the
  wallet", "Automatic renewal of a wallet subscription", "Automatic top-up settings", "Automatic top-up and low-balance
  watch", "Moving a subscription keeps its period". Requirements added: "Currency of the wallet", "Showing the prices of wallet services", "Usage in several currencies".

## Breaks current behaviour

- **Prices are resolved per region and cached**: "The price shown for a plan or wallet service SHALL be the one in the
  currency of the request region". A wallet service now follows the account, not the region. Affected: a web client
  that assumes one currency for a page of plans and services; it was not checked from this repository.
- **Wallet top-up**: "`currency` among the accounting currencies". With an account, another listed currency answers 400.
  Affected: a client that offers the whole list of `GET api/2.0/portal/payment/accounting/currencies` for a wallet that has
  an account. The error names the accepted currencies.
  The order of the checks changed too: the customer (404) and the payer (403) are now checked before the currency (400).
- **`GET api/2.0/portal/payment/accounting/currencies`**, hidden from the OpenAPI document and named by no requirement,
  answers the currencies open for accounts, with the new fields `usage` and `symbol`, instead of the ones of the setting.
- **Monthly usage** (`getCustomerMonthlyUsage` and the monthly report): one month can have several rows, one per currency.
  Affected: a client that takes the month for the key of a row.
- **Automatic top-up settings**: "a `currency`, if sent, a wallet sub-account has exactly". The read now answers the
  currency of the account in place of another stored one, and a write in a currency that is not the account's answers
  400 even when the wallet has a sub-account in it. Affected: the wallet page of a client that sends back a currency it
  keeps itself.
- **Automatic top-up and low-balance watch**: its text stands. A portal whose stored currency is not the account's is
  topped up in the currency of the account, with the stored thresholds read as amounts in it. Before, the job looked
  for a sub-account in the stored currency.
- **Redeeming a promo code** and **Billing account page and payment method**: their texts stand, but `applyPromoCode`
  and `getCheckoutSetupUrl` answer 502 when the currency of the wallet cannot be read.
- **Purchasable quotas and wallet services**: the scenario "each priced in USD" holds for a portal whose wallet is in
  USD; with an account in another currency the services priced in it are shown in it.
- **Upcoming payments**: the entries of one answer can carry different currencies.
- **Buying wallet services**: its text stands; "the accounting currency" is now the currency of the account.
- **Moving the subscription balance to the wallet**: the scenario "Price of the administrators product" said the price is
  read from the quota itself. The amount is now the price of the accounting service, so it can differ from the stored
  one, and a plan without a price there answers 502 before anything is moved. A wallet in USD needs that read too.
- **502 instead of an answer** in the four operations named under What Changes while the accounting service is
  down. Before, they went on without asking it for the currency.
- **Automatic renewal of a wallet subscription**: a renewal whose currency or amount cannot be read waits before the
  failure letter, until thirty minutes after it was queued or last started. After a stop of the service longer than that,
  the first failed read ends with the letter. An add-on that finds the tariff overdue is no longer closed at once while
  the main plan is still being renewed: it waits within the same bound. One in a currency the accounting service does not know gets the letter at
  once. A main plan the accounting service has no price for waits the same way and is not renewed; before, the stored
  price was taken.
- **Moving a subscription keeps its period**: the yearly plan is moved to only while the accounting service prices it.
  "Yearly plan in the catalogue" and "Yearly administrators plan as a wallet service" stand, so without that price the
  plan is shown at 220 and the move to it answers 502.
- SDKs and the OpenAPI document: new fields, 500 and 502 responses; both have to be regenerated. Webhooks, socket events,
  backup and restore, portal migration: none. Stored data: nothing is migrated; stored top-up settings keep their
  currency, see "Automatic top-up settings".

Deviations: `W4` is fixed by this change. `W13` is not touched here.

## Impact

- Core: `WalletCurrencyHelper`, `WalletCurrencyRules`, `TariffService`, `RegionHelper`, the accounting and billing clients.
- API: `PaymentController`, `PortalController`, `QuotaHelper`, `PaymentHelper`, payment DTOs.
- Jobs: `RenewSubscriptionService`, `TopUpWalletService`.
- Reports: the monthly usage report.
