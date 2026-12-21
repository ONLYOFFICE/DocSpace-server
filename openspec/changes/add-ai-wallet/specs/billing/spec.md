# Spec Delta

## ADDED Requirements

### Requirement: AI balance of the portal

`getCustomerAiBalance` SHALL answer a DocSpace admin (403 otherwise and without a billing service, 401 anonymous)
with the money that pays for AI: `quota`, `bonus`, `wallet`, `main`, each with `balance` and `available`, the
`quotaLots` in force now, the total `available` and `fallback`. It SHALL be empty while the accounting service does
not know the portal, keeps no AI money apart or has no such route; a failed read SHALL answer 502, an empty or
unreadable answer 500.

#### Scenario: AI money kept apart

- **WHEN** the accounting service reports an AI quota with 17.5 available and an AI wallet of 20
- **THEN** the system answers 200 with `quota.available` 17.5 and `wallet.balance` 20, and each lot has `startsAt` and `expiresAt` with the offset of the portal

#### Scenario: No AI money apart

- **WHEN** the accounting service reports no AI wallet, or answers 404 to the request
- **THEN** the system answers 200 with an empty result

#### Scenario: Accounting service fails

- **WHEN** the accounting service fails with 500
- **THEN** the system answers 502, not an empty result

#### Scenario: Answer cannot be read

- **WHEN** the accounting service answers 200 with an HTML page or with `null`
- **THEN** the system answers 500 "could not be read", not an empty result

#### Scenario: Billing service fails

- **WHEN** the billing service that knows the customer does not answer and the accounting service does
- **THEN** the AI balance is answered as usual

#### Scenario: Quota bought for a later period

- **WHEN** the portal has paid for an AI quota whose period has not started
- **THEN** neither `quota` nor `quotaLots` has it until the period starts

#### Scenario: Wallet does not pay for AI

- **WHEN** `fallback` is `Stop`
- **THEN** the answer has no `main`

### Requirement: Moving money to and from the AI wallet

`topUpAiWallet` SHALL move `amount` from the wallet to the AI wallet and `returnFromAiWallet` back, for the payer
only (403 otherwise, 404 without a billing customer). `amount` SHALL be 0.0000000001 to 999999 with at most 10 digits
after the point (400). Without an AI wallet the answer SHALL be 404 and nothing moves; without enough free money 402.
Each success SHALL write one audit event and send the wallet event with `auto` false.

#### Scenario: Money moved

- **WHEN** the payer calls `topUpAiWallet` with `amount` 5.25 on a portal with an AI wallet
- **THEN** the system answers 200 with `operationId`, `amount` 5.25 and `currency`, and sends `sum` 5.25 to the accounting service

#### Scenario: Payer below a DocSpace admin

- **WHEN** a user with the User role who is the payer calls `topUpAiWallet`, `returnFromAiWallet` or `updateAiFallback`
- **THEN** the call is not refused for the role

#### Scenario: Not the payer

- **WHEN** a DocSpace admin, a room admin, a user or a guest who is not the payer, or an owner who does not pay, calls one of them
- **THEN** the system answers 403 "Access denied"

#### Scenario: AI wallet not available

- **WHEN** the accounting service keeps no AI money apart and the payer calls `topUpAiWallet`
- **THEN** the system answers 404 and asks the accounting service for no transfer

#### Scenario: AI money switched off before the transfer

- **WHEN** the accounting service stops keeping AI money apart, or loses the customer, after the balance was read and refuses the transfer with 400
- **THEN** the system answers 404

#### Scenario: Amount out of range

- **WHEN** `amount` is 0, -1 or 999999.0000000001
- **THEN** the system answers 400 and asks the accounting service for no transfer

#### Scenario: Amounts at the bounds

- **WHEN** `amount` is 0.0000000001, 999999 or 1.1234567891, 10 digits after the point
- **THEN** it is passed to the accounting service as sent

#### Scenario: Amount too precise

- **WHEN** `amount` is 1.12345678901, 11 digits after the point
- **THEN** the system answers 400 "Invalid amount" and asks the accounting service for no transfer

#### Scenario: Not enough money

- **WHEN** the accounting service refuses the transfer for lack of money
- **THEN** the system answers 402 and writes no audit event

#### Scenario: Answer lost

- **WHEN** the accounting service fails with 500 or does not answer the transfer
- **THEN** the system answers 502 without an audit event, though the money may have been moved; a repeated call is a new transfer

#### Scenario: Answer cannot be read

- **WHEN** the accounting service answers the transfer with an HTML page or with `null`
- **THEN** the system answers 500 "could not be read" without an audit event, though the money may have been moved

#### Scenario: Refusal while the AI balance cannot be read

- **WHEN** the accounting service refuses the transfer with 400 and the AI balance read after the refusal fails
- **THEN** the system answers the refusal, 500 with its reason, not the 502 of the failed read

### Requirement: What pays for AI after the AI wallet

`updateAiFallback` SHALL let the payer (403 otherwise, 404 without a billing customer) set `fallback` to `MainBalance`, the
wallet pays, or `Stop`, AI requests are refused, and answer the AI balance after it. Another or a missing value
SHALL answer 400, a portal without an AI wallet 404. A change SHALL write one audit event and send
the wallet event with `auto` false; the value the portal already has SHALL be neither sent nor recorded.

#### Scenario: Setting changed

- **WHEN** the payer sends `Stop` on a portal that has `MainBalance`
- **THEN** the system answers 200 with `fallback` `Stop` and sends `Stop` to the accounting service

#### Scenario: Same setting

- **WHEN** the portal already has the sent value
- **THEN** the system answers 200 with the AI balance and the accounting service gets no change

### Requirement: Movements of AI money

