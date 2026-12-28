# billing Specification

## Purpose

Defines the tariff and payment side of a portal: the tariff the portal is on and its state (trial, paid,
grace period, not paid), what the server computes from the due date, the gate that refuses most API calls
once the payment has lapsed, the payment settings and catalogue a client needs to sell a plan
(`settings/payment`, `portal/payment/prices`, `currencies`, `quotas`, `walletservices`), the purchase and
change of a subscription through the hosted checkout (`portal/payment/url`, `update`, `account`,
`checkoutsetupurl`, `customerinfo`), the sales request, the portal wallet of a hosted portal (balance,
top-up, automatic top-up, low balance, movements, the top-up history with its invoices, usage and
reports), the wallet services switched on per
portal and bought from the wallet (storage, backup, AI tools, AI search, administrators, Docs Connect), the
spending limits on the AI services, the AI prices and model restrictions, and who may see or change any of
it. The storage and count limits of a tariff and the refusals they cause are in `quotas` and only referred
to here; the letters a lapsed payment or a low balance produce are in `notifications`; the licence file of a
self-hosted installation (`settings/license`) is in `branding-and-licensing`. A self-hosted installation
has one tariff for all its portals and no billing service, so most of this specification is about hosted
portals.

Sources: the integration tests of `web/ASC.Web.Api.Tests` (`04_Portal/Payments`, `04_Portal/Quota`,
`02_Settings/Common`) and the TypeScript suite they were ported from, the unit tests of
`common/Tests/ASC.Core.Common.Tests` (prices, service limits, top-ups, invoice links), the OpenAPI contract
`sdk/docspace-api-spec/docspace-backend.yaml` (operations named by `operationId`), the product code of the
payment controller, the tariff service, the accounting client and the wallet job where the tests stop, the
runtime configuration, and the release notes (v1.1, v3.1, v3.2, v3.5, v3.6, v3.7, v4.0; v4.1 has none, so its
changes come from the code and the tests alone). The integration
host has no billing service, so every operation that needs one answers 403 there; a second suite runs them
on a hosted stack whose billing, accounting and DocsCloud services are stubs, and confirms their role
checks and much of their behaviour; the evidence per scenario, the differences
and the suspected defects are in `verification.md` next to this file.

## Requirements

### Requirement: Tariff state of a portal

A portal SHALL be in one of four tariff states — `Trial`, `Paid`, `Delay` (the grace period), `NotPaid` —
derived from the due date on every read. A trial quota gives `Trial`, a due date one trial period (30 days
unless configured) after the portal was created or its trial reset, and no grace period. A due date in the
past gives `Delay` with `delayDueDate` = due date plus the grace days; one older than that gives `NotPaid`.
A lifetime quota never expires; a tariff without a due date is `Paid`.

#### Scenario: Paid tariff crosses its due date

- **WHEN** a paid tariff's due date was yesterday and the installation grants a grace period
- **THEN** `getPortalTariff` reports `state` Delay and `delayDueDate` the due date plus the grace days
- **AND** once the grace days have passed as well the state is NotPaid

#### Scenario: Free plan never lapses

- **WHEN** a hosted portal has never bought a plan
- **THEN** it runs on the free plan with `state` Paid and a due date that never comes

#### Scenario: Trial period

- **WHEN** the installation enables trials and the portal's quota is a trial one
- **THEN** `state` is Trial and the due date is the trial period after the portal's creation, with no grace period afterwards

### Requirement: Tariff of a hosted portal follows the billing service

On a hosted portal with a billing service the tariff SHALL be re-read from the payments of the billing
customer when the cache expires or `refresh=true` is passed: the paid quotas with their quantities, the
payer e-mail as `customerId` and the due date of the earliest payment. When billing stops reporting the
payment of a paid, non-free tariff (a refund), the due date SHALL become yesterday so the portal enters the
grace period; a portal with no payment and no free quota SHALL become NotPaid.

#### Scenario: Refund

- **WHEN** the billing service stops reporting the payment of a portal on a priced plan
- **THEN** the tariff's due date becomes yesterday and the portal is in the grace period on the next read

#### Scenario: Not-found answer under a failing status

- **WHEN** the billing service answers the payments request of a portal on a priced plan with "error: cannot find" under a 5xx, 408 or 429
- **THEN** the answer counts as a billing failure, not as a stop of reporting, and the tariff keeps its due date

### Requirement: Single tariff of a self-hosted installation

A self-hosted installation SHALL have one tariff shared by all its portals, read from the licence file
(`branding-and-licensing`), never from a billing service. An Enterprise one without an activated licence
SHALL get a 30-day trial tariff on first read, which the editing service's trial may end sooner; one without a licence path (open source) SHALL report `openSource` true and is never treated as not paid.
Operations needing billing SHALL answer 403 "Tariff service is not configured" there.

#### Scenario: Integration host without billing

- **WHEN** the owner calls `getCustomerBalance`, `topUpDeposit` or `updatePayment` on an installation with no billing service
- **THEN** the system answers 403 regardless of the caller's role, and an anonymous caller 401

#### Scenario: Open-source installation

- **WHEN** the owner reads `getPortalTariff` on an installation without a licence path
- **THEN** `openSource` is true, `enterprise` and `developer` false and `state` Paid

#### Scenario: Enterprise installation next to an editing service on trial

- **WHEN** the owner reads `getPortalTariff` on an Enterprise installation without a licence file whose editing service reports an active trial ending on day D, earlier than 30 days after the first read, once the wizard was completed during the editing service's active trial or the daily re-read has run
- **THEN** `dueDate` is day D

#### Scenario: Enterprise installation before the editing service is read

- **WHEN** the owner reads `getPortalTariff` on such an installation before the wizard was completed during the editing service's active trial and before the daily re-read
- **THEN** `dueDate` is still 30 days after the first read

### Requirement: Reading the tariff

`getPortalTariff` SHALL answer every signed-in member (anonymous 401) and grade the body by role: every
member gets `state`; a Room admin or DocSpace admin also `dueDate` and `delayDueDate`; a caller with the
portal-settings right also `id`, `customerId`, `licenseDate`, `openSource`, `enterprise`, `developer` and
`quotas` — a row per paid and per overdue quota (`id`, `quantity`, `wallet`, `additional`, `dueDate`,
`nextQuantity`, `nextQuota`). Others get `id` 0. `refresh=true` re-reads billing.

#### Scenario: Owner and DocSpace admin read the full tariff

- **WHEN** the owner or a DocSpace admin calls `getPortalTariff`
- **THEN** the system answers 200 with `state` Paid, `restricted` false, `id` of 0 or more and a non-empty `quotas`

#### Scenario: Other members get the state only

- **WHEN** a Room admin, a User or a Guest calls `getPortalTariff`
- **THEN** the system answers 200 with `id` 0, `state` Paid and `restricted` false, and no `customerId` or `quotas`

### Requirement: Upcoming payments

`getUpcomingPayments` SHALL list, to a caller with the portal-settings right (403 otherwise, 401
anonymous), one entry per quota of the tariff charged next, with `id`, `name`, `title`, `unitOfMeasure`,
`quantity`, `wallet`, `dueDate`, `amount` (unit price times quantity) and `currency`. Overdue and unpriced
(trial, free) quotas SHALL be skipped; a quota with a switch scheduled for the next period SHALL be listed
as the quota it switches to. The call keeps answering while the payment has lapsed.

#### Scenario: Free portal

- **WHEN** the owner of a portal on the free plan calls `getUpcomingPayments`
- **THEN** the system answers 200 with an empty list

### Requirement: Payment gate while the portal is not paid

While a portal's tariff is NotPaid the server SHALL answer 402 without a reason to every call except the
ones allowed without payment: the portal record, `getPortalTariff`, `getUpcomingPayments`, `getPortalQuota`,
the extra licence information, every `portal/payment/*` operation, `getPaymentSettings`, authentication,
suspend and delete. It applies only where tariff settings are enabled: a hosted portal, or a self-hosted
installation with a licence path. During the grace period no gate applies.

#### Scenario: Lapsed portal lists files

- **WHEN** a member of a NotPaid hosted portal lists a folder
- **THEN** the system answers 402 and the body carries the status and a trace id but no error message

#### Scenario: Lapsed portal reads its tariff

- **WHEN** a member of a NotPaid hosted portal calls `getPortalTariff` or any `portal/payment/*` operation
- **THEN** the call is answered as usual, so the client can show the payment page

#### Scenario: Grace period

- **WHEN** a portal is in the grace period, its billing customer has no delayed payment method, and the owner creates a room
- **THEN** the system answers 402 "Your pricing plan does not support this option" (the count limits of `quotas`), while every other call is answered

#### Scenario: No request header opens the gate

- **WHEN** a request to a NotPaid portal carries a `Payment-Info` header, whatever its value
- **THEN** the gate answers 402 as for any other request; only the operations allowed without payment pass

### Requirement: Payment settings

