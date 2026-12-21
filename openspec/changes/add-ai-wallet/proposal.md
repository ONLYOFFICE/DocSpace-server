# Proposal: AI wallet of the portal

## Why

The accounting service can keep the AI money of a customer apart: an AI quota bought as a subscription, and an AI
wallet filled from the customer's own money. DocSpace cannot show this money, move it, or choose what happens when
it ends. It also reads the movements of an AI quota as `Unknown`, and stops updating the tariff when the portal has a paid product
DocSpace does not know, as an AI quota would be.

## What Changes

- New operations: `getCustomerAiBalance` for a DocSpace admin; `topUpAiWallet`, `returnFromAiWallet` and
  `updateAiFallback` for the payer.
- Movements of AI money have types and descriptions of their own.
- A paid product outside the catalogue is left out of the tariff when a known plan is paid next to it.
- `calculateWalletPayment` reports in `goodwillNotApplied` the bonus that does not pay for the purchase, and does not
  take such a bonus for a wallet.
- Money in the AI wallet counts as money left on the portal when an unused portal is warned, blocked and deleted.

Not in this change: the AI quota as a product of the catalogue, automatic top-up of the AI wallet, screens.

## Capabilities

### Modified Capabilities

- `billing`: found by `getCustomerBalance`, `getCustomerOperations`, `calculateWalletPayment` and the new routes
  under `portal/payment/customer/aiBalance`.
- `notifications`: found by the balance the daily retention job asks for; it has no operation.

## Breaks current behaviour

While the accounting service keeps no AI money apart, only the first item below can be seen.

- "Tariff of a hosted portal follows the billing service": with an unknown paid product next to a known plan the
  tariff is now updated; before, it kept the stored state. With no known plan it stays as before.
- "Wallet balance" and "What the wallet pays for": the AI quota, the bonus and the AI wallet pay for AI before the
  wallet, so a charge reduces the balance only by the wallet's part. The accounting service decides this.
- "Buying wallet services": a portal without a wallet sub-account gets 404 for a purchase its bonus cannot pay for,
  instead of a price.
- "Who is the payer" stays: no new operation charges the payment method itself, but with automatic top-up on a
  transfer to the AI wallet can take the wallet below `minBalance`, and the next pass charges the payer's method. So
  the transfers and `updateAiFallback` are the payer's, like moving a subscription balance to the wallet.
- "Retention warnings before the block": an unused portal with an empty wallet and money in the AI wallet gets the
  long schedule instead of the short one.

Checked for each:

- Web client: new fields and operation types only; it has to treat the AI parts of `sources` as wallet money.
- SDKs and OpenAPI: four operations, one optional field, two values of the operation type. They need regeneration.
- Webhooks, backup and restore, portal migration, stored data: none, this change stores nothing in the portal.
- Socket events: the existing wallet event is sent in more cases.

`openspec/deviations.md`: row W10 (a failed balance read looks like "no customer") is kept for the wallet balance;
the AI balance answers 502 on a failed read, and 500 on an answer that cannot be read, instead
and does not ask the billing service for the customer, whose failed read looks the same.

## Impact

`ASC.Core.Common` (accounting client, tariff), `ASC.Web.Core` (descriptions), `ASC.Web.Api` (payments),
`ASC.AuditTrail`; the retention job through `ASC.Core.Common`. It needs an accounting service with the AI balance; an older one leaves the operations unavailable.
