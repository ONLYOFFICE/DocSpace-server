# Spec Delta

## ADDED Requirements

### Requirement: Currency of the wallet

The wallet SHALL be charged, topped up and renewed in the currency of its account. A portal without an account
SHALL get the currency of the request region when the accounting service opens accounts in it, else the default
currency. `getCheckoutSetupUrl`, `applyPromoCode`, `topUpDeposit` and `moveSubscriptionToWallet` SHALL answer
502 when the accounting service gives no answer or a server error to the question of that currency, instead of
guessing.

#### Scenario: Portal with an account

- **WHEN** the account of the portal is in EUR and the owner opens `getCheckoutSetupUrl` from the United States
- **THEN** the billing service is told EUR as the currency of the wallet

#### Scenario: Service that does not mark its currencies

- **WHEN** no currency of the accounting service is marked as open for accounts
- **THEN** the default currency of the installation is the currency of a new account

#### Scenario: Account cannot be read

- **WHEN** the accounting service answers the balance read with a server error
- **THEN** `getCheckoutSetupUrl` and `applyPromoCode` answer 502, and no code is redeemed

### Requirement: Showing the prices of wallet services

`getPaymentQuotas`, `getWalletServices`, `getWalletService`, `getQuotaPaymentInformation` and
`getUpcomingPayments` SHALL show a wallet service at its price in the currency of the wallet when it has one,
else at its base price in its own currency; the first four do so for a DocSpace admin. The current quota SHALL
show the total for the bought quantity. An account or prices that cannot be read in time SHALL leave the base
prices, also for a minute after.

#### Scenario: Service priced in the currency of the account

- **WHEN** the account is in EUR and `backup` is priced at 10 USD and 9 EUR
- **THEN** `getWalletService` shows 9 EUR

#### Scenario: Current plan paid from the wallet

- **WHEN** the portal bought 3 administrators at 20 USD, priced at 18 EUR, and the account is in EUR
- **THEN** `getQuotaPaymentInformation` shows 54 EUR

#### Scenario: Balance cannot be read

- **WHEN** the accounting service fails the balance read
- **THEN** the prices are the base ones, for up to a minute without asking again, and a purchase made meanwhile still reads the balance itself

#### Scenario: Prices cannot be read

- **WHEN** the account is in EUR and the accounting service fails the read of the prices
- **THEN** the services whose prices are not in the cache are shown at their base prices, for up to a minute without asking again

### Requirement: Usage in several currencies

Usage totals SHALL have one row per currency of the operations, with `accountAmount` in `accountCurrency` for
what they took from the wallet. A total merged by `mergeByok` SHALL carry both only when every part has an amount
in the same currency. The monthly usage report SHALL have a row for each currency of a month.

#### Scenario: Month with two currencies

- **WHEN** a month has 10 USD and 5 EUR of spending
- **THEN** the monthly report has two rows for that month

#### Scenario: Merged total without one amount

- **WHEN** one of two merged totals has no `accountAmount`
- **THEN** the merged row has neither `accountAmount` nor `accountCurrency`

## MODIFIED Requirements

### Requirement: Prices are resolved per region and cached

The price of a plan SHALL be the one in the currency of the request region, else the one in the default
region's currency, else the stored one; a wallet service skips the first. Wallet prices SHALL NOT decide the
region of the plans. Prices SHALL be asked once per product list and kept for an hour (minutes in memory); a
failing payment service costs only its own products their price for that request. A product the service does
not price is remembered as unpriced too.

#### Scenario: One payment service down

- **WHEN** the accounting service fails while the billing service answers
- **THEN** the billing-priced products keep their prices, the accounting-priced ones come back unpriced, and the accounting service is asked for the base prices again once the quota list is built again, within ten minutes

#### Scenario: Wallet service priced in the currency of the region only

- **WHEN** the request comes from a region whose currency only a wallet service has a price in
- **THEN** the plans are priced in the currency of the default region

### Requirement: Upcoming payments

