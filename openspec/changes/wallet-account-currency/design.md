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
   money of its own. So `moveSubscriptionToWallet`, whose move brings that money, reads the account again after it, also
   for a portal that had one.
4. **A price is asked by the service name** (`TenantQuota.GetPriceId`). `GetPaymentId` gives the product ID, which the
   subscription calls of the billing service need, so it stays as it is.
5. **A renewal waits instead of failing** when it cannot learn its currency or amount. Nothing has been paid at that
   point, so the entry goes back as it was read, bounded by `WalletRenewalRules.CanWaitForBilling`. The tariff can become
   overdue meanwhile, with the main plan waiting for the same answer. Whether an add-on waits for it is told by the renewal of
   a main plan of the portal in the journal or on the pending list (`WalletRenewalRules.IsMainPlanBeingRenewed`), on every run
   alike: with one the add-on waits, and gets the failure letter when its time is over; with none it is closed without the
   letter (`OutcomeOnOverdueTariff`). Telling it by the run was rejected: an add-on due with its main plan would have been closed on
   its first run, and one of a portal overdue for long would have got the letter after a restart.

6. **A definite refusal does not wait.** When the accounting service does not know one of the currencies
   (`bad_request`), the renewal ends with the failure letter at once. A rate it does not have now
   (`exchange_rate_unavailable`) and a service older than the request (404, or 400 `validation_error` when it takes
   the route for a currency ID) are failures, and the renewal waits. A stop of the service during the reads leaves the
   entry as it was. Both are decided in `WalletRenewalRules.OutcomeOfUnreadPrice`.
7. **A failed read for display is remembered for a minute** in the memory of the process, under keys of its own, so an
   outage costs a page one wait per read of `WalletCurrencyHelper`. A failure that is not about one portal (all but a
   request refused with 400), the prices and the currencies always, is logged
   through `WarningThrottle` (`WalletReadWarnings`), one line a minute per read, payment service and process, however many portals ask. The base prices of the quota list are
   read before, without that limit. The reads that decide about money do not look at it.
   A failure of the prices is remembered per service, as each payment service fails for its own. The account, the prices
   and the currencies each have the whole limit: with one limit for all, a slow account of one portal would have counted
   as a failure of the prices, which every portal shares.
8. **Stored top-up settings are not migrated.** The read shows the currency of the account and the job tops up in it;
   the stored value stays until the next save. Settings stored without a currency keep none and top up nothing.
   The bounds of the thresholds (`minBalance` 5-1000, `upToBalance` 6-5000) are the same numbers in every currency: they stay on the
   request attributes, which do not know the account. In CNY they stand for smaller sums than in USD; bounds per currency were left out.

9. **What is charged is priced from the services, not from the quota.** The quota may hold the stored price or one
   read earlier; the price of the services is at most as old as their cache (an hour), so a price withdrawn meanwhile
   still counts until then. A service without a price in force, which the accounting service answers as 0 without a price
   in the base currency, is a failure before any money moves
   (`WalletServiceNotPricedException`): the stored price would have the wallet topped up for what is not sold now. "No
   price" is asked again by the move and by the renewal of the main plan, also while the lists have it in their cache.
10. **One silence of the accounting service per question and run.** After a read of the amount of a plan in a currency
   without an answer the other renewals that may still wait do not ask for it (`WalletRenewalAccountingSilence`). The account
   is a question of its own for each portal: a silence holds the other renewals of that portal, and those of all portals
   only after two portals in a row got no answer. One silence for all questions was rejected: a rate that is never answered
   would have held the renewals that need no rate, and one portal the service is slow about those of all others. A
   service that answers with an error is asked by every renewal, and the error starts the count of silent portals anew.
11. **The amount is read once more after a top-up** (`ITariffService.EnsureWalletBalanceAsync`, `readAmountAgain`). The top-up covers the
   shortfall to the cent, and the accounting service converts at the rate it has when it is charged. When the amount has
   risen, the wallet is topped up to the new one, once. When nothing was topped up it is not read again:
   the caller has just read it. `moveSubscriptionToWallet` therefore reads it again after the move, which takes time as well, and
   keeps the amount from before the move when that read fails and the currency is the same. An amount that cannot be
   read again is taken as unchanged. The second top-up goes on from the balance and the bonus the first one knew, so a failed read
   between them charges nothing on top, and an unknown outcome of it leaves the decision to the payment. The
   `validUntil` of a rate is not used: the rate is read anew each time.

Existing behaviour the design relies on, all in `billing`: "Buying wallet services" (the purchase is in the currency it
is given), "Automatic top-up and low-balance watch" (settings without a currency top up nothing).

## Risks / Trade-offs

- `moveSubscriptionToWallet` learns the final currency only after the move: it reads the account and the amount
  again; a failure to read the account, or the amount in another currency, comes after the subscription has ended, nothing
  is bought, and the money stays in the wallet.
- A rate that rises again between the second read of the amount and the payment can still leave the wallet short.
- A price list asks for the balance whenever a listed service has a price in another currency than its base one;
  the wait for each read of `WalletCurrencyHelper` is limited (`WalletCurrencyHelper._shownReadTimeout`), so a page waits
  longer when several of them are slow. The same read is made for the price of the current quota of a portal on a wallet
  plan that has a price in another currency (`GET payment/quota`, `GET portal/quota`).
- For up to a minute after a failure a page goes on showing base prices although the accounting service answers again.
