# Design

## Context

See proposal.md - Why. The change relies on these requirements of `billing`:

- "Who is the payer": the payer alone moves the portal's money and changes how it is paid; any DocSpace admin reads it.
- "Wallet movements": a movement of an unknown kind is read as `Unknown` and does not break the page.
- "Retention warnings before the block" of `notifications`: an unknown balance postpones the decision to the next run.
- "Payment changes are announced" and "Audit trail of payment changes": the new operations use the same event and trail.

## Goals / Non-Goals

**Goals:** nothing changes for a portal while the accounting service keeps no AI money apart; money is never moved twice
by the server itself.

**Non-Goals:** selling the AI quota, automatic top-up of the AI wallet, report columns for AI money.

## Decisions

- **The accounting service decides whether the AI wallet exists.** There is no DocSpace setting. The AI balance with a
  `wallet` means yes; without it, or on 404, the portal has none. Alternative: a configuration flag - rejected, it
  could disagree with the accounting service.
- **A failed read is an error, not an empty result.** Empty hides the AI wallet; a short failure must not. An answer
  that cannot be read is a failure too: 502 when the service fails, 500 when its answer is empty or cannot be read, as
  for every payment service ("Unreadable answers of the payment services"). For the same reason the operations do not ask the billing service whether the
  portal is a customer: that read takes a failure for "no" and remembers it for 10 minutes. The accounting service
  answers 404 itself for a portal it does not know.
- **A transfer refused with 400 reads the AI balance again.** Without an AI wallet now, the answer is 404, as before the
  transfer. Any other 400, a 403 and a 409 stay server errors, as for the other accounting requests: they are faults
  of this code or of the setup.
- **Money in the AI wallet keeps an unused portal as long as money on the wallet.** It is the customer's own money. It
  is asked for only when the wallet has none, so the job sends one more request for such a portal on the days a step
  may be due; both requests share the time limit of the balance read. The AI quota does not count: it ends with its
  period. Open, see tasks 4.5.
- **Only the payer moves the money and sets `fallback`; any DocSpace admin reads the AI balance.** With automatic
  top-up on, a transfer can take the wallet below `minBalance` and so charge the payer's method, again after each
  top-up. Moving a subscription balance to the wallet and the top-up settings have the same rule. Alternative: any
  DocSpace admin, as for buying from the wallet - rejected on 2026-12-21 for that reason.
- **A transfer is sent once, with a new reference.** Accounting requests other than GET are not retried. After a lost
  answer the caller gets 502, or 500 for an answer that cannot be read, and reads the balance. Alternative: a reference given by the client - possible later.
- **An unknown product is skipped only next to a known plan.** Skipped alone it could be the plan, and the portal would
  be taken for one that stopped paying.
- **The audit trail names the setting by its action.** A changed `fallback` is one of two actions, so the trail shows
  the setting in the language of the portal, not as the value the API takes.
- **The existing wallet event is reused.** The client reads the money again on it. The socket service needs no change.

## Risks / Trade-offs

- Once the accounting service stops keeping AI money apart, the operations answer 404 and the retention job does not see
  the AI wallet, so what is left there is returned from the console of the accounting service only.
- `goodwillNotApplied` reaches DocSpace only when the billing service passes it on from the accounting service.
- `updateWalletPayment` checks only that the portal has something to pay with (a wallet sub-account or a bonus), not
  whether it pays for the purchase. A portal with only a bonus passes it for an AI quota as well, and the accounting
  service then declines the purchase: the billing service answers with an error body and the call returns 402, nothing
  is taken. Telling such a bonus apart needs a calculation before the purchase or a mark on the catalogue row, which
  waits for that row.
- The renewal tops the wallet up from the card only for a plan without `Additional`. An AI quota is an add-on, so with
  too little money on the wallet its renewal is declined and the failure letter is sent, also with automatic top-up on.

## Migration Plan

Deploying needs nothing in the portal: this change stores no data there. The order:

1. The accounting service with the AI balance, and this change; either may go first, since against an older accounting
   service the operations answer that there is no AI wallet.
2. The accounting service keeps AI money apart once its administrator chooses the AI service group, with every AI
   service in it: a service outside the group is paid as before. Keep `MainBalance`.
3. The client screens. Until then nobody sets `Stop`: AI would stop with nowhere to move the money.
4. The AI quota is sold last, once it is in the accounting service, the billing service and the catalogue (tasks 4.2).

Switching AI money off in the accounting service makes the operations answer 404 and hides the AI wallet from the
retention job, so the money is returned before: from the portals with `MainBalance` before the group is removed, from
those with `Stop` right after it, from the console of the accounting service.

Rolling back to 4.1.0 takes away the operations, so nobody can return money from an AI wallet or lift `Stop` from the
portal, and reads the movements of an AI quota as `Unknown`. While a bought quota is not in the catalogue, 4.1.0 also
stops updating the tariff of its buyer. A row of the catalogue, once added, stays in the database after the code is
rolled back and keeps the product known; rolling back its migration makes the product unknown again. The order:

1. Stop selling and renewing the AI quota.
2. Return the money from the AI wallets.
3. Set `MainBalance` where `Stop` is set.
4. Wait until the bought quotas end, or keep the commit that skips an unknown product.
5. Roll back.
