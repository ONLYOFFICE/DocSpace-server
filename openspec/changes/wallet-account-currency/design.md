# Design

## Context

The currency of an account cannot be changed once its money is in it, and the accounting service answers for the
account, the prices and the rate in separate requests, each of which can fail.

## Goals / Non-Goals

- Goal: no amount is charged and no account is opened in a guessed currency.
- Goal: a page of prices opens also while the accounting service does not answer.
- Non-goal: moving an account to another currency.

## Decisions

1. **Two kinds of reads.** What decides about money throws (`WalletCurrencyHelper.GetWalletCurrencyAsync`,
   `GetWalletAmountAsync`); what shows a price falls back to the base price (`GetShown*`, `FindShown*`). One soft read
   for both was rejected: a failure looked like a portal without an account.
2. **The strict balance read does not touch the cache** (`ITariffService.ReadCustomerBalanceAsync`).
   `GetCustomerBalanceAsync` keeps a failure for ten minutes, so opening a price list during a failure would have
   blocked purchases after it.
3. **The currency of the account is not cached**: the accounting service may still change it before the account has
   money of its own.
4. **A price is asked by the service name** (`TenantQuota.GetPriceId`). `GetPaymentId` gives the product ID, which the
   subscription calls of the billing service need, so it stays as it is.
5. **A renewal waits instead of failing** when it cannot learn its currency or amount. Nothing has been paid at that
   point, so the entry goes back as it was read, bounded by `WalletRenewalRules.CanWaitForBilling`.

6. **A definite refusal does not wait.** When the accounting service does not know one of the currencies
   (`bad_request`), the renewal ends with the failure letter at once. A rate it does not have now
   (`exchange_rate_unavailable`) and a service older than the request (404, or 400 `validation_error` when it takes
   the route for a currency ID) are failures, and the renewal waits. A stop of the service during the reads leaves the
   entry as it was. Both are decided in `WalletRenewalRules.OutcomeOfUnreadPrice`.
7. **A failed read for display is remembered for a minute** in the memory of the process, under keys of its own, so an
   outage costs a page one wait and one log line per read of `WalletCurrencyHelper`. The base prices of the quota list are
   read before, without that limit. The reads that decide about money do not look at it.
   A failure of the prices is remembered per service, as each payment service fails for its own. The account, the prices
   and the currencies each have the whole limit: with one limit for all, a slow account of one portal would have counted
   as a failure of the prices, which every portal shares.
8. **Stored top-up settings are not migrated.** The read shows the currency of the account and the job tops up in it;
   the stored value stays until the next save. Settings stored without a currency keep none and top up nothing.

9. **What is charged is priced from the services, not from the quota.** The quota may hold the stored price or one
   read earlier; the price of the services is at most as old as their cache (an hour), so a price withdrawn meanwhile
   still counts until then. A service without a price in force, which the accounting service answers as 0 without a price
   in the base currency, is a failure before any money moves
   (`WalletServiceNotPricedException`): the stored price would have the wallet topped up for what is not sold now. "No
   price" is asked again by the move and by the renewal of the main plan, also while the lists have it in their cache.
10. **One silence of the accounting service per question and run.** After a read of the account without an answer the
   other renewals that may still wait do not read theirs (`WalletRenewalAccountingSilence`); the same goes for the amount
   of a plan in a currency. One silence for all questions was rejected: a rate that is never answered would have held the
   renewals that need no rate. A service that answers with an error is asked by every renewal.

Existing behaviour the design relies on, all in `billing`: "Buying wallet services" (the purchase is in the currency it
is given), "Automatic top-up and low-balance watch" (settings without a currency top up nothing).

## Risks / Trade-offs

- `moveSubscriptionToWallet` of a portal without an account learns the final currency only after the move: it reads the
  account again, and the amount when the currency is another one; a failure there comes after the subscription has ended, and the money stays in the wallet.
- A price list asks for the balance whenever a listed service has a price in another currency than its base one;
  the wait for each read of `WalletCurrencyHelper` is limited (`WalletCurrencyHelper._shownReadTimeout`), so a page waits
  longer when several of them are slow.
- For up to a minute after a failure a page goes on showing base prices although the accounting service answers again.