`getUpcomingPayments` SHALL list, to a caller with the portal-settings right (403 otherwise, 401
anonymous), one entry per quota of the tariff charged next, with `id`, `name`, `title`, `unitOfMeasure`,
`quantity`, `wallet`, `dueDate`, `amount` (unit price times quantity) and `currency` ("Showing the prices of
wallet services"). Overdue and unpriced quotas SHALL be skipped; one with a switch scheduled SHALL be listed as
the quota it switches to. It answers also while the payment has lapsed.

#### Scenario: Free portal

- **WHEN** the owner of a portal on the free plan calls `getUpcomingPayments`
- **THEN** the system answers 200 with an empty list

### Requirement: Wallet top-up

`topUpDeposit` SHALL require the billing service, a customer (404) and the payer (403), the `currency` of the
account or, without one, a currency open for accounts (400 "Unsupported currency"), a whole `amount` from 1 to
999999 (400), and a payment method set (403 "Customer payment method is not set"). It
charges that method, credits the wallet, writes an audit event and answers `true`; with an immediate
payment method it pushes the balance to the clients and re-arms the low-balance letter.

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

#### Scenario: Account in a currency no longer open

- **WHEN** the wallet account is in EUR and the accounting service opens accounts in USD only
- **THEN** a top-up in EUR is charged, and one in USD answers 400 "Unsupported currency"

#### Scenario: Account cannot be read before the top-up

- **WHEN** the accounting service answers the balance read of `topUpDeposit` with a server error
- **THEN** the system answers 502 and nothing is charged

### Requirement: Accounting price list of a wallet service

`getAccountingServicePrices` SHALL return to a DocSpace admin (403 otherwise and without the billing and
accounting services; 401 anonymous) the price records of one wallet service as the accounting service
keeps them — time unit, cost, resulting price, `currencyId` with its code `currency` (null when unknown),
validity and status — all by default and the ones in force with `active=true`. `serviceName` is limited to 255
characters (400). The list is cached for all portals for up to an hour.

#### Scenario: Name length checked before the configuration check

- **WHEN** the owner asks for a service name of 256 characters, then of 255, on an installation without a billing service
- **THEN** the first answers 400 naming the length, the second 403 from the configuration check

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
- **THEN** the price the services give (cached for up to an hour) is still taken, so a zero price is valid and no top-up is asked for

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

#### Scenario: Account in another currency than the base price

- **WHEN** the account is in EUR, the plan has no EUR price and the accounting service converts USD to EUR
- **THEN** the amount to pay is the base price at that rate, rounded up to cents, and a missing part is topped up in EUR
- **AND** when that amount has risen once the balance is moved, the new one is paid; when it cannot be read then, the one from before the move is
- **AND** when it has risen once the top-up is in the wallet, the wallet is topped up once more to the new one, in five deposits at most

#### Scenario: Move changes the currency of the account

- **WHEN** the portal has an empty account in USD, or none, and the account is in EUR after the move
- **THEN** the price is taken, topped up and paid in EUR
- **AND** when the account cannot be read after the move, the system answers 502, charges nothing and buys nothing

#### Scenario: Account, price or rate cannot be read

- **WHEN** before the move the accounting service answers one of these reads with a server error, has no rate now (`exchange_rate_unavailable`) or is older than the rate request (404 or `validation_error`)
- **THEN** the system answers 502 and moves nothing
- **AND** when neither the service nor the cache of its prices (an hour) has a price of the plan in the currency of the account or a base price, the system answers 502 and moves nothing
- **AND** when the service does not know one of the currencies (`bad_request`), the system answers 402 and moves nothing

### Requirement: Moving a subscription keeps its period

`moveSubscriptionToWallet` SHALL move a subscription to the administrators plan of its own period only:
`adminwalletyear` for a subscription that carries the `year` feature, `adminwallet` for one that does not.
The plan of the other period answers 400 "Invalid product" before the balance is moved.

#### Scenario: Plan of the other period

- **WHEN** the payer of a portal on a paid yearly subscription calls `moveSubscriptionToWallet` with `adminwallet`, or the payer of one on a paid monthly subscription calls it with `adminwalletyear`
- **THEN** the system answers 400 "Invalid product", the balance is not moved and nothing is bought

#### Scenario: Yearly subscription to the yearly plan

- **WHEN** the payer of a portal on a paid yearly subscription calls `moveSubscriptionToWallet` with `adminwalletyear` for 2 administrators, with an empty wallet, no bonus and nothing left of the period to move, and the accounting service prices the plan at 220 USD
- **THEN** the wallet is topped up by 440 USD and the billing service is asked for 2 of the yearly product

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
- **AND** when the amount to pay has risen meanwhile, the wallet is topped up once more to the new one, in five deposits at most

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

- **WHEN** the due date of an additional wallet service comes near while the portal's tariff is restricted and no renewal of its main plan is under way
- **THEN** it is not renewed and no failure letter is sent, also when a stopped service left its renewal unfinished before the payment was requested

#### Scenario: Additional wallet service while the main plan is being renewed

- **WHEN** the due date of an additional wallet service comes near, or its interrupted renewal is resumed, while the tariff is restricted and the renewal of the main plan is not settled yet
- **THEN** it waits, and is paid once the tariff is in force again; when the renewal of the main plan is still not settled thirty minutes after that of the service was queued or last started, the failure letter is sent instead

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

#### Scenario: Currency or amount of the renewal unknown

- **WHEN** the balance, the price or the exchange rate cannot be read, or the plan has no price now, before a renewal pays
- **THEN** nothing is topped up or paid, and the renewal is tried again on the following runs; the failure letter is sent by the first run that fails so thirty minutes or more after the renewal was queued or last started
- **AND** a renewal the service stops during such a read is left for the next start, without the letter

#### Scenario: Currency of the renewal unknown to the accounting service

- **WHEN** the plan has no price in the currency of the account and the accounting service does not know one of the two currencies (400 `bad_request`)
- **THEN** nothing is paid and the failure letter is sent at once

### Requirement: Automatic top-up settings

`getTenantWalletSettings` SHALL answer a DocSpace admin (403 otherwise, 401 anonymous) with the stored settings
or defaults, also without billing, a stored `currency` shown as the readable account's. `setTenantWalletSettings`
SHALL require the payer (403) and a balance (404), take `settings`: `enabled`, `minBalance` 5–1000, `upToBalance` 6–5000 above `minBalance` (400 naming `UpToBalance`), and a `currency`, if
sent, of the account and a sub-account (400 "Unsupported currency").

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
- **AND** when the account names a currency the wallet has no sub-account in, the error says so, also for that currency
- **AND** the payer of a wallet whose account is in EUR stores `currency` `EUR`

#### Scenario: Enabling re-arms the warning

- **WHEN** the payer stores `enabled` true
- **THEN** the stored low-balance warning state is reset so the next dip is reported again
- **AND** a save with `enabled` false keeps that state and resets `lowBalanceThreshold` to the default instead

#### Scenario: Stored currency is not the currency of the account

- **WHEN** settings are stored in USD and the wallet account is in EUR
- **THEN** the wallet settings read answers `currency` EUR, and a write with USD answers 400

#### Scenario: Wallet without a balance

- **WHEN** the payer of a portal without a wallet saves the settings
- **THEN** the system answers 404 "Balance could not be found"

#### Scenario: Settings saved without a currency

- **WHEN** the payer of a wallet in EUR stores `enabled` true without `currency`
- **THEN** the settings are stored, the read answers them without a currency, and no automatic top-up is made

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

#### Scenario: Stored currency gives way to the account's

- **WHEN** automatic top-up is on with a `currency` of USD stored, the account is in EUR and its balance is below `minBalance`
- **THEN** the job charges the payment method in EUR; with no `currency` stored it charges nothing
