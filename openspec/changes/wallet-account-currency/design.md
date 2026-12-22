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
   outage costs a page one wait and one log line. The reads that decide about money do not look at it.
   A failure of the prices is remembered per service, as each payment service fails for its own. A read the limit cut short
   because an earlier one had used it up is not remembered.
8. **Stored top-up settings are not migrated.** The read shows the currency of the account and the job tops up in it;
   the stored value stays until the next save. Settings stored without a currency keep none and top up nothing.

9. **What is charged is priced from the services, not from the quota.** The quota may hold the stored price or one
   read earlier; the price of the services is at most as old as their cache (an hour). The quota stands in only for a
   service without a price in force, which the accounting service answers as 0 with no prices.
10. **One silence of the accounting service per run.** After a request without an answer the other renewals that may
   still wait do not ask it (`WalletRenewalAccountingSilence`), so an outage costs a run one client timeout,
   and one more for each renewal past its thirty minutes.

Existing behaviour the design relies on, all in `billing`: "Buying wallet services" (the purchase is in the currency it
is given), "Automatic top-up and low-balance watch" (settings without a currency top up nothing).

## Risks / Trade-offs

- `moveSubscriptionToWallet` of a portal without an account learns the final currency only after the move, and reads the
  account and the amount again; a failure there comes after the subscription has ended, and the money stays in the wallet.
- A price list asks for the balance on every call; the wait is limited (`WalletCurrencyHelper._shownReadTimeout`).
- For up to a minute after a failure a page goes on showing base prices although the accounting service answers again.