`getPaymentSettings` SHALL answer a caller with the portal-settings right (403 otherwise, 401 anonymous)
with `salesEmail`, `buyUrl` (both regional, from the installation's external resources), `standalone`,
`currentLicense` (`trial` of the current quota and `dueDate` of the tariff, time of day cut off) and
`max`, the largest quantity one purchase may ask for (999 unless configured). `feedbackAndSupportUrl` is
never filled. It keeps answering while the payment has lapsed.

#### Scenario: Owner and DocSpace admin read the settings

- **WHEN** the owner or a DocSpace admin calls `getPaymentSettings`
- **THEN** the system answers 200 with a non-empty `salesEmail` and `buyUrl`, a `currentLicense` and `max` greater than 0

### Requirement: Price and currency catalogue

`getPortalPrices` SHALL return, to a caller with the portal-settings right (403 for a Room admin, a User
and a Guest, 401 anonymous), the unit price of every purchasable product keyed by product name in the
currency of the request, `0` where unpriced; `getPaymentCurrencies` SHALL return the default currency of
the portal region first (`isoCountryCode`, `isoCurrencySymbol`, `currencyNativeName`), then the request's
currency when it differs. Neither needs the billing service.

#### Scenario: Prices and currencies for the owner

- **WHEN** the owner calls `getPortalPrices` and `getPaymentCurrencies`
- **THEN** prices are a map with no negative value and the first currency is `US` / `$` / `US Dollar`

#### Scenario: Other roles are refused

- **WHEN** a Room admin, a User or a Guest calls either operation, or an anonymous caller does
- **THEN** the system answers 403 (401 for anonymous)

### Requirement: Prices are resolved per region and cached

The price shown for a plan or wallet service SHALL be the one in the currency of the request region, else
the one in the default region's currency, else the price stored with the quota. Prices SHALL be asked from
the payment services once per product list and kept for an hour (minutes in process memory); a failing
payment service costs only its own products their price for that request, and those are asked again next
time. A product the service does not price is remembered as unpriced too.

#### Scenario: One payment service down

- **WHEN** the accounting service fails while the billing service answers
- **THEN** the billing-priced products keep their prices, the accounting-priced ones come back unpriced, and the next request asks the accounting service again

### Requirement: Purchasable quotas and wallet services

`getPaymentQuotas` SHALL list the visible quotas, filtered by `wallet` and `additional` when given, each
with `id`, `title`, `price`, `nonProfit`, `free`, `trial`, `features`, `dueDate`; on a non-profit portal
`additional=false` returns only the current quota. `getWalletServices` SHALL list the services sold from
the wallet with price, unit and features; `getWalletService` one by `service` name (404 when not sold,
400 for an unknown name). All three need the portal-settings right.

#### Scenario: Catalogue on a host without a tariff catalogue

- **WHEN** the owner calls `getPaymentQuotas` with no filter, `wallet=true` or `additional=true` on an installation that seeds no quotas
- **THEN** the system answers 200 with a list that may be empty, every entry carrying `features`

#### Scenario: Six wallet services of a hosted portal

- **WHEN** the owner calls `getWalletServices` on a hosted portal
- **THEN** the list holds `disk-storage-1-hour`, `backup`, `ai-tools`, `docscloud-1-hour`, `docscloud-devpack-1-hour` and `ai-search`, each priced in USD, AI tools and AI search at 0

#### Scenario: Wallet service by name

- **WHEN** the owner calls `getWalletService` with `service` `Backup` or `Storage` on the integration host
- **THEN** the system answers 200 with the service name, a price above 0 and `features`
- **AND** a Room admin, a User or a Guest gets 403 and an anonymous caller 401

#### Scenario: AI service while AI is disabled for the portal

- **WHEN** the owner asks for `AITools` or `AISearch` while AI access is disabled for the portal
- **THEN** the system answers 404 "Service could not be found"

### Requirement: Current plan trimmed to the caller's type

`getQuotaPaymentInformation` SHALL answer every signed-in member except a Guest (403; anonymous 401) with
the quota the portal is on — `id`, `title`, `free`, `trial`, `nonProfit`, `features` with `used` — trimmed
by user type: a DocSpace admin also gets `price`, `dueDate` and every feature; a Room admin only `manager`,
`room`, `total_size`, `statistic`; a User only `total_size`; for both `price` is empty and `dueDate` absent.
The storage quota settings are the same for everyone.

#### Scenario: Fresh hosted portal

- **WHEN** the owner or a DocSpace admin calls `getQuotaPaymentInformation` on a portal that never bought a plan
- **THEN** the answer is the free plan (`id` -3, title "Startup", `free` true, `trial` false) with a `price` value of 0 and more features than a Room admin sees

#### Scenario: Room admin and User read the plan

- **WHEN** a Room admin or a User calls `getQuotaPaymentInformation`
- **THEN** the Room admin gets exactly `manager`, `room`, `total_size` and `statistic`, the User only `total_size` with its `used`, both without price and due date and with the same `usersQuota`, `roomsQuota`, `aiAgentsQuota` and `tenantCustomQuota` as the owner

### Requirement: Buying a plan through the hosted checkout

`getPaymentUrl` SHALL require a DocSpace admin (403 "Access denied" for a Room admin, a User and a Guest,
401 anonymous), the billing service, a body with `backUrl` and `successUrl` (absolute URLs of at most 255
characters) and `quantity` holding one product above 0 (400 "Invalid quantity"). The product SHALL be a
visible monthly plan (400 "Only monthly product can be purchased per transaction"). A customer already on
a paid tariff gets an empty result. The plan SHALL fit the portal (402).

#### Scenario: Owner asks for the checkout page

- **WHEN** the owner calls `getPaymentUrl` with `quantity` `{"admin": 1}` and the portal's own URL as `backUrl` and `successUrl`
- **THEN** the system answers 200 with a checkout URL carrying `qty` 1, `currency`, `language`, `refId` and `email`

#### Scenario: Quantity of zero

- **WHEN** the owner sends `quantity` `{"admin": 0}` or a negative number
- **THEN** the system answers 400 "Invalid quantity"

#### Scenario: Body validated before the configuration check

- **WHEN** `backUrl` or `successUrl` is not an absolute `http`, `https` or `ftp` URL or is longer than 255 characters, or `quantity` is empty or holds two products
- **THEN** the system answers 400 naming the field, even on an installation without a billing service

### Requirement: Changing the subscription quantity

`updatePayment` SHALL require the billing service, a billing customer (404) and the payer (403 "Access
denied" for everyone else, the owner and other DocSpace admins included; 401 anonymous), and a body with
one non-wallet product. On a priced plan the product SHALL be that plan (400 "Invalid product"); the
quantity already in effect is refused (400 "Invalid quantity"); the new one SHALL fit the portal (402).
The change is charged to the payment method on file, audited, and answers `true`.

#### Scenario: DocSpace admin who is not the payer

- **WHEN** the owner is the payer and a DocSpace admin calls `updatePayment`
- **THEN** the system answers 403 "Access denied"

#### Scenario: Provider declines or does not answer

- **WHEN** the payment provider declines the new quantity, or the call to it fails or times out
- **THEN** `updatePayment` answers 200 `false`

### Requirement: Billing account page and payment method

`getPaymentAccount` SHALL answer the payer or the owner (403 otherwise) with the portal-relative address
of the billing account handler, `backUrl` appended, or nothing without a customer.
`getCheckoutSetupUrl` SHALL give a DocSpace admin — the payer once a customer with an e-mail exists — the
hosted page that attaches a payment method, or nothing when one is set. `getCustomerInfo` SHALL show a
DocSpace admin the customer (`email`, `paymentMethodStatus`, `isDelayedPaymentMethod`, `payer`).

#### Scenario: Owner reads the account link

- **WHEN** the owner of a portal with a billing customer calls `getPaymentAccount` with a `backUrl`
- **THEN** the system answers 200 with a string containing `payment.ashx` and `backUrl`
- **AND** a DocSpace admin who is not the payer, a Room admin, a User and a Guest get 403 "Access denied"

#### Scenario: Checkout setup page

- **WHEN** the owner calls `getCheckoutSetupUrl` with `backUrl` and `successUrl` (both required absolute URLs of at most 255 characters)
- **THEN** the URL carries `currency`, `language`, `refId`, `email`, `successUrl` and `cancelUrl`
- **AND** a Room admin, a User and a Guest get 403, an anonymous caller 401

#### Scenario: Customer with the owner as payer

- **WHEN** the owner or a DocSpace admin calls `getCustomerInfo` on a portal that bought a plan
- **THEN** `paymentMethodStatus` is 1 (set) and `payer` carries the owner's `id` and `displayName`

### Requirement: Who is the payer

The payer of a portal SHALL be the portal account whose e-mail is the e-mail of the billing customer.
Operations that charge the payment method on file or change what is charged — `updatePayment`,
`topUpDeposit`, `setTenantWalletSettings`, `getSubscriptionBalanceInfo`, `moveSubscriptionToWallet` —
SHALL be refused to every other caller with 403 "Access denied", the owner included. Reading the wallet
and catalogue, switching services and buying from the wallet SHALL be open to any DocSpace admin.

#### Scenario: DocSpace admin tops up the wallet of a portal the owner pays for

- **WHEN** a DocSpace admin who is not the payer calls `topUpDeposit`
- **THEN** the system answers 403 "Access denied"

#### Scenario: DocSpace admin switches a service

- **WHEN** a DocSpace admin who is not the payer calls `changeTenantWalletServiceState`
- **THEN** the system answers 200 and the service is switched

#### Scenario: Payer below DocSpace admin

- **WHEN** the payer is a Room admin or a User
- **THEN** `updatePayment`, `getSubscriptionBalanceInfo`, `moveSubscriptionToWallet`, `getPaymentAccount`, `topUpDeposit` and `setTenantWalletSettings` let the payer through
- **AND** `getCheckoutSetupUrl` answers 403 "Access denied", since it also asks for a DocSpace admin

#### Scenario: Owner who does not pay

- **WHEN** the billing customer's e-mail belongs to nobody of the portal and the owner calls a payer operation
- **THEN** the system answers 403 "Access denied", except `getPaymentAccount`, which the owner may always call

### Requirement: Contacting the sales team

`sendPaymentRequest` SHALL require a DocSpace admin (403 "Access denied" for a Room admin, a User and a
Guest, 401 anonymous) and a body with `userName` (at most 255 characters), `email` (a well-formed address of
at most 64) and `message` (at most 255), none empty: 400 with "Incorrect firstname or lastname", "Incorrect
email" or "Message text is empty" for an empty field and the field name for an overlong one. It SHALL mail
the vendor's sales address, write an audit event and answer 200.

#### Scenario: Owner and DocSpace admin send a request

- **WHEN** the owner or a DocSpace admin posts a name, an e-mail and a message
- **THEN** the system answers 200

#### Scenario: Field too long or empty

- **WHEN** `userName` or `message` has 256 characters, `email` has 65, or any of the three is empty
- **THEN** the system answers 400 naming the field or the empty-field message

### Requirement: Wallet balance

`getCustomerBalance` SHALL answer a DocSpace admin (403 otherwise and without a billing service, 401
anonymous) with the wallet as the accounting service holds it: `accountNumber`, `subAccountNumber`,
`accountCurrency`, one `subAccounts` entry per currency with its `amount`, and `lastCredit`; a portal that
was never a customer gets an empty result. Every read asks accounting; only a failed read is remembered.
An AI charge SHALL reduce the balance by the debit of its movement.

#### Scenario: Funded wallet

- **WHEN** the owner or a DocSpace admin of a funded portal calls `getCustomerBalance`
- **THEN** `accountCurrency` is USD, the USD sub-account has an amount above 0 and `lastCredit` has a date, currency and amount
- **AND** a Room admin, a User and a Guest get 403 "Access denied", an anonymous caller 401

#### Scenario: AI charge taken off the wallet

- **WHEN** an AI chat reply is produced on a portal with AI tools on
- **THEN** the balance after the charge is the balance before minus the debit of the `Chat` movement

#### Scenario: Portal that is no customer

- **WHEN** a DocSpace admin calls `getCustomerBalance` on a portal that never became a billing customer
- **THEN** the system answers with an empty result without asking the accounting service

#### Scenario: Failed read

- **WHEN** the accounting service cannot be reached or does not know the portal
- **THEN** the answer is an empty result, and for ten minutes later reads answer the same without asking again unless they pass `refresh=true`

### Requirement: Bonus balance

`getCustomerGoodwill` SHALL return to a DocSpace admin (403 otherwise and without billing, 401 anonymous) the
portal's goodwill account, read from the accounting service on each call: the account with one sub-account
per currency, and `lots`, the bonus credits not spent in full, in spending order, each with
`operationId`, `amount`, `remaining`, `currency`, `date` and `expiresAt` with the portal offset. A portal without a customer,
or an unreadable accounting service, SHALL get an empty result.

#### Scenario: Customer with bonuses

- **WHEN** a DocSpace admin reads the bonus balance of a customer with two bonus credits left
- **THEN** the answer holds the goodwill account with its sub-accounts and both credits with their remaining amounts and expiries

#### Scenario: Portal that is not a customer

- **WHEN** the portal has no billing customer
- **THEN** the system answers 200 with an empty result without asking the accounting service

#### Scenario: Caller who is not an administrator

- **WHEN** a room admin, a user or a guest calls `getCustomerGoodwill`
- **THEN** the system answers 403

### Requirement: Redeeming a promo code

`applyPromoCode` SHALL let only the payer of the portal, whatever the payer's role, redeem a trimmed
`promoCode` of 1 to 100 characters (400) while the billing customer's payment method is set, passing it to the
billing service with the caller as initiator. It SHALL answer `status` `Completed` or `Pending`, `amount`,
`currency` in upper case and `expiresAt` (null when the bonus never expires). A code the billing service refuses
SHALL answer 400 with its reason code and credit nothing.

#### Scenario: Bonus credited at once

- **WHEN** the payer redeems `K7QX-M42P-9TRB` and the billing service credits 10 USD that expire at 2027-02-07T12:00:00Z
- **THEN** the system answers 200 with `status` `Completed`, `amount` 10, `currency` `USD` and that `expiresAt`
- **AND** the billing service received the code with the caller's user id as initiator

#### Scenario: Code with surrounding spaces

- **WHEN** the payer redeems the code with two spaces before and after it
- **THEN** the billing service receives the code without them

#### Scenario: Currency in lower case

- **WHEN** the billing service answers the currency as `usd`
- **THEN** the system answers `currency` `USD`

#### Scenario: Bonus credited later

- **WHEN** the billing service accepts the code but credits the bonus later, without an expiry
- **THEN** the system answers 200 with `status` `Pending` and `expiresAt` null

#### Scenario: Code refused

- **WHEN** the billing service refuses the code as `promo_not_found` or `promo_already_used`
- **THEN** the system answers 400 with the reason code, such as `promo_not_found`, and no bonus is credited

#### Scenario: Billing service fails or does not know the portal

- **WHEN** the billing service answers `promo_failed` in the shape of a refusal, or answers "cannot find" to the code of a portal it knows as a customer
- **THEN** the system answers 402, not 400

#### Scenario: Empty code

- **WHEN** `promoCode` is empty or only spaces
- **THEN** the system answers 400 without asking the billing service

#### Scenario: Longest code

- **WHEN** `promoCode` has 100 characters
- **THEN** it is passed to the billing service

#### Scenario: Code too long

- **WHEN** `promoCode` has 101 characters
- **THEN** the system answers 400 without asking the billing service

#### Scenario: Anonymous caller or no billing service

- **WHEN** an anonymous caller calls `applyPromoCode`, or the installation has no billing service
- **THEN** the system answers 401 to the anonymous caller and 403 without billing

#### Scenario: Caller who is not the payer

- **WHEN** a DocSpace admin, a room admin, a user or a guest who does not pay, or the owner of a portal somebody else pays for, calls `applyPromoCode`
- **THEN** the system answers 403 and does not pass the code to the billing service
- **AND** the payer is let through, the owner who pays, a DocSpace admin, a room admin or a user who pays alike

#### Scenario: No payment method set

- **WHEN** the payer redeems a code while the payment method of the billing customer is none or expired
- **THEN** the system answers 402 with `payment_method_required` and does not pass the code to the billing service

#### Scenario: No billing customer

- **WHEN** the billing service does not know the portal as a customer
- **THEN** the system answers 404 "Customer could not be found" and does not pass the code to the billing service

### Requirement: Redeeming a promo code is audited and announced

Every promo code the billing service accepts, in an answer the server can read, SHALL write one audit event
naming the amount and the currency, never the code itself. A bonus the answer reports `Completed` SHALL be
pushed to the portal's clients as a wallet change, like a top-up; a pending one SHALL push nothing. A failure
to push SHALL NOT fail the redemption.

#### Scenario: Audit record of a redeemed code

- **WHEN** the payer redeems a code and the billing service answers 25 `usd`, `Completed` or `Pending`
- **THEN** the audit trail of `history-and-audit` shows one "Promo code applied: 25 USD" and not the code

#### Scenario: Refused code

- **WHEN** the billing service refuses the code
- **THEN** no audit event is written

#### Scenario: Pending bonus

- **WHEN** the billing service answers `Pending`
- **THEN** the audit event is written and no wallet change is pushed

### Requirement: Wallet top-up

`topUpDeposit` SHALL require the billing service, a customer (404) and the payer (403), `currency` among
the accounting currencies (400 "Unsupported currency"), a whole `amount` from 1 to
999999 (400), and a payment method set on the customer (403 "Customer payment method is not set"). It
charges that method, credits the wallet, writes an audit event and answers `true`; with an immediate
payment method it also pushes the balance to the clients and re-arms the low-balance letter.

#### Scenario: Top-up pushed to the clients

- **WHEN** the payer tops up with a payment method that settles at once
- **THEN** the system answers `true` and the portal's clients receive the top-up event with `auto` false

#### Scenario: Delayed payment method

- **WHEN** the payer tops up with a payment method that settles later
- **THEN** the system answers `true`, no balance event is sent and the low-balance warning is not re-armed

#### Scenario: Repeated request

- **WHEN** the payer sends the same top-up twice
- **THEN** the wallet is charged twice; above ten requests a minute the caller gets 429

#### Scenario: Charge declined

- **WHEN** billing declines the charge of the payment method
- **THEN** the system answers `false`, does not try again and does not wait for the wallet to change

#### Scenario: Outcome of the charge unknown

- **WHEN** the billing service fails or does not answer, or its answer to the charge cannot be read
- **THEN** `topUpDeposit` answers 402, or 500 for the unreadable answer, not the `false` of a decline, as the charge may have been applied
- **AND** the message of the 402 is a fixed text that does not repeat the status or the body billing answered with
- **AND** a top-up the server starts itself to cover a purchase stops there instead of charging again

#### Scenario: Balance unreadable after an accepted charge

- **WHEN** billing accepts the charge and the balance does not show it in time or cannot be read
- **THEN** `topUpDeposit` still answers `true`
- **AND** a top-up the server starts itself to cover a purchase compares the balance with the amount it worked the shortfall out from, so it always waits for the balance, takes a charge the balance does not show in time as unconfirmed and stops there
- **AND** when the balance could not be read before the charge, `topUpDeposit` answers without waiting for the balance

#### Scenario: First top-up of a customer without a wallet

- **WHEN** the accounting service does not know the customer yet, billing accepts the charge and the balance then shows the money
- **THEN** `topUpDeposit` answers `true` as soon as a read of the balance shows the money

#### Scenario: Balance falls while the top-up is awaited

- **WHEN** billing accepts the charge and another payment lowers the balance before the money shows
- **THEN** only a balance above the one read before the charge confirms the top-up
- **AND** a top-up the server starts itself to cover a purchase does not charge again for the same shortfall

### Requirement: Automatic top-up settings

`getTenantWalletSettings` SHALL answer a DocSpace admin (403 otherwise, 401 anonymous) with the stored settings,
defaults when never set, without a billing service. `setTenantWalletSettings` SHALL require the payer (403) and a
balance (404 "Balance could not be found"), take `settings`: `enabled`, `minBalance` 5–1000, `upToBalance` 6–5000
and above `minBalance` (400 naming `UpToBalance`), and a `currency`, if sent, a wallet sub-account has exactly (400
"Unsupported currency", nothing stored).

#### Scenario: Owner and DocSpace admin read the settings

- **WHEN** the owner or a DocSpace admin calls `getTenantWalletSettings`
- **THEN** the system answers 200 with a `response` body, and after the payer stored `enabled` true, 100 and 1000 it reports those values with a `lastModified`

#### Scenario: Bounds rejected before the payer check

- **WHEN** the owner sends `minBalance` 4, or `minBalance` 100 with `upToBalance` 50 or 100
- **THEN** the system answers 400, naming `UpToBalance` when the upper bound is not above the lower one

#### Scenario: Valid bounds on a host without billing

- **WHEN** the owner sends `minBalance` 5 and `upToBalance` 6 on an installation without a billing service
- **THEN** the body passes validation and the system answers 403 from the configuration check

#### Scenario: Currency the wallet has no sub-account in

- **WHEN** the payer of a wallet with a USD sub-account only sends `currency` `XXX`, `EUR` or `zzz` with `enabled` true, or `XXX` with `enabled` false
- **THEN** the system answers 400 "Unsupported currency" and `getTenantWalletSettings` still reports the settings stored before
- **AND** the payer of a wallet with an EUR sub-account stores `currency` `EUR`

#### Scenario: Enabling re-arms the warning

- **WHEN** the payer stores `enabled` true
- **THEN** the stored low-balance warning state is reset so the next dip is reported again
- **AND** a save with `enabled` false keeps that state and resets `lowBalanceThreshold` to the default instead

### Requirement: Automatic top-up and low-balance watch

A job SHALL visit every portal with stored wallet settings every three minutes (configurable). With
automatic top-up on and the balance below `minBalance` it SHALL charge the payment method
`upToBalance` minus the balance, audit the top-up and push the balance with `auto` true; a customer
without a payment method, or with a delayed one, SHALL have automatic top-up switched off and get a letter.
With it off, a balance below the threshold (1 by default) SHALL send the low-balance letter once.

#### Scenario: Balance below the trigger

- **WHEN** automatic top-up is on with `minBalance` 100 and `upToBalance` 1000 and the balance is 80
- **THEN** the job charges 920 and the clients receive the top-up event with `auto` true

#### Scenario: Balance under the low-balance threshold

- **WHEN** automatic top-up is off and the balance falls under 1
- **THEN** the payer and the owner get the low-balance letter of `notifications` once, and not again until the balance recovered to 2 and fell again

#### Scenario: Payer disabled in the portal

- **WHEN** the billing e-mail belongs to a disabled portal user, or to nobody on the portal
- **THEN** the job and the subscription renewal run as the portal owner, the low-balance warning is still raised, and the wallet letters go to the owner alone

### Requirement: Wallet services switched on per portal

`getTenantWalletServiceSettings` SHALL answer a DocSpace admin (else 403, also without billing) with
`enabledServices` and `lastModified`. `changeTenantWalletServiceState` SHALL require the portal-settings
right, a DocSpace admin and a customer (404), take `service` (`Storage`, `Backup`, `AITools`, `Admin`,
`DocsCloud`, `DocsCloudDevPack`, `AISearch`, `AdminYear`; else 400) and `enabled`, refuse an AI service while AI is
disabled and `AISearch` while `AITools` is off (403), and answer the set.

#### Scenario: Owner switches AI tools, backup and storage on and off

- **WHEN** the owner or a DocSpace admin posts `service` `AITools`, `Backup` or `Storage` with `enabled` true, then false
- **THEN** each answer is 200 and `enabledServices` contains the service after the first call and not after the second

#### Scenario: Other roles are refused

- **WHEN** a Room admin, a User or a Guest calls `changeTenantWalletServiceState`, or an anonymous caller does
- **THEN** the system answers 403 "Access denied" (401 for anonymous)

#### Scenario: AI search needs AI tools

- **WHEN** `AITools` is off and the owner switches `AISearch` on
- **THEN** the system answers 403 "AI Tools service must be enabled before Search"

#### Scenario: AI tools switched off takes AI search with it

- **WHEN** `AISearch` is on and the owner switches `AITools` off
- **THEN** `enabledServices` holds neither, the change is audited and the clients receive the AI configuration event

#### Scenario: Administrators plans in the set

- **WHEN** the owner posts `service` `Admin` or `AdminYear` with `enabled` true
- **THEN** the system answers 200 and `enabledServices` holds that member

### Requirement: What the wallet pays for

An AI chat reply, a vectorization and a web search SHALL be charged to the wallet as movements of the
`ai-tools` and `ai-search` services, each naming the feature (`Chat`, `Vectorization`), the model and the
agent it ran in (`agentId`, `agentTitle`, empty outside an agent); a backup beyond the free ones of the plan
to `backup`; extra storage hourly to `disk-storage-1-hour`. While `AITools` is off an AI request SHALL be
refused with 402 and nothing charged.

#### Scenario: Chat inside an agent

- **WHEN** a chat is sent inside an AI agent with AI tools on
- **THEN** a `Chat` movement for `ai-tools` appears in `getCustomerOperations` with the agent's id and title, and `getCustomerServiceUsage` sums it under `ai-tools`

#### Scenario: AI tools switched off

- **WHEN** the owner switches `AITools` off and sends a chat message
- **THEN** the send answers 402 and no `ai-tools` movement is added

### Requirement: Automatic renewal of a wallet subscription

A wallet subscription SHALL be renewed shortly before its due date; for the main plan the wallet
is topped up first for what it and the bonus lack, if its payment method is set and not delayed. A renewal a stopped
service left unfinished SHALL be resumed by asking billing first and SHALL NOT be paid again once its payment
was requested or billing reports it extended. A failed renewal SHALL send the failure letter to the payer and the
owner, unless it is no longer wanted or its due date moved.

#### Scenario: Wallet covers the next period

- **WHEN** the due date of a wallet subscription comes near and the wallet and the bonus hold its price
- **THEN** the next period is paid for the quantity scheduled for it, raised to the seats or the storage in use, and the wallet is not topped up

#### Scenario: Switch to another plan scheduled

- **WHEN** a switch to another wallet plan is scheduled for the due date
- **THEN** that plan is bought for the next period instead of renewing the current one

#### Scenario: Wallet short of the price

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price and the payment method is set and not a delayed one
- **THEN** the wallet is topped up for the shortfall and the next period is then paid from it; while other spending keeps them short, it is topped up again, five deposits at most

#### Scenario: Top-up cut short

- **WHEN** the top-up of a renewal is still running eight minutes after the renewal was started, or the service stops during it
- **THEN** a deposit already sent is let finish, no further deposit is begun, the payment is not requested, and the renewal is resumed later by asking billing first

#### Scenario: Wallet short of the price with a delayed payment method

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price and the payment method is a delayed one
- **THEN** the wallet is not topped up, nothing is paid and the failure letter is sent

#### Scenario: Wallet short of the price without a payment method

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price and billing, asked for the customer again then, reports no such customer, no payment method or an expired one, or does not answer while the customer read earlier in the renewal has no valid one
- **THEN** no deposit is requested, nothing is paid and the failure letter is sent

#### Scenario: Payment method set since the customer was cached

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price, the cached customer has no payment method, and billing, asked for the customer again then, reports one that is set and not delayed
- **THEN** the wallet is topped up from it and the next period is paid

#### Scenario: Billing silent about the customer before the top-up

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price, the customer read at the start of the renewal has a payment method that is set and not delayed, and billing, asked for the customer again then, does not give it: the request fails, its answer holds no customer and does not say there is none, or another read of the customer keeps the request from being sent
- **THEN** the wallet is topped up from the method known before and the next period is paid

#### Scenario: Payer changed since the customer was cached

- **WHEN** the due date of the main plan comes near, the wallet and the bonus hold less than the price, and billing, asked for the customer again then, names another payer than the cached customer, an active user of the portal
- **THEN** the audit entry of the renewal names the new payer, and a failure letter goes to the new payer and the owner

#### Scenario: Wallet covers the price without a payment method

- **WHEN** the due date of the main plan comes near, the customer has no payment method and the wallet and the bonus hold the price
- **THEN** the next period is paid from them, and billing is not asked for the customer again

#### Scenario: Additional wallet service

- **WHEN** the due date of an additional wallet service, not the main plan, comes near
- **THEN** its next period is requested without topping the wallet up first

#### Scenario: Additional wallet service while the tariff is overdue

- **WHEN** the due date of an additional wallet service comes near while the portal's tariff is restricted
- **THEN** it is not renewed and no failure letter is sent

#### Scenario: Interrupted and already extended

- **WHEN** the service stopped during a renewal and billing reports the subscription extended
- **THEN** nothing is paid again and the renewal is closed

#### Scenario: Interrupted after the payment was requested

- **WHEN** the service stopped after requesting the payment, whether or not the request left, billing still reports the subscription not extended ten minutes after the request, and the renewal is still wanted with its due date unchanged
- **THEN** the failure letter is sent and the payment is not requested a second time

#### Scenario: Interrupted and billing gives no answer

- **WHEN** the service stopped during a renewal and billing does not answer about the subscription
- **THEN** the renewal is asked about again on the following runs, nothing is paid and no letter is sent meanwhile
- **AND** thirty minutes after the payment was requested, or after the renewal was last started or queued when it was not, the failure letter is sent, unless the renewal is no longer wanted or its due date moved

#### Scenario: Interrupted three times

- **WHEN** a renewal that never got to request its payment was interrupted on each of three starts, billing does not report it extended, and it is still wanted with its due date unchanged
- **THEN** its payment is not attempted a fourth time and the failure letter is sent

#### Scenario: Renewal no longer wanted

- **WHEN** the automatic renewal was switched off while an interrupted renewal waited
- **THEN** the subscription is not renewed and no failure letter is sent

#### Scenario: Due date moved meanwhile

- **WHEN** the due date of the subscription changed while an interrupted renewal waited, and billing does not report it extended
- **THEN** that renewal is closed without a payment and without the failure letter; the new due date is renewed when it comes near

#### Scenario: Run interval and renewal advance not set

- **WHEN** the installation sets neither how often due subscriptions are looked for nor how long before the due date one is renewed
- **THEN** both are one minute

#### Scenario: Run interval and renewal advance set empty

- **WHEN** the run interval or the renewal advance is set to an empty value
- **THEN** it is taken as not set, without a warning

#### Scenario: Run interval below its minimum

- **WHEN** the run interval is set to zero, to a negative value or to less than one second
- **THEN** it is kept at one second and a warning is logged

#### Scenario: Run interval above its maximum

- **WHEN** the run interval is set to more than one hour
- **THEN** it is kept at one hour and a warning is logged

#### Scenario: Renewal advance shorter than the run interval

- **WHEN** the renewal advance is set to zero, to a negative value or to less than the run interval
- **THEN** it is kept at the run interval and a warning is logged

#### Scenario: Renewal advance above its maximum

- **WHEN** the renewal advance is set to more than one day
- **THEN** it is kept at one day and a warning is logged

#### Scenario: Interval value that cannot be read

- **WHEN** the run interval or the renewal advance is set to text that is not an interval
- **THEN** the default is used - one minute for the interval, the interval for the advance - and a warning is logged

### Requirement: Spending limits on the AI services

A portal with a billing customer SHALL carry spending limits on the AI services (AI tools and AI search
together) in three scopes: `Total` for the portal as a whole, `Global` for every user separately, `Custom`
for one user, who then follows it instead of the global one; the portal limit is checked on top. A limit
has a money threshold (`amountValue`, 0 to 10000) and/or a count threshold (`quantityValue`), a period
(`Day`, `Week`, `Month`, `Lifetime`) and `enabled`. A refused charge answers 402.

#### Scenario: Charge above the limit

- **WHEN** a user's AI request would take the spending of the period above the limit in force
- **THEN** the AI request answers 402 with the accounting service's reason and nothing is charged

#### Scenario: Personal limit wins over the global one

- **WHEN** a user has an enabled personal limit and a global limit exists
- **THEN** the personal limit is the one in force for that user; switched off or deleted, the global one applies again

### Requirement: Managing the AI spending limits

The operations under `portal/payment/servicelimit` SHALL need the billing service (403), a DocSpace admin
and a billing customer (404; a write also when the accounting service does not know the portal). Writes
also need the portal-settings right: `createServiceLimit` (`scope` required; 409 for a duplicate),
`updateServiceLimit`, `setParticipantServiceLimits` for up to 1000 `userIds`,
`disableParticipantServiceLimits`, `deleteServiceLimit`.

#### Scenario: Reading the limits

- **WHEN** a DocSpace admin calls `getServiceLimit`, `getTotalServiceLimit`, `getGlobalServiceLimit` or `getParticipantServiceLimits`
- **THEN** `getServiceLimit` answers the limit without spending, 404 for an `id` the portal has no limit with and 400 for an `id` below 1
- **AND** `getTotalServiceLimit` (with the spending of the period) and `getGlobalServiceLimit` answer 200 with a null `response` when that limit is not set
- **AND** `getParticipantServiceLimits` pages (`offset` 0, `limit` 25 by default, 400 out of range) the enabled limit in force for each user with its spending, a global one repeated for every user it applies to

#### Scenario: Changing, switching off and deleting limits

- **WHEN** a DocSpace admin calls `updateServiceLimit` with an `id` and some thresholds or `enabled`
- **THEN** only the sent fields change, an omitted threshold is kept, and an `id` the portal has no limit with answers 404
- **AND** `setParticipantServiceLimits` replaces each listed user's personal limit as a whole, switches it on and answers the count; a user listed twice gets one limit
- **AND** `disableParticipantServiceLimits` switches every personal limit off and answers the count, 0 on a repeat, leaving the portal and global limits as they are
- **AND** `deleteServiceLimit` answers 200 with no body and 404 on a repeat

#### Scenario: Create a personal limit

- **WHEN** a DocSpace admin posts scope `Custom` with a `userId`, `amountValue` 50 and period `Day`
- **THEN** the system answers 200 with the limit, writes "Service spending limit created" to the audit trail and tells the user and the administrators to re-read the limits

#### Scenario: Invalid create requests

- **WHEN** neither `amountValue` nor `quantityValue` is given, scope `Custom` lacks `userId`, another scope carries one, or `userId` is a system or unknown account
- **THEN** the system answers 400 for the body faults and 404 for the account

#### Scenario: Scope left out

- **WHEN** the body of the create call has `amountValue` and `period` but no `scope`
- **THEN** the system answers 400 naming `Scope` before the configuration check, instead of treating the limit as a portal-wide one

#### Scenario: Wallet never topped up

- **WHEN** a DocSpace admin of a billing customer whose wallet the accounting service does not know yet creates a limit, sets personal limits or disables them
- **THEN** the system answers 404 "Customer could not be found", as for a portal without billing, while the reads answer as if no limit existed

#### Scenario: Limit of another portal

- **WHEN** a DocSpace admin reads, updates or deletes a limit `id` that belongs to another portal or to another service group
- **THEN** the system answers 404 and nothing is sent to the accounting service for it

#### Scenario: Integration host without billing

- **WHEN** any caller uses a limit operation on an installation without a billing service
- **THEN** the system answers 403 for a signed-in caller and 401 for an anonymous one

### Requirement: A user's AI spending limit in the profile

The full profile of a user (`getUserById`, the people lists) SHALL carry `aiServicesLimit` — the personal
limit or else the global one, with `id`, `scope`, `amountValue`, `currency`, `period`, `amountConsumed`,
`periodEnd` — for a DocSpace admin and for the user themself; nothing for others, without a billing
service, when the portal is not a customer, or when no limit applies. It comes from a cache refreshed every
few minutes and kept while accounting is down. User socket events carry none.

#### Scenario: Global limit for a user never counted

- **WHEN** a global limit exists and a user has never used the AI services
- **THEN** the profile shows the global limit with `amountConsumed` 0 and `periodEnd` the end of the current calendar period (none for a lifetime limit)

#### Scenario: Accounting service unreachable

- **WHEN** the accounting service does not answer within a second and no limits are cached yet
- **THEN** the people list is served with `aiServicesLimit` empty rather than failing or waiting

### Requirement: Wallet movements

`getCustomerOperations` SHALL page the wallet movements for a DocSpace admin (`offset` 0 and `limit` 25 by
default, echoed with `totalQuantity`, `totalPage`, `currentPage`), filtered by `serviceName` (404 for a
name not sold), `startDate`/`endDate` in the portal time zone, `participantName`, `credit`, `debit`, `type`,
`status`, sorted by `orderBy`/`orderType`.

#### Scenario: Owner pages the movements

- **WHEN** the owner or a DocSpace admin calls `getCustomerOperations` without paging
- **THEN** `offset` is 0, `limit` 25, `totalQuantity` 0 or more and `collection` present; `orderBy` date descending returns the newest first

#### Scenario: Unknown participant

- **WHEN** `participantName` names nobody
- **THEN** the system answers 200 with an empty `collection`

#### Scenario: Participant whose name has an apostrophe

- **WHEN** a movement was caused by a member whose surname is `O'Hara`
- **THEN** its `participantDisplayName` is plain text, with `O'Hara` and not `O&#39;Hara`

#### Scenario: Movement of a kind this build does not know

- **WHEN** the accounting service returns a movement whose `type` this build does not know (a name added after the release, a number it does not define, a null)
- **THEN** the system answers 200 with `type` `Unknown` for that movement and the other movements of the page as they are

#### Scenario: AI paid with the portal's own keys

- **WHEN** `serviceName` is `ai-tools-byok` or `ai-search-byok`
- **THEN** the name is accepted when its AI service is sold, and each movement reads like its AI service with `byok` true and the AI `provider` that ran it
- **AND** the operations and usage report files mark those rows "(BYOK)"

#### Scenario: Period without a start

- **WHEN** `getCustomerOperations`, `getCustomerServiceUsage`, `getCustomerMonthlyUsage` or `getCustomerDeposits` is called without `startDate`
- **THEN** the period starts at the portal's creation moment taken as UTC, not shifted by the portal time zone, and ends now

### Requirement: Wallet usage per service and per month, and their reports

`getCustomerServiceUsage` SHALL sum the wallet movements of `getCustomerOperations` per service, also
filtered by `metadata` pairs (a pair with an empty or blank value is ignored), and `getCustomerMonthlyUsage`
per month. Each of the three reads SHALL have a report trio: create, get and terminate.

#### Scenario: BYOK totals merged

- **WHEN** `getCustomerServiceUsage` is called with `mergeByok=true`
- **THEN** each BYOK total is added into the total of its AI service, `byok` is false on every row, and the merged list is paged by `offset` and `limit`

#### Scenario: Usage per service

- **WHEN** the owner calls `getCustomerServiceUsage`, or a DocSpace admin with `serviceName` `ai-search`
- **THEN** every row carries `service`, `operationCount` and `totalAmount` of 0 or more, and the filtered answer holds `ai-search` rows only

#### Scenario: Operations report

- **WHEN** the owner or a DocSpace admin calls `createCustomerOperationsReport` for `ai-tools`, `backup` or `disk-storage-1-hour` and polls `getCustomerOperationsReport`
- **THEN** the task id starts with `DocumentBuilderTask_`, `isCompleted` turns true with `percentage` 100, an empty `error`, a `resultFileId` and a `resultFileUrl` of a document in My documents
- **AND** a Room admin, a User and a Guest get 403 "Access denied" on create, get and terminate, an anonymous caller 401

#### Scenario: Usage reports and stopping a report

- **WHEN** a DocSpace admin calls `createCustomerServiceUsageReport` (the filters of `getCustomerServiceUsage` but `mergeByok`) or `createCustomerMonthlyUsageReport` (only `startDate`, `endDate`) and polls `getCustomerServiceUsageReport` or `getCustomerMonthlyUsageReport`
- **THEN** each kind builds its own `xlsx` file in the caller's My documents, one job of a kind per user; the status read answers empty when the caller has no job of that kind
- **AND** `terminateCustomerOperationsReport`, `terminateCustomerServiceUsageReport` and `terminateCustomerMonthlyUsageReport` request a stop of the caller's job of that kind and remove it, answer 200 with no body also without a job, and leave a finished file in place

### Requirement: Bonus part of wallet movements and usage

`getCustomerOperations` SHALL give each movement `sources`, its parts per sub-account with `isBonus` and an
amount of zero or more, null when the accounting service gave no split; `getCustomerServiceUsage` SHALL do the
same per total, adding the parts up per sub-account when `mergeByok` merges totals. Bonus credits and
expirations SHALL be the movement kinds `GoodwillCredit` and `GoodwillExpiration`, and the `type` filter SHALL
reach the accounting service.

#### Scenario: Expired bonus and a charge paid partly by the bonus

- **WHEN** the accounting service lists the expired rest of a bonus and a charge paid partly from the bonus, both with negative parts
- **THEN** the expiration is `GoodwillExpiration` described "Bonus expiration" with one bonus part, and the charge has a bonus and a wallet part, all of them zero or more

#### Scenario: Refund of wallet money

- **WHEN** the accounting service lists a `Refund` movement, which has no service
- **THEN** the movement is described "Refund" with `quantity` 0

#### Scenario: Usage total with a split

- **WHEN** a usage total comes with its parts per sub-account
- **THEN** `sources` lists them with the bonus part marked by `isBonus`, and a total without a split has `sources` null

#### Scenario: BYOK totals merged with their splits

- **WHEN** `getCustomerServiceUsage` is called with `mergeByok=true` and both totals have splits
- **THEN** the merged total adds the parts up per sub-account, and it has no split when one of them had none

#### Scenario: Filter by kind

- **WHEN** `getCustomerOperations` is called with `type` `GoodwillCredit`
- **THEN** the accounting service is asked for that kind only

#### Scenario: Bonus columns in the report files

- **WHEN** the operations report is built without a name in `serviceName` (omitted, an empty list, or only empty names), or the service usage report is built
- **THEN** the operations file has "Credit", "Credit (bonuses)", "Debit" and "Debit (bonuses)" columns and the usage file a "Debit (bonuses)" column, each bonus column the bonus part of the amount next to it

#### Scenario: Operations report of a service has no credit columns

- **WHEN** `createCustomerOperationsReport` is called with one or more names in `serviceName`
- **THEN** the operations file has "Debit" and "Debit (bonuses)" and neither "Credit" nor "Credit (bonuses)", and every row has one value per column of the header

### Requirement: List of wallet top-ups

`getCustomerDeposits` SHALL page the payments into the wallet for a DocSpace admin (403 otherwise and
without billing, 401 anonymous), filtered by `startDate`/`endDate`, `status`, `initiator` and `metadata` pairs
(all of them must match; a pair with an empty or blank value is ignored), with `offset` of 0 or more
and `limit` 1–100 (400 otherwise) echoed with the totals. A portal without a customer or
a wallet, or whose customer billing fails to read, gets an empty result.

#### Scenario: Portal that never topped up

- **WHEN** the owner of a portal that is a billing customer but never paid into the wallet calls `getCustomerDeposits`
- **THEN** the system answers 200 with an empty result

#### Scenario: Top-ups that cannot be read

- **WHEN** the accounting service fails or does not answer when `getCustomerDeposits` reads the top-ups
- **THEN** the system answers 402, as `getDepositInvoice` does, and not an empty result; an answer that cannot be read is a 500

#### Scenario: Paging window of the top-up list

- **WHEN** `offset` is negative or `limit` is 0 or above 100
- **THEN** the system answers 400 naming the field, even on an installation without a billing service
- **AND** a period in which nothing was paid answers the requested `offset` and `limit` with an empty `collection`

### Requirement: Entries of the top-up list and the invoice of a top-up

Each entry of `getCustomerDeposits` SHALL have `id`, `date`, `amount`, `currency`, `status`, `initiator`
(null when accounting does not report it or reports an unknown kind) and `hasInvoice`.
`getDepositInvoice` SHALL answer the invoice page address of one top-up by `id`.

#### Scenario: Invoice of a card payment

- **WHEN** a DocSpace admin calls `getDepositInvoice` with the `id` of a top-up listed with `hasInvoice` true
- **THEN** the system answers 200 with the absolute address of the billing provider's invoice page, asked for anew on every call

#### Scenario: Top-up without an invoice

- **WHEN** the `id` names a top-up listed with `hasInvoice` false, a top-up of another portal, or the portal is not a customer
- **THEN** the system answers 404; when the accounting or billing service fails or does not answer, 402, so the client can retry
- **AND** the message of the 402 for a failed invoice link is a fixed text that does not repeat the status or the body billing answered with

### Requirement: Accounting price list of a wallet service

`getAccountingServicePrices` SHALL return to a DocSpace admin (403 otherwise and without the billing and
accounting services; 401 anonymous) the price records of one wallet service as the accounting service
keeps them — time unit, cost, resulting price, validity and status —
all records by default and the ones in force with `active=true`. `serviceName` is limited to 255
characters (400). The list is cached for all portals for up to an hour.

#### Scenario: Name length checked before the configuration check

- **WHEN** the owner asks for a service name of 256 characters, then of 255, on an installation without a billing service
- **THEN** the first answers 400 naming the length, the second 403 from the configuration check

### Requirement: Buying wallet services

`updateWalletPayment` SHALL require the billing service, a DocSpace admin and a customer, one wallet
product and `productQuantityType` `Set` or `Add` (400 "Invalid product quantity type"), each 402 for
an add-on on a restricted tariff. `Add` buys from the wallet (404 if known to have no sub-account and no
bonus not ended in the accounting currency; minimums: storage 100, Dev Pack 10, the current admins; 400
"Invalid quantity"). `Set` writes the next period's quantity, zero cancelling it.

#### Scenario: Owner adds, lowers and cancels storage

- **WHEN** the owner or a DocSpace admin buys 100 storage units with `Add`, schedules a lower quantity with `Set`, then cancels it with an empty `Set`
- **THEN** every answer is 200 `true`
- **AND** a Room admin, a User and a Guest get 403 "Access denied", an anonymous caller 401

#### Scenario: Price before buying

- **WHEN** the owner or a DocSpace admin calls `calculateWalletPayment` with 100 storage units and `Add`
- **THEN** the answer carries `operationId`, `amount`, `currency` USD and `quantity` 100, and nothing is bought
- **AND** when the billing service fails the answer is an empty body; `updateWalletPayment` answers `false` only for a `Set` the portal cannot apply (it does not have the service, or the change is not saved)

#### Scenario: Negative or non-numeric quantity

- **WHEN** the quantity is negative, a string or special characters
- **THEN** the system answers 400 ("Invalid quantity", or the JSON conversion error for a non-number)

#### Scenario: Wallet never topped up

- **WHEN** a customer with a linked card has never topped up the wallet, so the wallet has no sub-account, and `calculateWalletPayment` is called with 100 storage units and `Add`
- **THEN** with a bonus of 5 USD, or when the bonus read fails with 500, the call goes on to the price
- **AND** without a bonus it answers 404 "Subaccount could not be found"

### Requirement: Moving the subscription balance to the wallet

`getSubscriptionBalanceInfo` SHALL show the payer (403) the unused balance of the subscription period
(402 on trial or restricted plans, 404 without a subscription, 400 for a wallet plan).
`moveSubscriptionToWallet` SHALL, for the payer with a payment method set (403), take a wallet
administrators plan only (400 "Invalid product") in a count over 0 and not under the portal's administrators (400),
move the balance, pay price times count from the wallet (402 if short) and buy the administrators.

#### Scenario: Fewer administrators than the portal has

- **WHEN** the payer asks for fewer administrators than the portal already has
- **THEN** the system answers 400 "Invalid quantity" and nothing is moved

#### Scenario: Price of the administrators product

- **WHEN** the price of the product is 0, or the payer is not a DocSpace admin
- **THEN** the price is still read from the quota itself, so a zero price is valid and no top-up is asked for

#### Scenario: Portal without a subscription

- **WHEN** the payer of a portal marked paid without a provider subscription calls `getSubscriptionBalanceInfo`, or `moveSubscriptionToWallet` without a payment method set
- **THEN** the first answers 402 with an empty body and the second 403

#### Scenario: Bonus covers part of the price

- **WHEN** the administrators cost 40 USD, the moved balance leaves 0 in the wallet and the bonus holds 15 USD
- **THEN** the wallet is topped up by 25 USD and the administrators are bought

#### Scenario: Monthly or yearly plan

- **WHEN** the payer names `adminwallet` or `adminwalletyear`
- **THEN** the call goes on to the count checks for either
- **AND** any other wallet product answers 400 "Invalid product"

### Requirement: Paying from the wallet with the bonus counted

When `moveSubscriptionToWallet` or the administrators renewal pays from the wallet, the server SHALL top it up
only for what the wallet and the bonus lack, both read again after each top-up. The bonus SHALL
be the rest of the credits in the wallet currency not ended at the read, capped by the sub-account (the
sub-account without `lots`); one unreadable before the first top-up counts as none, a later failed read keeps
the last. Add-on renewals and delayed, missing or expired methods get none.

#### Scenario: Bonus covers the price

- **WHEN** a renewal costs 40 USD, the wallet holds 0 and the bonus 40 USD
- **THEN** the wallet is not topped up and the renewal goes on

#### Scenario: Bonus covers part of the price

- **WHEN** a renewal costs 40 USD, the wallet holds 0, the bonus 15 USD and the payment method is a card that is set
- **THEN** the wallet is topped up by 25 USD

#### Scenario: Bonus spent during the top-up

- **WHEN** a payment costs 40 USD, the wallet holds 0, the bonus 15 USD, and a charge spends 10 USD of it while the wallet is topped up by 25 USD from a card that is set
- **THEN** the wallet is topped up again by 10 USD

#### Scenario: Bonus in another currency

- **WHEN** the administrators cost 40 USD, the wallet holds 0, the bonus 40 EUR and the payment method is a card that is set
- **THEN** the bonus is not counted and the wallet is topped up by 40 USD

#### Scenario: Bonus credit that has ended

- **WHEN** a payment costs 50 USD, the wallet holds 10 USD, and the only bonus credit, 15 USD, ended an hour ago but is still on the sub-account, and the payment method is a card that is set
- **THEN** the wallet is topped up by 40 USD

#### Scenario: Bonus that cannot be read

- **WHEN** a payment costs 50 USD, the wallet holds 10 USD, and the accounting service answers the bonus read with 400 or with a page that is not JSON, and the payment method is a card that is set
- **THEN** the wallet is topped up by 40 USD, as if there were no bonus

#### Scenario: Bonus unreadable after a top-up

- **WHEN** a payment costs 40 USD, the wallet holds 0, the bonus 15 USD, the wallet is topped up by 25 USD and the bonus then cannot be read
- **THEN** the 15 USD read before still count and no second top-up is made

#### Scenario: Wallet never topped up

- **WHEN** a payment costs 30 USD, the payment method is a card that is set and the wallet has no sub-account, as for a customer who has never topped it up
- **THEN** with a bonus of 50 USD the wallet is not topped up, and without a bonus it is topped up by 30 USD

#### Scenario: Delayed payment method

- **WHEN** the payment method is delayed, the payment costs 30 USD, the wallet holds 5 USD and the bonus 25 USD
- **THEN** no top-up is made and the payment goes on

### Requirement: Active services

`getActiveServices` SHALL list to a DocSpace admin (403 otherwise and without billing) the wallet services
in force: the active additional quotas of the tariff that are wallet products or the Docs Connect trial,
with their quantity, plus the services switched on by hand, each with its limits and usage where known;
AI services SHALL be left out while AI is disabled for the portal.

#### Scenario: Storage bought and backup switched on

- **WHEN** a portal has 100 storage units active in its tariff and backup switched on
- **THEN** `getActiveServices` lists storage with quantity 100 and backup without one

### Requirement: AI prices and model restrictions

`getAiPrices` SHALL need the billing service and the AI gateway (403) and a DocSpace admin, and return
chat, embedding, image and web search prices with `currency`. `getRestrictedAiModels` SHALL return
`models`, the barred chat models: empty to any member while billing or AI tools is off, else to a DocSpace
admin (402 without a billing customer). `setRestrictedAiModels` SHALL require the portal-settings right, a
DocSpace admin, a customer and AI tools on (403), and `models` with no null entry.

#### Scenario: Null entry rejected before the configuration check

- **WHEN** the owner sends `models` `[null]` or `["openai/gpt-4o", null]`
- **THEN** the system answers 400 naming `Models`

#### Scenario: Valid set on a host without billing

- **WHEN** the owner sends `["openai/gpt-4o"]` or `[]` on an installation without a billing service or AI gateway
- **THEN** the body passes validation and the system answers 403

#### Scenario: Restriction read back

- **WHEN** the owner or a DocSpace admin stores one model id and reads `getRestrictedAiModels`
- **THEN** `models` equals that one id, and the stored set is replaced as a whole on every write

#### Scenario: Model running on a key of the portal

- **WHEN** the portal has a BYOK key for a model and calls `getAiPrices`
- **THEN** that model is marked `byok` and priced by the key's provider, or by the built-in provider when the key's provider has no price

### Requirement: Unreadable answers of the payment services

An answer of the billing, accounting or DocsCloud service that cannot be read SHALL NOT be taken for a
refusal: the operation fails with 500, not 402, and no refusal path (an unpaid portal, a dropped schedule)
acts on it. A charge, a trial or a renewal whose answer cannot be read SHALL be an unknown outcome instead,
never retried as if refused. Error messages SHALL name the call, never the service address or portal key.

#### Scenario: Proxy page instead of the answer

- **WHEN** a payment service answers with something that is not its contract, such as an HTML page
- **THEN** the operation answers 500 and the message names the method and route template of the call only

#### Scenario: Renewal answer unreadable

- **WHEN** the answer to a subscription renewal cannot be read
- **THEN** the renewal is checked again on the following runs and its payment is not sent again; the failure letter is sent only if billing still reports the subscription not extended ten minutes later, or gives no answer for thirty minutes

### Requirement: Paid seats and tariff limits

The number of DocSpace admins and Room admins a portal may hold SHALL be the `manager` count of its tariff;
the checks are in `quotas` ("Count limits of the tariff"): the invitation link of a paid role answers 402
once the paid seats are used up, a bulk invitation over the limit is refused as a whole, and the same
checks answer 402 "Your pricing plan does not support this option" while the tariff is restricted. Buying
`Admin` units from the wallet SHALL raise the seats of a hosted portal.

#### Scenario: Paid seats used up

- **WHEN** the portal's paid-user limit is reached and the owner reads the invitation link of DocSpace admin or Room admin
- **THEN** the system answers 402

### Requirement: Payment changes are announced

When a re-read tariff differs from the cached one the server SHALL push the new storage, paid-user and
room limits to the portal's clients as quota feature values, and the free flag when it changed; a top-up
pushes the balance; a switched AI tools service pushes the AI configuration; a changed AI spending limit
sends `change-service-limits` (service group, limit id) to those who may read it — every user for a global
limit, the administrators and the user concerned otherwise.

#### Scenario: Plan bought

- **WHEN** the billing service reports a bought plan with a larger storage allowance
- **THEN** every connected client of the portal receives the new `total_size` and `manager` values

#### Scenario: Personal limits set in bulk

- **WHEN** a DocSpace admin sets a personal limit for a list of users
- **THEN** each of those users and every administrator receives the re-read event in their personal room

### Requirement: Audit trail of payment changes

A subscription change, a wallet top-up (manual or automatic), a change of the top-up
settings, a switch of a wallet service, a change of the restricted AI models, a subscription balance moved
to the wallet, a sales request, and the creation, update, bulk set, bulk disable and deletion of an AI
spending limit SHALL each write one audit event; reads, price calculations and the checkout URLs SHALL
write none. A renewal resumed after it was started SHALL write one when billing reports it extended.

#### Scenario: Top-up audited

- **WHEN** the payer tops the wallet up by 10 USD
- **THEN** the audit trail of `history-and-audit` shows the top-up with "10 USD"

#### Scenario: Renewal interrupted after its audit event

- **WHEN** the service stops after writing the audit event of an automatic renewal and before closing that renewal
- **THEN** the resumed renewal finds the subscription extended and writes the event again: two events for one renewal

#### Scenario: Personal limit audited with its user

- **WHEN** a personal AI spending limit is created, updated or deleted
- **THEN** the audit record names the service group, the scope and the user's name, and targets the user's id

### Requirement: Grace period of a delayed payment method

A hosted portal in the grace period SHALL be restricted unless its billing customer pays by a delayed method
(`isDelayedPaymentMethod` of `getCustomerInfo`, as billing last reported it). A restricted tariff refuses what the grace period refuses; an
unrestricted one SHALL let those actions through as a paid tariff does, keeping `state` Delay, `delayDueDate`,
the grace letters and the payment URL. NotPaid and the grace period of a self-hosted installation SHALL always be
restricted.

#### Scenario: Grace period with a delayed payment method

- **WHEN** the due date of a hosted portal's plan was two days ago, within the portal's grace days, and its billing customer has a delayed payment method
- **THEN** `getPortalTariff` reports `state` Delay and `restricted` false
- **AND** the owner creates the invitation link of a Room admin with 200 and adds a Room admin, who keeps that type

#### Scenario: Grace period without a delayed payment method

- **WHEN** the due date of a hosted portal's plan was two days ago, within the portal's grace days, and its billing customer pays by card
- **THEN** `getPortalTariff` reports `state` Delay and `restricted` true
- **AND** creating the invitation link of a Room admin answers 402 "Your pricing plan does not support this option"

#### Scenario: Grace period over with a delayed payment method

- **WHEN** the due date of a hosted portal's plan passed more than the grace days ago and its billing customer has a delayed payment method
- **THEN** `getPortalTariff` reports `state` NotPaid and `restricted` true, and the payment gate answers 402 to reading the portal logo

#### Scenario: Portal that is not a billing customer

- **WHEN** a hosted portal is in the grace period and billing reports no customer for it
- **THEN** `getPortalTariff` reports `restricted` true

### Requirement: Delayed payment method when billing does not answer

Without a customer answer, the last answer of billing for the portal SHALL decide for the grace days plus one
after it was given, while the distributed cache answers; with none, the grace period SHALL be restricted. A
changed answer SHALL take effect once a call reads the customer again after its 10-minute cache, at once after
`getCustomerInfo` or `getPortalTariff` with `refresh=true`, and SHALL queue `change-tariff` to the portal's
quota room once remembered.

#### Scenario: Billing fails after a delayed answer

- **WHEN** billing reported a delayed payment method for a portal in the grace period and then answers the customer request with 500
- **THEN** `getPortalTariff` keeps reporting `restricted` false and creating the invitation link of a Room admin answers 200

#### Scenario: Billing fails with no earlier answer

- **WHEN** a portal in the grace period has never had a customer answer from billing and billing answers the customer request with 500
- **THEN** `getPortalTariff` reports `restricted` true

#### Scenario: Customer switches to a delayed payment method

- **WHEN** the billing customer of a portal in the grace period switches from card to a delayed payment method and a DocSpace admin calls `getCustomerInfo` with `refresh=true`
- **THEN** `change-tariff` is queued for the portal's quota room and `getPortalTariff` reports `restricted` false

#### Scenario: Refresh of the tariff after a switch

- **WHEN** the billing customer of a portal in the grace period switches from card to a delayed payment method and a member calls `getPortalTariff` with `refresh=true`
- **THEN** it reports `restricted` false

### Requirement: Restricted flag of the tariff

`getPortalTariff` SHALL give `restricted` to every member who gets `state`: true while the tariff refuses what
the grace period refuses (a restricted grace period, NotPaid), false on a trial, a paid tariff and an
unrestricted grace period.

#### Scenario: Paid tariff

- **WHEN** any member of a portal on a paid or free plan calls `getPortalTariff`
- **THEN** `restricted` is false

#### Scenario: Not paid

- **WHEN** a member of a NotPaid hosted portal calls `getPortalTariff`
- **THEN** `state` is NotPaid and `restricted` true

### Requirement: Tariff writes are announced

Every write of a tariff, and its deletion, SHALL send `s:change-tariff`, with no data, to the quota room of each
portal it applies to, then the storage, paid-user and room limits of the written tariff as quota feature values and
the free flag when it changed. The shared tariff of a self-hosted installation applies to every active portal, the
default tariff of a hosted one to none. These are best effort: what cannot be read or sent is logged and left out,
and never fails the write.

#### Scenario: Shared tariff written

- **WHEN** the background re-read of a self-hosted installation brings its trial end closer
- **THEN** every active portal's quota room receives `s:change-tariff` and the quota feature values of the tariff

#### Scenario: Tariff deleted

- **WHEN** the tariff of a self-hosted installation is deleted, as when a license is rejected
- **THEN** every active portal's quota room receives `s:change-tariff` and no quota feature value

#### Scenario: Tariff day passed

- **WHEN** a trial tariff becomes not paid only because its end day passed, with no write
- **THEN** no `s:change-tariff` is sent; a client reads the new state when it reads the tariff again

#### Scenario: Quota of the tariff unreadable

- **WHEN** the quota of a written tariff cannot be read
- **THEN** the portals receive `s:change-tariff` without quota feature values, and a warning is logged

#### Scenario: Portals unreadable

- **WHEN** the portals of a written tariff cannot be read
- **THEN** nothing is sent, a warning is logged, and the write stands

#### Scenario: Event cannot be queued

- **WHEN** a tariff write cannot queue the event for a portal
- **THEN** the write stands and one warning names the number of portals not told

### Requirement: Yearly administrators plan paid from the wallet

`updateWalletPayment` SHALL take the product `adminwalletyear`, the administrators plan paid from the wallet
with the `year` feature, under the rules of `adminwallet`, and `getPaymentQuotas` with `wallet=true` lists
it. The billing service decides the purchase and its period. With `Add`, the call SHALL refuse one
administrators plan while the tariff holds the other with its period not ended (400 "Quota is already set").

#### Scenario: Yearly plan bought from the wallet

- **WHEN** the owner calls `updateWalletPayment` with `Add` and `adminwalletyear` in a count not below the portal's administrators, and the tariff holds no wallet administrators plan
- **THEN** the system answers 200 `true`
- **AND** the billing service is asked for the yearly product in that count

#### Scenario: Fewer administrators than the portal has

- **WHEN** the owner calls `updateWalletPayment` with `Add` and `adminwalletyear` in a count below the portal's administrators, and the plan is not active
- **THEN** the system answers 400 "Invalid quantity" and nothing is bought

#### Scenario: The other administrators plan is in force

- **WHEN** the owner calls `updateWalletPayment` with `Add` for `adminwalletyear` while the tariff holds `adminwallet` with a due date in the future, or for `adminwallet` while it holds `adminwalletyear` with a due date in the future
- **THEN** the system answers 400 "Quota is already set" and nothing is paid

#### Scenario: Both plans asked for at the same moment

- **WHEN** two `updateWalletPayment` requests with `Add`, one for `adminwallet` and one for `adminwalletyear`, reach a portal without an administrators plan together, and the billing service lists a product as paid once it sells it
- **THEN** one answers 200 `true`, the other 400 "Quota is already set", and the billing service is asked for one product

#### Scenario: The other administrators plan has ended

- **WHEN** the due date of the other administrators plan in the tariff has passed and the owner calls `updateWalletPayment` with `Add` for `adminwalletyear` or `adminwallet`
- **THEN** the system answers 200 `true` and the billing service is asked for that product

#### Scenario: More administrators of the plan the portal holds

- **WHEN** the tariff holds `adminwalletyear` in force and the owner calls `updateWalletPayment` with `Add` and `adminwalletyear`
- **THEN** the system answers 200 `true` and the billing service is asked for the yearly product

#### Scenario: Next quantity of a plan the portal does not hold

- **WHEN** the tariff holds `adminwallet` and the owner calls `updateWalletPayment` with `Set` and `adminwalletyear`
- **THEN** the system answers 200 `false` and nothing is bought

#### Scenario: Yearly plan in the catalogue

- **WHEN** the owner calls `getPaymentQuotas` with `wallet=true` on a hosted portal
- **THEN** the list holds the yearly plan with the `year` feature, at the catalogue price of 220 when the accounting service gives no price for `adminyear`

#### Scenario: Seats of the yearly plan

- **WHEN** the tariff holds 3 units of `adminwalletyear` next to a storage add-on
- **THEN** the merged quota of the portal carries 3 paid seats (`manager`), the price of 660 and the `year` feature, as `Admin` units give the seats of "Paid seats and tariff limits"

### Requirement: An administrators plan is bought on the billing service's own answer

Before `updateWalletPayment` with `Add` buys `adminwallet` or `adminwalletyear`, it SHALL ask the billing
service for the portal's current payments and check the other plan on that answer. If the billing service
answers with an error or cannot be reached, the call answers 402 and buys nothing. If another such purchase
holds the portal's lock until the wait for it ends, the call answers 409 and buys nothing.

#### Scenario: Billing service does not list the payments

- **WHEN** the owner calls `updateWalletPayment` with `Add` for `adminwallet` or `adminwalletyear` and the billing service answers 500 to the request for the current payments
- **THEN** the system answers 402 "Billing request failed", and neither a purchase nor a deposit is sent to the billing service

#### Scenario: Answer that is not a list of payments

- **WHEN** the owner calls `updateWalletPayment` with `Add` for `adminwalletyear` and the request for the current payments is answered 200 with an HTML page
- **THEN** the system answers 500, and neither a purchase nor a deposit is sent to the billing service

#### Scenario: Billing service knows no payment of the portal

- **WHEN** the owner calls `updateWalletPayment` with `Add` for `adminwalletyear` and the billing service answers the request for the current payments with "error: cannot find"
- **THEN** the system answers 200 `true` and the billing service is asked for the yearly product

### Requirement: Moving a subscription keeps its period

`moveSubscriptionToWallet` SHALL move a subscription to the administrators plan of its own period only:
`adminwalletyear` for a subscription that carries the `year` feature, `adminwallet` for one that does not.
The plan of the other period answers 400 "Invalid product" before the balance is moved.

#### Scenario: Plan of the other period

- **WHEN** the payer of a portal on a paid yearly subscription calls `moveSubscriptionToWallet` with `adminwallet`, or the payer of one on a paid monthly subscription calls it with `adminwalletyear`
- **THEN** the system answers 400 "Invalid product", the balance is not moved and nothing is bought

#### Scenario: Yearly subscription to the yearly plan

- **WHEN** the payer of a portal on a paid yearly subscription calls `moveSubscriptionToWallet` with `adminwalletyear` for 2 administrators, with an empty wallet, no bonus and nothing left of the period to move
- **THEN** the wallet is topped up by 440 USD and the billing service is asked for 2 of the yearly product

### Requirement: Yearly administrators plan as a wallet service

`getWalletService` SHALL answer `service` `AdminYear` with the yearly administrators plan on a hosted portal:
its `serviceName` `adminyear` and its price. The `serviceName` filter of `getCustomerOperations` SHALL take
`adminyear` and pass the request to the accounting service.

#### Scenario: Yearly plan read as a service

- **WHEN** the owner calls `getWalletService` with `service` `AdminYear` on a hosted portal
- **THEN** the system answers 200 with `serviceName` `adminyear`, at the catalogue price of 220 when the accounting service gives no price for it

#### Scenario: Wallet movements of the yearly plan

- **WHEN** a billing customer calls `getCustomerOperations` with `serviceName` `adminyear`
- **THEN** the system answers 200 with what the accounting service returns