`getCustomerOperations` SHALL describe a bought AI quota, the rest of a quota written off at the end of its period,
and money moved to the AI wallet and back each by a text of its own, whatever the service of the movement; all but
the bought quota SHALL have `quantity` 0. Parts taken from an AI quota or the AI wallet SHALL have `isBonus` false.

#### Scenario: Money moved to the AI wallet

- **WHEN** the accounting service lists an `AiCredit` movement, as a credit or a debit, with or without a service
- **THEN** it is described "AI wallet top-up" with `quantity` 0 and keeps its type

#### Scenario: Quota written off

- **WHEN** the accounting service lists an `AiQuotaExpiration` movement
- **THEN** `type` is `AiQuotaExpiration`, not `Unknown`, with a description of its own and `quantity` 0

## MODIFIED Requirements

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

#### Scenario: Paid product unknown to the portal, next to a known plan

- **WHEN** the billing service reports a known plan and a product that is not in the catalogue
- **THEN** the tariff is read from the known products and the unknown one is left out

#### Scenario: Paid product unknown to the portal, without a known plan

- **WHEN** the billing service reports a product that is not in the catalogue and no known plan
- **THEN** the tariff stays as it was stored, since the unknown product may be the plan

### Requirement: Wallet balance

`getCustomerBalance` SHALL answer a DocSpace admin (403 otherwise and without a billing service, 401
anonymous) with the wallet as the accounting service holds it: `accountNumber`, `subAccountNumber`,
`accountCurrency`, one `subAccounts` entry per currency with its `amount`, and `lastCredit`; a portal that
was never a customer gets an empty result. Every read asks accounting; only a failed read is remembered.
An AI charge SHALL reduce the balance by the part of it the wallet pays.

#### Scenario: Funded wallet

- **WHEN** the owner or a DocSpace admin of a funded portal calls `getCustomerBalance`
- **THEN** `accountCurrency` is USD, the USD sub-account has an amount above 0 and `lastCredit` has a date, currency and amount
- **AND** a Room admin, a User and a Guest get 403 "Access denied", an anonymous caller 401

#### Scenario: AI charge taken off the wallet

- **WHEN** an AI chat reply is produced on a portal with AI tools on, without a bonus, an AI quota or money in the AI wallet
- **THEN** the balance after the charge is the balance before minus the debit of the `Chat` movement

#### Scenario: Portal that is no customer

- **WHEN** a DocSpace admin calls `getCustomerBalance` on a portal that never became a billing customer
- **THEN** the system answers with an empty result without asking the accounting service

#### Scenario: Failed read

- **WHEN** the accounting service cannot be reached or does not know the portal
- **THEN** the answer is an empty result, and for ten minutes later reads answer the same without asking again unless they pass `refresh=true`

### Requirement: What the wallet pays for

An AI chat reply, a vectorization and a web search SHALL be charged to the money of the portal as movements of the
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
- **THEN** with a bonus of 5 USD that pays for the purchase, or when the bonus read fails with 500, the call goes on to the price
- **AND** without a bonus, or with one the billing service reports in `goodwillNotApplied`, it answers 404 "Subaccount could not be found"

#### Scenario: Bonus that does not pay for the purchase

- **WHEN** the billing service reports a `goodwillNotApplied` of 5 for a purchase and the wallet has a sub-account
- **THEN** `calculateWalletPayment` answers the price with `goodwillNotApplied` 5; without such a report the field is absent

### Requirement: Payment changes are announced

When a re-read tariff differs from the cached one the server SHALL push the new storage, paid-user and room limits
to the portal's clients as quota feature values, and the free flag when it changed; a top-up, AI money moved and a
changed `fallback` push the balance; a switched AI tools service pushes the AI configuration; a changed AI spending
limit sends `change-service-limits` (service group, limit id) to every user for a global limit, else to the
administrators and the user concerned.

#### Scenario: Plan bought

- **WHEN** the billing service reports a bought plan with a larger storage allowance
- **THEN** every connected client of the portal receives the new `total_size` and `manager` values

#### Scenario: Personal limits set in bulk

- **WHEN** a DocSpace admin sets a personal limit for a list of users
- **THEN** each of those users and every administrator receives the re-read event in their personal room

#### Scenario: AI money moved

- **WHEN** the payer moves money to or from the AI wallet, or changes `fallback`
- **THEN** the portal's clients get the wallet event with `auto` false

### Requirement: Audit trail of payment changes

A subscription change, a wallet top-up (manual or automatic), a change of the top-up settings, a switch of a wallet
service, a change of the restricted AI models, a subscription balance moved to the wallet, money moved to or from the
AI wallet, a changed `fallback`, a sales request, and any change of an AI spending limit SHALL each write one audit
event; reads, prices and checkout URLs none. A resumed renewal SHALL write one when billing reports it extended.

#### Scenario: Top-up audited

- **WHEN** the payer tops the wallet up by 10 USD
- **THEN** the audit trail of `history-and-audit` shows the top-up with "10 USD"

#### Scenario: Renewal interrupted after its audit event

- **WHEN** the service stops after writing the audit event of an automatic renewal and before closing that renewal
- **THEN** the resumed renewal finds the subscription extended and writes the event again: two events for one renewal

#### Scenario: Personal limit audited with its user

- **WHEN** a personal AI spending limit is created, updated or deleted
- **THEN** the audit record names the service group, the scope and the user's name, and targets the user's id

#### Scenario: AI money moved audited

- **WHEN** the payer moves 5.25 USD to the AI wallet
- **THEN** the audit trail shows the transfer with "5.25 USD"

#### Scenario: Changed fallback audited

- **WHEN** the payer sets `fallback` to `Stop`
- **THEN** the audit trail shows "AI set to stop once the AI wallet is spent", not the value `Stop`
