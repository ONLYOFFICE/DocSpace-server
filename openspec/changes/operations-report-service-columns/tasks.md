# Tasks

## 1. Columns of the operations report

- [x] 1.1 In `OperationsReportBuilder`, build the header columns and the values of a row from one `ReportLayout` (credit columns shown, AI service, token columns), created once per report, and leave "Credit" and "Credit (bonuses)" out of both when the request has a name in `serviceName`; verify by 1.2
- [x] 1.2 Add a unit test in `common/Tests/ASC.Core.Common.Tests` (`OperationsReportColumnsTests`): `HasCreditColumns` for no service, an empty list, `ai-tools`, `ai-tools` with `ai-tools-byok`, `ai-search`, `backup` and two different services; for each combination of the layout's flags a row has as many values as the header has columns, with the debit, its bonus part and the currency under their headers; the credit headers are present only when the layout asks for them; "Debit" and "Debit (bonuses)" are present in each. Prove it red with `.claude/scripts/prove-red.sh --mutate`; the result lines go into the commit message. The billing stack runs no document builder, so the `xlsx` itself and the path from the request to the layout are not proven by a test, and the commit says so
- [x] 1.3 Update the remarks of `CreateCustomerOperationsReport` in `PaymentsController`: a report with `serviceName` has no credit columns; verify by `dotnet build web/ASC.Web.Api/ASC.Web.Api.csproj --no-dependencies --no-incremental` with no new warning (the stand must be stopped first: its services hold the DLLs)
- [x] 1.4 Verify style: `dotnet format style` with `--verify-no-changes` on the edited files of `ASC.Files.Core`, `ASC.Web.Api` and the test project, and a `--no-incremental` build of `ASC.Files.Core` with no new warning

## 2. Specs

- [x] 2.1 In `openspec/specs/billing/verification.md`, rewrite the row "The operations report has "Credit (bonuses)"..." for the new scenarios and cite by name (`OperationsReportBuilder.cs::<the two functions>`, `OperationsReportColumnsTests.cs::<method>`, `WalletBonusDecisionsTests.cs::BonusPartsOf_PutsTheBonusOnTheSideOfTheMovement`); the row has no integration test to update (its file part is CODE-ONLY); verify with `python .claude/skills/review-branch/scan.py --worktree --gate`
- [x] 2.2 Bring the scenario "Bonus columns in the report files" of `openspec/changes/wallet-bonus/specs/billing/spec.md` in line with this delta, and reword its task 3.3 (the "Credit (bonuses)" column exists only without `serviceName`); verify with `openspec validate wallet-bonus --no-interactive`
- [x] 2.3 Run `openspec validate --specs --no-interactive` and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec billing`. The change adds no operationId; `createCustomerOperationsReport` is already called by `web/ASC.Web.Api.Billing.Tests/Tests/PaymentPermissionsTestBase.cs` (the `POST payment/customer/operationsreport` entry)

## Workflow follow-up

- Checked by hand on a stand with a document builder on 2026-12-03, the `xlsx` files read back: with `serviceName` (`ai-tools-byok`; `ai-tools` with `ai-tools-byok`; `ai-search`; `ai-search` with `ai-tools-byok`; `ai-tools` with no movements) the file has no credit columns and its debit totals equal those of the file built before the change; without `serviceName`, with an empty list and with one empty name it has all four columns. Repeated after the `ReportLayout` refactoring with the same result.
- Not done, blocked: an integration test that builds the file with and without `serviceName` and reads its columns. It needs a stack that runs a document builder together with the payment stubs; the same test is task 3.3 of the change `wallet-bonus`.
- Regenerate the OpenAPI documents with the next documentation run (the remarks of one operation change).
- Archive the change after review.
