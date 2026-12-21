# Tasks

## 1. Code

- [x] 1.1 Accounting client and tariff service: AI balance, transfers, fallback
- [x] 1.2 Types and descriptions of the movements of AI money
- [x] 1.3 Unknown paid product next to a known plan
- [x] 1.4 `goodwillNotApplied` in `calculateWalletPayment`
- [x] 1.5 Operations under `portal/payment/customer/aiBalance`, audit, wallet event
- [x] 1.6 Money in the AI wallet counts for the retention of an unused portal

## 2. Tests

- [x] 2.1 Write unit tests: `AccountingClientAiBalanceTests.cs`, `WalletServiceDescriptionTests.cs::AiMoney_IsDescribedByItsKind, AiTransfer_EitherSideWithAService_IsDescribedByItsKind`, `TariffServiceOwnMoneyTests.cs`
- [x] 2.2 Write integration tests: `AiWalletBalanceTests.cs`, `AiWalletTopUpTests.cs`, `AiWalletReturnTests.cs`, `AiWalletFallbackTests.cs`, `AiWalletAuditTests.cs`, `AiWalletPermissionsTests.cs`, `AiWalletPermissionsControlTests.cs`, two in `TariffStateTests.cs`, one in `WalletPurchaseWithoutSubAccountTests.cs`; let the stub of `PortalRetentionJobTests.cs` answer the new request
- [x] 2.3 Run them: the `AiWallet` classes of `ASC.Web.Api.Billing.Tests` and the three unit classes pass
- [ ] 2.4 Tests not written: the socket event (the billing stack runs no socket service); wrong values of `fallback`; the operations while the billing service fails; a transfer whose answer does not come in time; the retention job on a portal with money in the AI wallet only (its decision is covered by `TariffServiceOwnMoneyTests.cs`)

## 3. Documents

- [ ] 3.1 Regenerate the OpenAPI documents and the SDKs
- [ ] 3.2 Translator's check of the new operation descriptions and audit texts
- [ ] 3.3 Update the rows of `verification.md` of `billing` and `notifications` for the modified requirements and add rows for the new ones, by test name
- [ ] 3.4 Run `openspec validate --specs --no-interactive` and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec billing` (and `notifications`); new operations and their tests over raw HTTP: `getCustomerAiBalance` in `AiWalletBalanceTests.cs`, `topUpAiWallet` in `AiWalletTopUpTests.cs`, `returnFromAiWallet` in `AiWalletReturnTests.cs`, `updateAiFallback` in `AiWalletFallbackTests.cs`

## 4. Follow-up, needs a decision

- [x] 4.1 Who may move AI money and set `fallback`: the payer only, decided on 2026-12-21
- [ ] 4.2 The AI quota in the catalogue; blocked: its product, name and price are not decided. The row needs the `ProductId` of the product in the billing service, which links it to the service of the accounting service; whether `updateWalletPayment` should answer 404 for a bonus that does not pay is decided with the row
- [ ] 4.3 Automatic top-up of the AI wallet or a low AI balance letter
- [ ] 4.4 The billing service passes `goodwillNotApplied` on
- [ ] 4.5 Whether an unspent AI quota keeps an unused portal longer
- [ ] 4.6 Whether the renewal of an AI quota tops the wallet up from the card, without counting the bonus
