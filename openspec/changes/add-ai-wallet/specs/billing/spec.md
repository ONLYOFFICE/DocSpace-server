# Spec Delta

## ADDED Requirements

### Requirement: AI balance of the portal

`getCustomerAiBalance` SHALL answer a DocSpace admin (403 otherwise and without a billing service, 401 anonymous)
with the money that pays for AI: `quota`, `bonus`, `wallet`, `main`, each with `balance` and `available`, the
`quotaLots` in force now, the total `available` and `fallback`. It SHALL be empty while the accounting service does
not know the portal, keeps no AI money apart or has no such route; a failed or unreadable read SHALL answer 502.

#### Scenario: AI money kept apart

- **WHEN** the accounting service reports an AI quota with 17.5 available and an AI wallet of 20
- **THEN** the system answers 200 with `quota.available` 17.5 and `wallet.balance` 20, and each lot has `startsAt` and `expiresAt` with the offset of the portal

#### Scenario: No AI money apart

- **WHEN** the accounting service reports no AI wallet, or answers 404 to the request
- **THEN** the system answers 200 with an empty result

#### Scenario: Accounting service fails

- **WHEN** the accounting service does not answer, fails, or answers with a page that cannot be read
- **THEN** the system answers 502, not an empty result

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

`topUpAiWallet` SHALL move `amount` from the wallet to the AI wallet and `returnFromAiWallet` back, for a DocSpace
admin (403 otherwise). `amount` SHALL be 0.0000000001 to 999999 with at most 10 digits after the point (400).
Without an AI wallet the answer SHALL be 404 and nothing moves; without enough money free of debts and open
requests 402. Each success SHALL write one audit event and send the wallet event with `auto` false.

#### Scenario: Money moved

- **WHEN** a DocSpace admin calls `topUpAiWallet` with `amount` 5.25 on a portal with an AI wallet
- **THEN** the system answers 200 with `operationId`, `amount` 5.25 and `currency`

#### Scenario: AI wallet not available

- **WHEN** the accounting service keeps no AI money apart and an admin calls `topUpAiWallet`
- **THEN** the system answers 404 and asks the accounting service for no transfer

#### Scenario: AI money switched off before the transfer

- **WHEN** the accounting service stops keeping AI money apart, or loses the customer, after the balance was read and refuses the transfer with 400
- **THEN** the system answers 404

#### Scenario: Amount out of range

- **WHEN** `amount` is missing, 0, negative or 1000000
- **THEN** the system answers 400

#### Scenario: Largest amount

- **WHEN** `amount` is 999999
- **THEN** it is passed to the accounting service

#### Scenario: Amount too precise

- **WHEN** `amount` is 1.00000000001, 11 digits after the point
- **THEN** the system answers 400 and asks the accounting service for no transfer

#### Scenario: Not enough money

- **WHEN** the accounting service refuses the transfer for lack of money
- **THEN** the system answers 402 and writes no audit event

#### Scenario: Answer lost

- **WHEN** the accounting service fails, does not answer the transfer, or gives an answer that cannot be read
- **THEN** the system answers 502 without an audit event, though the money may have been moved; a repeated call is a new transfer

### Requirement: What pays for AI after the AI wallet

`updateAiFallback` SHALL let a DocSpace admin (403 otherwise) set `fallback` to `MainBalance`, the
wallet pays, or `Stop`, AI requests are refused, and answer the AI balance after it. Another or a missing value
SHALL answer 400, a portal without an AI wallet 404. A change SHALL write one audit event and send
the wallet event with `auto` false; the value the portal already has SHALL be neither sent nor recorded.

#### Scenario: Setting changed

- **WHEN** a DocSpace admin sends `Stop` on a portal that has `MainBalance`
- **THEN** the system answers 200 with `fallback` `Stop`

#### Scenario: Same setting

- **WHEN** the portal already has the sent value
- **THEN** the system answers 200 with the AI balance and the accounting service gets no change

### Requirement: Movements of AI money

`getCustomerOperations` SHALL describe a bought AI quota, the rest of a quota written off at the end of its period,
and money moved to the AI wallet and back each by a text of its own, whatever the service of the movement; all but
the bought quota SHALL have `quantity` 0. Parts taken from an AI quota or the AI wallet SHALL have `isBonus` false.

#### Scenario: Money moved to the AI wallet

- **WHEN** the accounting service lists an `AiCredit` movement, which has no service
- **THEN** it is described "AI wallet top-up" with `quantity` 0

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
